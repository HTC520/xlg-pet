using System;
using System.Collections.Generic;
using System.Text;

namespace StardewDesktopPet
{
    /// <summary>
    /// MIDI 降级演奏器：系统 GM 合成器打不开时的高保真兜底。
    ///
    /// 旧降级把曲子压成「25 键单音」：2450 个音符合并成 210 个、5.6 个八度折叠进 2 个八度、
    /// 和弦/贝斯/力度/真实音长全丢——听感与播放器差很远。本类直接从完整事件解析出
    /// 所有带音高/力度/音长的音符，按 tempo 排程，用内嵌基准音（钢琴/长笛）变速到原始 MIDI
    /// 音高，逐样本混合成一条 PCM 流，再由 SoundEngine 的单通道播放器输出：
    ///   - 音高不再折叠：原曲 28~95 的跨度完整保留（C1~C6 附近）；
    ///   - 和弦保留：同一时刻的多个音符叠加混音，而不是只弹一个；
    ///   - 力度敏感：velocity 映射为振幅增益；
    ///   - 真实音长：note-off 回填的时长决定每个音的衰减截止点；
    ///   - 峰值限幅：多音叠加超过 16-bit 范围时整体压低，避免爆音。
    ///
    /// 自动播放：整首曲子一次性混成一条 WAV，交给 SoundPlayer 循环播放。
    /// 跟弹模式：把同一时刻附近的音符编成「和弦组」，每敲一次字母键放一组。
    /// </summary>
    public static class MidiFallbackSpeaker
    {
        /// <summary>一个带真实音高的音符（由 note-on/note-off 配对得到）。</summary>
        public sealed class Voice
        {
            public int Channel;
            public int MidiPitch;
            public int Velocity;
            public int StartTick;
            public int DurationTicks;
        }

        /// <summary>一组和弦：同一时刻附近起音的所有音符，跟弹时一次放出。</summary>
        public sealed class Chord
        {
            public int Tick;
            public Voice[] Voices;
            public int DurationTicks; // 从组起始到最晚结束
        }

        // 变速用基准音的 MIDI 音高（C4=60）。ResamplePitch 的 pitch 12 = C4，二者差 48。
        public const int ReferenceMidiPitch = 60;
        // 极端音高会把单个基准音拉长/压缩到失真，裁剪到可听范围。
        public const int MinMidiPitch = 28;
        public const int MaxMidiPitch = 96;
        private const int MaxVoicesPerChord = 16;
        private const int MinNoteMs = 110;
        private const int MaxNoteMs = 2600;
        private const int AttackMs = 3;
        private const int ReleaseMs = 24;
        private const int PeakLimit = 30000;

        // 变速后的样本缓存：key = instrument * 128 + midiPitch。切换乐器时清空。
        // 整曲渲染在后台线程执行，UI 线程的跟弹/切乐器也可能访问这些缓存，必须加锁。
        private static readonly object CacheSync = new object();
        private static readonly Dictionary<int, short[]> ClipCache = new Dictionary<int, short[]>();
        private static byte[] _baseCache;
        private static int _baseInstrument = -1;

        /// <summary>MIDI 音高 → 变速倍率：C4(60) 原速，每高 12 半音速度翻倍。纯函数。</summary>
        public static double MidiPlaybackRate(int midiPitch)
        {
            return Math.Pow(2.0, (midiPitch - ReferenceMidiPitch) / 12.0);
        }

        /// <summary>裁剪 MIDI 音高到可听范围，纯函数。</summary>
        public static int ClampPitch(int midiPitch)
        {
            if (midiPitch < MinMidiPitch) return MinMidiPitch;
            if (midiPitch > MaxMidiPitch) return MaxMidiPitch;
            return midiPitch;
        }

        /// <summary>velocity(1~127) → 振幅增益 0.22~1.0，纯函数。</summary>
        public static double VelocityGain(int velocity)
        {
            if (velocity <= 0) return 0.22;
            if (velocity > 127) velocity = 127;
            return 0.22 + 0.78 * (velocity / 127.0);
        }

        /// <summary>读取当前乐器的基准 PCM（44 字节头 + 16-bit mono）。</summary>
        private static byte[] GetBase(int instrument)
        {
            lock (CacheSync)
            {
                if (_baseCache != null && _baseInstrument == instrument) return _baseCache;
                _baseInstrument = instrument;
                _baseCache = MusicKeys.GetBaseWavBytes(instrument);
                return _baseCache;
            }
        }

        /// <summary>清掉变速缓存（切换乐器 / 音量变化时调用）。</summary>
        public static void Reset()
        {
            lock (CacheSync)
            {
                ClipCache.Clear();
                _baseCache = null;
                _baseInstrument = -1;
            }
        }

        private static short ReadFrame(byte[] wav, int frame, int count)
        {
            if (frame < 0) frame = 0;
            if (frame >= count) frame = count - 1;
            return BitConverter.ToInt16(wav, 44 + frame * 2);
        }

        /// <summary>
        /// 把基准音变速到指定 MIDI 音高，返回纯样本数组（无 WAV 头）。
        /// 线性插值，公式与 MusicKeys 一致，只是音高坐标从「键位 0~24」换成「MIDI 音高」。
        /// </summary>
        public static short[] GetClip(int instrument, int midiPitch)
        {
            midiPitch = ClampPitch(midiPitch);
            int key = instrument * 128 + midiPitch;
            lock (CacheSync)
            {
                short[] cached;
                if (ClipCache.TryGetValue(key, out cached)) return cached;
            }
            byte[] wav = GetBase(instrument);
            if (wav == null || wav.Length < 48) return null;
            int rate = BitConverter.ToInt32(wav, 24);
            int dataSize = BitConverter.ToInt32(wav, 40);
            if (rate <= 0 || dataSize < 2) return null;
            int baseFrames = dataSize / 2;
            double speed = MidiPlaybackRate(midiPitch);
            int outFrames = Math.Max(1, (int)Math.Round(baseFrames / speed));
            var samples = new short[outFrames];
            for (int i = 0; i < outFrames; i++)
            {
                double pos = i * speed;
                int i0 = (int)pos;
                double frac = pos - i0;
                short a = ReadFrame(wav, i0, baseFrames);
                short b = ReadFrame(wav, i0 + 1, baseFrames);
                double v = a + (b - a) * frac;
                if (v > short.MaxValue) v = short.MaxValue;
                if (v < short.MinValue) v = short.MinValue;
                samples[i] = (short)Math.Round(v);
            }
            lock (CacheSync)
            {
                short[] existing;
                if (ClipCache.TryGetValue(key, out existing)) return existing;
                ClipCache[key] = samples;
            }
            return samples;
        }

        /// <summary>从完整事件里配出所有音符（note-on 与 note-off 按通道+音高配对）。</summary>
        public static Voice[] BuildVoices(MidiPlayer.FullSong song)
        {
            if (song == null || song.Events == null) return new Voice[0];
            var open = new Dictionary<int, Stack<Voice>>();
            var voices = new List<Voice>();
            int division = song.TicksPerQuarter > 0 ? song.TicksPerQuarter : 480;
            foreach (MidiPlayer.FullEvent ev in song.Events)
            {
                if (ev.Kind == 0) // note on
                {
                    var v = new Voice { Channel = ev.Channel, MidiPitch = ev.Data1,
                        Velocity = ev.Data2, StartTick = ev.Tick, DurationTicks = division / 4 };
                    int k = (ev.Channel << 8) | (ev.Data1 & 0x7F);
                    Stack<Voice> st;
                    if (!open.TryGetValue(k, out st)) { st = new Stack<Voice>(); open[k] = st; }
                    st.Push(v);
                    voices.Add(v);
                }
                else if (ev.Kind == 1) // note off
                {
                    int k = (ev.Channel << 8) | (ev.Data1 & 0x7F);
                    Stack<Voice> st;
                    if (open.TryGetValue(k, out st) && st.Count > 0)
                    {
                        Voice v = st.Pop();
                        int dur = ev.Tick - v.StartTick;
                        v.DurationTicks = dur > 0 ? dur : Math.Max(1, division / 4);
                    }
                }
            }
            // 通道 9 是打击乐：变频基准音去模仿鼓点只会变成噪音，降级时丢掉。
            var result = new List<Voice>();
            foreach (Voice v in voices) if (v.Channel != 9) result.Add(v);
            result.Sort(delegate(Voice a, Voice b)
            {
                if (a.StartTick != b.StartTick) return a.StartTick.CompareTo(b.StartTick);
                return a.MidiPitch.CompareTo(b.MidiPitch);
            });
            return result.ToArray();
        }

        /// <summary>把音符按起音时刻编成和弦组（窗口 = 每拍 tick / 8，约 60ms）。</summary>
        public static Chord[] BuildChords(Voice[] voices, int ticksPerQuarter)
        {
            if (voices == null || voices.Length == 0) return new Chord[0];
            int window = Math.Max(1, ticksPerQuarter / 8);
            var groups = new List<Chord>();
            int i = 0;
            while (i < voices.Length)
            {
                int start = voices[i].StartTick;
                int j = i + 1;
                while (j < voices.Length && voices[j].StartTick - start <= window && (j - i) < MaxVoicesPerChord) j++;
                var vs = new Voice[j - i];
                Array.Copy(voices, i, vs, 0, vs.Length);
                int end = 0;
                foreach (Voice v in vs)
                {
                    int e = v.StartTick + v.DurationTicks;
                    if (e > end) end = e;
                }
                groups.Add(new Chord { Tick = start, Voices = vs, DurationTicks = Math.Max(1, end - start) });
                i = j;
            }
            return groups.ToArray();
        }

        /// <summary>构造给 TicksToMs 用的最小 Song（只带 tempo 表）。</summary>
        private static MidiPlayer.Song TempoStub(MidiPlayer.FullSong song)
        {
            return new MidiPlayer.Song { TicksPerQuarter = song.TicksPerQuarter,
                TempoUsPerQuarter = song.Tempos != null && song.Tempos.Length > 0
                    ? song.Tempos[0].TempoUsPerQuarter : 500000,
                Tempos = song.Tempos };
        }

        /// <summary>
        /// 把若干音符混成一条标准 PCM WAV（44 字节头 + 16-bit mono）。
        /// originTick 为时间原点，totalTicks 为输出总长度；用于整曲或单个和弦。
        /// </summary>
        public static byte[] Render(MidiPlayer.FullSong song, IList<Voice> voices,
            int originTick, int totalTicks, int instrument)
        {
            if (song == null || voices == null || voices.Count == 0) return null;
            MidiPlayer.Song stub = TempoStub(song);
            int sampleRate = 44100;
            int originMs = MidiPlayer.TicksToMs(stub, originTick);
            int totalMs = Math.Max(1, MidiPlayer.TicksToMs(stub, Math.Max(originTick + 1, totalTicks)) - originMs);
            int frames = Math.Max(1, (int)((long)totalMs * sampleRate / 1000L));
            if (frames > 44100 * 60 * 12) frames = 44100 * 60 * 12; // 12 分钟上限，防御异常 tempo
            var mix = new int[frames];
            int attackFrames = Math.Max(1, sampleRate * AttackMs / 1000);

            foreach (Voice v in voices)
            {
                short[] clip = GetClip(instrument, v.MidiPitch);
                if (clip == null || clip.Length == 0) continue;
                int startMs = MidiPlayer.TicksToMs(stub, v.StartTick) - originMs;
                if (startMs < 0) startMs = 0;
                int durMs = MidiPlayer.TicksToMs(stub, v.StartTick + Math.Max(1, v.DurationTicks))
                          - MidiPlayer.TicksToMs(stub, v.StartTick);
                if (durMs < MinNoteMs) durMs = MinNoteMs;
                if (durMs > MaxNoteMs) durMs = MaxNoteMs;
                int startFrame = (int)((long)startMs * sampleRate / 1000L);
                if (startFrame >= frames) continue;
                int len = Math.Min(clip.Length, (int)((long)durMs * sampleRate / 1000L));
                if (len < 1) continue;
                if (startFrame + len > frames) len = frames - startFrame;
                int releaseFrames = Math.Min(len, sampleRate * ReleaseMs / 1000);
                double gain = VelocityGain(v.Velocity);
                for (int i = 0; i < len; i++)
                {
                    double env = 1.0;
                    if (i < attackFrames) env = (double)(i + 1) / attackFrames;
                    if (i >= len - releaseFrames && releaseFrames > 0)
                        env *= (double)(len - i) / releaseFrames;
                    mix[startFrame + i] += (int)(clip[i] * gain * env);
                }
            }

            int peak = 0;
            for (int i = 0; i < mix.Length; i++)
            {
                int a = mix[i] < 0 ? -mix[i] : mix[i];
                if (a > peak) peak = a;
            }
            double scale = peak > PeakLimit ? (double)PeakLimit / peak : 1.0;

            int dataSize = frames * 2;
            byte[] wav = new byte[44 + dataSize];
            Encoding.ASCII.GetBytes("RIFF").CopyTo(wav, 0);
            BitConverter.GetBytes(36 + dataSize).CopyTo(wav, 4);
            Encoding.ASCII.GetBytes("WAVE").CopyTo(wav, 8);
            Encoding.ASCII.GetBytes("fmt ").CopyTo(wav, 12);
            BitConverter.GetBytes(16).CopyTo(wav, 16);
            BitConverter.GetBytes((short)1).CopyTo(wav, 20);
            BitConverter.GetBytes((short)1).CopyTo(wav, 22);
            BitConverter.GetBytes(sampleRate).CopyTo(wav, 24);
            BitConverter.GetBytes(sampleRate * 2).CopyTo(wav, 28);
            BitConverter.GetBytes((short)2).CopyTo(wav, 32);
            BitConverter.GetBytes((short)16).CopyTo(wav, 34);
            Encoding.ASCII.GetBytes("data").CopyTo(wav, 36);
            BitConverter.GetBytes(dataSize).CopyTo(wav, 40);
            for (int i = 0; i < frames; i++)
            {
                int s = (int)Math.Round(mix[i] * scale);
                if (s > short.MaxValue) s = short.MaxValue;
                if (s < short.MinValue) s = short.MinValue;
                wav[44 + i * 2] = (byte)s;
                wav[45 + i * 2] = (byte)(s >> 8);
            }
            return wav;
        }

        /// <summary>整首曲子混成一条 WAV（循环播放用）。</summary>
        public static byte[] RenderWholeSong(MidiPlayer.FullSong song, int instrument)
        {
            if (song == null || song.TotalTicks <= 0) return null;
            Voice[] voices = BuildVoices(song);
            if (voices.Length == 0) return null;
            // 尾部留 1 拍余量，让最后一个音的 release 不被切断。
            int tail = song.TicksPerQuarter > 0 ? song.TicksPerQuarter : 480;
            return Render(song, voices, 0, song.TotalTicks + tail, instrument);
        }

        /// <summary>单个和弦组混成一条短 WAV（跟弹用）。</summary>
        public static byte[] RenderChord(MidiPlayer.FullSong song, Chord chord, int instrument)
        {
            if (song == null || chord == null || chord.Voices == null) return null;
            int tail = song.TicksPerQuarter / 2;
            return Render(song, chord.Voices, chord.Tick, chord.DurationTicks + tail, instrument);
        }

        /// <summary>自检：音高倍率、力度、配对、和弦分组、混音波形质量（不触发实际播放）。</summary>
        public static bool Validate(out string reason)
        {
            reason = null;
            if (Math.Abs(MidiPlaybackRate(60) - 1.0) > 1e-9 ||
                Math.Abs(MidiPlaybackRate(72) - 2.0) > 1e-9 ||
                Math.Abs(MidiPlaybackRate(48) - 0.5) > 1e-9)
            { reason = "midi playback rate wrong"; return false; }
            if (ClampPitch(0) != MinMidiPitch || ClampPitch(127) != MaxMidiPitch || ClampPitch(60) != 60)
            { reason = "midi pitch clamp wrong"; return false; }
            if (Math.Abs(VelocityGain(1) - VelocityGain(127)) < 0.5 || VelocityGain(127) > 1.0)
            { reason = "velocity gain wrong"; return false; }

            short[] clip = GetClip(MusicKeys.InstrumentPiano, 60);
            if (clip == null || clip.Length < 1000)
            { reason = "clip resample failed"; return false; }
            int baseline = clip.Length;
            short[] high = GetClip(MusicKeys.InstrumentPiano, 72);
            short[] low = GetClip(MusicKeys.InstrumentPiano, 48);
            if (high == null || low == null ||
                Math.Abs(high.Length * 2 - baseline) > baseline / 20 ||
                Math.Abs(low.Length / 2 - baseline) > baseline / 20)
            { reason = "clip octave length wrong"; return false; }

            // 两条同刻音符：C4 + E4 必须混成一条 WAV，且波形有真实振幅。
            byte[] data = MidiPlayerTestSong();
            string err;
            MidiPlayer.FullSong fs = MidiPlayer.ParseFull(data, out err);
            if (fs == null) { reason = "ParseFull: " + err; return false; }
            Voice[] vs = BuildVoices(fs);
            if (vs.Length != 2 || vs[0].MidiPitch != 60 || vs[0].DurationTicks != 480)
            { reason = "voice pairing wrong"; return false; }
            Chord[] chords = BuildChords(vs, fs.TicksPerQuarter);
            if (chords.Length != 1 || chords[0].Voices.Length != 2)
            { reason = "chord grouping wrong"; return false; }
            byte[] wav = RenderWholeSong(fs, MusicKeys.InstrumentPiano);
            if (wav == null || wav.Length < 44 + 22050 ||
                wav[0] != 'R' || wav[8] != 'W' || BitConverter.ToInt16(wav, 22) != 1 ||
                BitConverter.ToInt16(wav, 34) != 16)
            { reason = "mixed wav header wrong"; return false; }
            bool hasSound = false;
            for (int i = 44; i + 1 < Math.Min(wav.Length, 44 + 44100); i += 2)
            {
                if (BitConverter.ToInt16(wav, i) != 0) { hasSound = true; break; }
            }
            if (!hasSound) { reason = "mixed wav silent"; return false; }

            // 并发冒烟：后台整曲渲染 + UI 跟弹/切乐器会同时访问变速缓存。
            // 多线程同时取 clip 并穿插 Reset，若缓存未加锁会抛异常或得到截断样本。
            try
            {
                System.Threading.Thread[] threads = new System.Threading.Thread[4];
                Exception failure = null;
                for (int t = 0; t < threads.Length; t++)
                {
                    int id = t;
                    threads[t] = new System.Threading.Thread((System.Threading.ThreadStart)delegate
                    {
                        try
                        {
                            for (int n = 0; n < 40; n++)
                            {
                                int pitch = 40 + ((id * 7 + n) % 50);
                                short[] threadClip = GetClip(MusicKeys.InstrumentPiano, pitch);
                                if (threadClip == null || threadClip.Length < 100) throw new Exception("short clip");
                                if (n % 13 == 0) Reset();
                            }
                        }
                        catch (Exception ex) { failure = ex; }
                    });
                    threads[t].Start();
                }
                foreach (System.Threading.Thread th in threads) th.Join();
                if (failure != null) { reason = "concurrent cache race: " + failure.Message; return false; }
            }
            catch (Exception ex)
            {
                reason = "concurrent cache check failed: " + ex.Message;
                return false;
            }
            Reset();
            return true;
        }

        private static byte[] MidiPlayerTestSong()
        {
            // format 0 / division 480；两个同时起音、等长 480 tick 的音符（60 与 64）。
            return new byte[] {
                0x4D,0x54,0x68,0x64, 0,0,0,6, 0,0, 0,1, 0x01,0xE0,
                0x4D,0x54,0x72,0x6B, 0,0,0,20,
                0x00,0xFF,0x51,0x03,0x07,0xA1,0x20,
                0x00,0x90,60,100, 0x00,0x90,64,80,
                0x83,0x60,0x80,60,0, 0x00,0x80,64,0,
                0x00,0xFF,0x2F,0x00
            };
        }
    }
}
