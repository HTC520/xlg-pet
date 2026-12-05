using System;
using System.IO;

namespace StardewDesktopPet
{
    /// <summary>
    /// 键盘弹琴：把键盘上 26 个英文字母按 QWERTY 顺序映射到 25 个音高。
    ///
    /// 顺序取标准打字顺序 QWERTYUIOP / ASDFGHJKL / ZXCVBNM（共 26 个字母），
    /// 前 25 个依次对应音高 0~24（C3~C5），第 26 个字母 M 循环回音高 0（与 Q 同音）。
    ///
    /// 嵌入两种基准音：piano_base.wav（assets/music/piano.wav 解码的真实钢琴 C4，公有领域）
    /// 和 flute_base.wav（assets/music/flute.wav 解码的长笛 C4）。可在设置里随时切换，音色被记住。
    /// 25 个音高在运行时按 playback_rate = 2^((pitch-12)/12) 做线性插值变速生成并缓存：
    /// pitch 12 = 原速（0.5s），pitch 0 = 半速低八度（1.0s），pitch 24 = 双倍速高八度（0.25s）。
    /// </summary>
    public static class MusicKeys
    {
        // QWERTY 打字顺序；索引 % PitchCount 得到音高，故 M(索引25) 回到 0。
        public const string QwertyOrder = "QWERTYUIOPASDFGHJKLZXCVBNM";
        public const int PitchCount = 25;
        public const int BasePitch = 12; // 基准音对应的音高（C4 = 原速）

        // 两种基准音都嵌入 exe；切换音色只换资源名，变速逻辑完全一致。
        public const int InstrumentPiano = 0;
        public const int InstrumentFlute = 1;
        private const string PianoResourceName = "piano_base.wav";
        private const string FluteResourceName = "flute_base.wav";

        private static int _instrument = InstrumentPiano;
        private static byte[] _baseWav;
        private static readonly byte[][] Clips = new byte[PitchCount][];

        /// <summary>切换弹琴音色（0=钢琴 / 1=长笛）。清空基准音与 25 段缓存，下次按键用新音色。</summary>
        public static void SetInstrument(int instrument)
        {
            if (instrument != InstrumentPiano && instrument != InstrumentFlute) return;
            if (instrument == _instrument) return;
            _instrument = instrument;
            _baseWav = null;
            for (int i = 0; i < PitchCount; i++) Clips[i] = null;
        }

        public static int Instrument { get { return _instrument; } }

        private static string BaseResourceName
        {
            get { return _instrument == InstrumentFlute ? FluteResourceName : PianoResourceName; }
        }

        /// <summary>
        /// 大写字母 → 音高索引 0~24；非字母返回 -1。纯函数，供自检遍历全部 26 个字母。
        /// </summary>
        public static int LetterToPitch(char letter)
        {
            char upper = letter >= 'a' && letter <= 'z' ? (char)(letter - 32) : letter;
            int idx = QwertyOrder.IndexOf(upper);
            if (idx < 0) return -1;
            return idx % PitchCount;
        }

        /// <summary>音高索引 → 逻辑资源名（0~24 → music_00.wav ~ music_24.wav），用作播放器缓存 key。</summary>
        public static string ResourceName(int pitch)
        {
            if (pitch < 0 || pitch >= PitchCount) return null;
            return "music_" + pitch.ToString("00") + ".wav";
        }

        private static byte[] LoadResource(string resourceName)
        {
            using (Stream s = typeof(MusicKeys).Assembly.GetManifestResourceStream(resourceName))
            {
                if (s == null) return null;
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[8192];
                    int read;
                    while ((read = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, read);
                    return ms.ToArray();
                }
            }
        }

        private static byte[] GetBaseWav()
        {
            if (_baseWav != null) return _baseWav;
            _baseWav = LoadResource(BaseResourceName);
            return _baseWav;
        }

        /// <summary>校验用：按音色读取基准音，不写入运行时缓存。</summary>
        private static byte[] GetBaseWavFor(int instrument)
        {
            return LoadResource(instrument == InstrumentFlute ? FluteResourceName : PianoResourceName);
        }

        /// <summary>MIDI 降级混音器用：按音色读取基准音的 PCM 字节（调用方负责缓存）。</summary>
        public static byte[] GetBaseWavBytes(int instrument)
        {
            return GetBaseWavFor(instrument);
        }

        /// <summary>变速公式：pitch 12 原速，每升 12 个半音速度翻倍、时长减半。纯函数供自检覆盖。</summary>
        public static double PlaybackRate(int pitch)
        {
            return Math.Pow(2.0, (pitch - BasePitch) / 12.0);
        }

        private static short ReadSample(byte[] wav, int frame, int count)
        {
            if (frame < 0) frame = 0;
            if (frame >= count) frame = count - 1;
            return BitConverter.ToInt16(wav, 44 + frame * 2);
        }

        /// <summary>
        /// 把基准 16-bit PCM WAV 变速到指定音高：输出帧数 = 基准帧数 / rate，
        /// 每个输出样本在基准中按 pos = i*rate 线性插值，写回标准 44 字节 WAV 头。
        /// 纯函数，供自检验证时长与格式。
        /// </summary>
        public static byte[] ResamplePitch(byte[] baseWav, int pitch)
        {
            if (baseWav == null || baseWav.Length < 48 || pitch < 0 || pitch >= PitchCount) return null;
            int rate = BitConverter.ToInt32(baseWav, 24);
            int dataSize = BitConverter.ToInt32(baseWav, 40);
            if (rate <= 0 || dataSize < 2) return null;
            int baseFrames = dataSize / 2;

            double speed = PlaybackRate(pitch);
            int outFrames = Math.Max(1, (int)Math.Round(baseFrames / speed));
            int newData = outFrames * 2;
            byte[] outWav = new byte[44 + newData];
            Array.Copy(baseWav, 0, outWav, 0, 44);
            byte[] riffSize = BitConverter.GetBytes(36 + newData);
            Array.Copy(riffSize, 0, outWav, 4, 4);
            byte[] dataSizeBytes = BitConverter.GetBytes(newData);
            Array.Copy(dataSizeBytes, 0, outWav, 40, 4);

            for (int i = 0; i < outFrames; i++)
            {
                double pos = i * speed;
                int i0 = (int)pos;
                double frac = pos - i0;
                short a = ReadSample(baseWav, i0, baseFrames);
                short b = ReadSample(baseWav, i0 + 1, baseFrames);
                double v = a + (b - a) * frac;
                int s = (int)Math.Round(v);
                if (s > short.MaxValue) s = short.MaxValue;
                if (s < short.MinValue) s = short.MinValue;
                outWav[44 + i * 2] = (byte)s;
                outWav[45 + i * 2] = (byte)(s >> 8);
            }
            return outWav;
        }

        private static byte[] GetClip(int pitch)
        {
            if (pitch < 0 || pitch >= PitchCount) return null;
            byte[] cached = Clips[pitch];
            if (cached != null) return cached;
            byte[] baseWav = GetBaseWav();
            if (baseWav == null) return null;
            cached = ResamplePitch(baseWav, pitch);
            if (cached == null) return null;
            Clips[pitch] = cached;
            return cached;
        }

        /// <summary>按音高索引 0~24 播放一个音符（MIDI 演奏复用）。返回是否成功受理。</summary>
        public static bool PlayPitch(int pitch)
        {
            if (pitch < 0 || pitch >= PitchCount) return false;
            byte[] wav = GetClip(pitch);
            if (wav == null || wav.Length < 44) return false;
            // force=true：绕过「上一段还在响就跳过」的节流，保证每个音符都响。
            return SoundEngine.Play(wav, ResourceName(pitch), true);
        }

        /// <summary>按下一个字母键：找到对应音高并播放。返回是否成功受理。</summary>
        public static bool PlayLetter(char letter)
        {
            int pitch = LetterToPitch(letter);
            if (pitch < 0) return false;
            return PlayPitch(pitch);
        }

        /// <summary>自检：26 个字母映射覆盖全部 25 个音高，基准合法，25 个变速结果时长/格式正确。</summary>
        public static bool ValidateAll(out string badReason)
        {
            badReason = null;
            int[] hits = new int[PitchCount];
            for (int i = 0; i < QwertyOrder.Length; i++)
            {
                int p = LetterToPitch(QwertyOrder[i]);
                if (p < 0 || p >= PitchCount)
                {
                    badReason = "letter " + QwertyOrder[i] + " unmapped";
                    return false;
                }
                hits[p]++;
            }
            for (int p = 0; p < PitchCount; p++)
            {
                if (hits[p] == 0)
                {
                    badReason = "pitch " + p + " unreachable";
                    return false;
                }
            }
            if (LetterToPitch('q') != 0 || LetterToPitch('Q') != 0 ||
                LetterToPitch('n') != 24 || LetterToPitch('m') != 0 ||
                LetterToPitch('1') != -1 || LetterToPitch(' ') != -1)
            {
                badReason = "keyboard mapping wrong";
                return false;
            }
            if (Math.Abs(PlaybackRate(0) - 0.5) > 0.0001 ||
                Math.Abs(PlaybackRate(12) - 1.0) > 0.0001 ||
                Math.Abs(PlaybackRate(24) - 2.0) > 0.0001)
            {
                badReason = "playback rate wrong";
                return false;
            }

            // 两种音色（钢琴/长笛）的基准音都要合法：格式正确、25 段变速时长正确。
            foreach (int instrument in new[] { InstrumentPiano, InstrumentFlute })
            {
                string tag = instrument == InstrumentFlute ? "flute" : "piano";
                byte[] baseWav = GetBaseWavFor(instrument);
                if (baseWav == null || baseWav.Length < 48 ||
                    baseWav[0] != (byte)'R' || baseWav[1] != (byte)'I' || baseWav[2] != (byte)'F' || baseWav[3] != (byte)'F' ||
                    baseWav[8] != (byte)'W' || baseWav[9] != (byte)'A' || baseWav[10] != (byte)'V' || baseWav[11] != (byte)'E' ||
                    BitConverter.ToInt16(baseWav, 20) != 1 ||
                    BitConverter.ToInt16(baseWav, 22) != 1 ||
                    BitConverter.ToInt16(baseWav, 34) != 16 ||
                    BitConverter.ToInt32(baseWav, 24) <= 0 ||
                    BitConverter.ToInt32(baseWav, 40) < 2000 ||
                    BitConverter.ToInt32(baseWav, 40) + 44 != baseWav.Length)
                {
                    badReason = tag + " base tone invalid PCM";
                    return false;
                }
                int baseMs = SoundEngine.GetDurationMs(baseWav);
                for (int p = 0; p < PitchCount; p++)
                {
                    byte[] d = ResamplePitch(baseWav, p);
                    if (d == null || d.Length < 48 ||
                        BitConverter.ToInt16(d, 20) != 1 ||
                        BitConverter.ToInt16(d, 22) != 1 ||
                        BitConverter.ToInt16(d, 34) != 16 ||
                        BitConverter.ToInt32(d, 40) + 44 != d.Length)
                    {
                        badReason = tag + " " + ResourceName(p) + " (invalid PCM)";
                        return false;
                    }
                    int expected = (int)Math.Round(baseMs / PlaybackRate(p));
                    int actual = SoundEngine.GetDurationMs(d);
                    if (Math.Abs(actual - expected) > 2)
                    {
                        badReason = tag + " " + ResourceName(p) + " (duration " + actual + " != " + expected + ")";
                        return false;
                    }
                }
            }

            // 切换音色应清空缓存并真正改变基准音资源，切回后恢复。
            int saved = _instrument;
            SetInstrument(InstrumentFlute);
            if (Instrument != InstrumentFlute) { badReason = "instrument switch failed"; return false; }
            SetInstrument(InstrumentPiano);
            if (Instrument != InstrumentPiano) { badReason = "instrument restore failed"; return false; }
            SetInstrument(saved);
            return true;
        }
    }
}
