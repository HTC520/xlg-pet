using System;
using System.Collections.Generic;
using System.Text;

namespace StardewDesktopPet
{
    /// <summary>
    /// MIDI 导入与播放模块（Standard MIDI File，format 0/1，纯 C# 解析，无第三方依赖）。
    ///
    /// 用途：导入一个 .mid 后有两种演奏方式：
    ///   1) 自动播放：按曲子的 tempo 逐音播放；
    ///   2) 跟随按键：用户每敲一下任意字母键，就放出曲子的下一个音符，
    ///      配合已有的按键气泡，看起来像「是用户在演奏」。
    ///
    /// 多音轨曲子（例如《天空之城》）会同时含有主旋律轨和伴奏轨，直接把所有音符混在一起
    /// 会变成一堆高低乱跳的音。这里会挑出一条主旋律轨，再把过近的装饰音合并成一个音，
    /// 最后把音高平移到键盘弹琴的 25 个音高（0~24 = C3~C5）。
    /// 播放复用 MusicKeys 的变速音符（同一个钢琴基准音），不引入新素材。
    /// </summary>
    public static class MidiPlayer
    {
        /// <summary>一个音符：绝对 tick、原始 MIDI 音高、持续 tick、力度、通道、归一化后的键盘音高。</summary>
        public sealed class Note
        {
            public int Tick;
            public int MidiPitch;
            public int DurationTicks;
            public int Velocity;
            public int Channel;
            public int Pitch; // 归一化后的 0~24 键盘音高
        }

        /// <summary>一个 tempo 变化点（tick, 微秒/四分音符）。</summary>
        public sealed class TempoChange
        {
            public int Tick;
            public int TempoUsPerQuarter;
        }

        /// <summary>一首解析好的曲子。</summary>
        public sealed class Song
        {
            public int TicksPerQuarter;      // division（每四分音符 tick 数）
            public int TempoUsPerQuarter;    // 起始 tempo（微秒/四分音符），默认 500000
            public TempoChange[] Tempos;     // 完整 tempo 变化表
            public string TrackName;         // 选中的主旋律轨名称
            public Note[] Notes;             // 按 tick 升序
            public int TotalTicks;           // 最后一个音符结束 tick
            public int DurationMs;           // 曲子总时长（毫秒）
        }

        private sealed class TrackInfo
        {
            public string Name;
            public List<Note> Notes;
            public int ChannelMask;
        }

        /// <summary>
        /// 完整 MIDI 事件（不挑轨、不合并、不归一化），用于交给系统 GM 合成器播放。
        /// Kind: 0=note-on, 1=note-off, 2=program-change, 3=control-change, 4=pitch-bend。
        /// </summary>
        public sealed class FullEvent
        {
            public int Tick;
            public int Kind;
            public int Channel;
            public int Data1; // pitch / program / controller / bend low
            public int Data2; // velocity / value / bend high
        }

        /// <summary>完整曲子：所有轨道的所有事件，按 tick 升序，交给 GM 合成器即可得到播放器音色。</summary>
        public sealed class FullSong
        {
            public int TicksPerQuarter;
            public TempoChange[] Tempos;
            public FullEvent[] Events;
            public int[] Programs;    // 16 个通道各自最后一个 program change（跟弹设置音色用）
            public int TotalTicks;
            public int DurationMs;
            public int NoteCount;
        }

        private const int DefaultTempo = 500000;

        // 读取大端整数
        private static int BE16(byte[] d, int p) { return (d[p] << 8) | d[p + 1]; }
        private static int BE32(byte[] d, int p)
        {
            return (d[p] << 24) | (d[p + 1] << 16) | (d[p + 2] << 8) | d[p + 3];
        }

        // 读取可变长度数量（VLQ），返回字节数
        private static bool ReadVlq(byte[] d, int pos, int end, out int value, out int used)
        {
            value = 0; used = 0;
            while (pos < end && used < 4)
            {
                byte b = d[pos++]; used++;
                value = ((value << 7) | (b & 0x7F));
                if ((b & 0x80) == 0) return true;
            }
            return false;
        }

        /// <summary>
        /// 把 MIDI 音高折叠到 0~24：以曲子音高范围的中点为中心，
        /// 按八度平移进 ±12 半音，再映射到 0~24。
        /// 这样跨八度重复的旋律（星露谷这类单轨多八度曲子会大量出现）会落到同一键位，
        /// 而不是像旧版那样直接截断成一片最低音 / 最高音。
        /// 纯函数，供自检覆盖上下边界。
        /// </summary>
        public static int NormalizePitch(int midiPitch, int midiMin, int midiMax)
        {
            int center = (midiMin + midiMax) / 2;
            int p = midiPitch - center;
            while (p < -12) p += 12;
            while (p > 12) p -= 12;
            p += 12;
            if (p < 0) p = 0;
            if (p > MusicKeys.PitchCount - 1) p = MusicKeys.PitchCount - 1;
            return p;
        }

        /// <summary>解析 Standard MIDI File。失败时 error 说明原因并返回 null。</summary>
        public static Song Parse(byte[] data, out string error)
        {
            error = null;
            if (data == null || data.Length < 14)
            {
                error = "文件过小";
                return null;
            }
            // 文件头：MThd + 长度(6) + format + ntrks + division
            if (data[0] != (byte)'M' || data[1] != (byte)'T' || data[2] != (byte)'h' || data[3] != (byte)'d')
            {
                error = "不是有效的 MIDI 文件（缺少 MThd）";
                return null;
            }
            int headerLen = BE32(data, 4);
            if (headerLen < 6 || 8 + headerLen > data.Length)
            {
                error = "MIDI 文件头损坏";
                return null;
            }
            int format = BE16(data, 8);
            int ntrks = BE16(data, 10);
            int division = BE16(data, 12);
            if ((division & 0x8000) != 0)
            {
                error = "不支持 SMPTE 时间码的 MIDI";
                return null;
            }
            if (division <= 0 || ntrks < 1 || ntrks > 64)
            {
                error = "MIDI 轨道/tick 划分非法";
                return null;
            }
            if (format > 1)
            {
                error = "不支持 MIDI format " + format + "（仅支持 0/1）";
                return null;
            }

            var tempos = new List<TempoChange>();
            tempos.Add(new TempoChange { Tick = 0, TempoUsPerQuarter = DefaultTempo });
            var tracks = new List<TrackInfo>();
            int pos = 8 + headerLen;

            for (int t = 0; t < ntrks; t++)
            {
                if (pos + 8 > data.Length) { error = "轨道头被截断"; return null; }
                if (data[pos] != (byte)'M' || data[pos + 1] != (byte)'T' || data[pos + 2] != (byte)'r' || data[pos + 3] != (byte)'k')
                {
                    error = "轨道 " + t + " 缺少 MTrk";
                    return null;
                }
                int trackLen = BE32(data, pos + 4);
                int start = pos + 8;
                int end = start + trackLen;
                if (end > data.Length) { error = "轨道 " + t + " 数据被截断"; return null; }

                int tick = 0;
                int p = start;
                int runningStatus = -1; // running status：省略 status 字节时复用上一条
                // 每个通道+音高保存一个 note-on 的音符对象栈，note-off 直接回填时长。
                var open = new Dictionary<int, Stack<Note>>();
                var notes = new List<Note>();
                string trackName = string.Empty;
                int channelMask = 0;

                while (p < end)
                {
                    int vlq, used;
                    if (!ReadVlq(data, p, end, out vlq, out used)) { error = "轨道 " + t + " 的 delta-time 非法"; return null; }
                    p += used;
                    tick += vlq;

                    if (p >= end) break;
                    int statusByte = data[p];
                    int status;
                    if ((statusByte & 0x80) != 0)
                    {
                        status = statusByte; p++;
                        if (status < 0xF0) runningStatus = status;
                    }
                    else
                    {
                        if (runningStatus <= 0) { error = "轨道 " + t + " 出现无状态的 MIDI 事件"; return null; }
                        status = runningStatus;
                    }

                    int type = status & 0xF0;
                    if (status == 0xFF) // meta 事件
                    {
                        if (p >= end) { error = "meta 事件被截断"; return null; }
                        int metaType = data[p++];
                        int len;
                        if (!ReadVlq(data, p, end, out len, out used)) { error = "meta 长度非法"; return null; }
                        p += used;
                        if (p + len > end) { error = "meta 数据被截断"; return null; }
                        if (metaType == 0x51 && len >= 3)
                        {
                            int us = (data[p] << 16) | (data[p + 1] << 8) | data[p + 2];
                            if (us > 0)
                            {
                                TempoChange tc = new TempoChange { Tick = tick, TempoUsPerQuarter = us };
                                // tick 0 处直接覆盖默认 tempo，避免 List.Sort 不稳定导致默认值胜出。
                                if (tick == 0) tempos[0] = tc;
                                else tempos.Add(tc);
                            }
                        }
                        else if (metaType == 0x03)
                        {
                            trackName = DecodeTrackName(data, p, len);
                        }
                        p += len;
                        // meta（FF）属于 System 类消息，按 MIDI 规范会取消 running status。
                        runningStatus = -1;
                        if (metaType == 0x2F) break; // end of track
                        continue;
                    }
                    if (status == 0xF0 || status == 0xF7) // sysex：长度是 VLQ
                    {
                        int len;
                        if (!ReadVlq(data, p, end, out len, out used)) { error = "sysex 长度非法"; return null; }
                        p += used + len;
                        if (p > end) { error = "sysex 数据被截断"; return null; }
                        runningStatus = -1; // SysEx 同样取消 running status
                        continue;
                    }

                    int dataBytes;
                    if (type == 0xC0 || type == 0xD0) dataBytes = 1;
                    else dataBytes = 2;
                    if (p + dataBytes > end) { error = "MIDI 事件数据被截断"; return null; }
                    int d1 = data[p];
                    int d2 = dataBytes == 2 ? data[p + 1] : 0;
                    p += dataBytes;

                    if (type == 0x90 && d2 > 0) // note on
                    {
                        // key 用「通道 + 音高」，不含 note on/off 状态位，确保能与 note-off 配对。
                        int key = ((status & 0x0F) << 8) | d1;
                        Note n = new Note();
                        n.Tick = tick;
                        n.MidiPitch = d1;
                        n.DurationTicks = division / 4; // 缺省时长，note-off 时覆盖
                        n.Velocity = d2;
                        n.Channel = status & 0x0F;
                        Stack<Note> st;
                        if (!open.TryGetValue(key, out st)) { st = new Stack<Note>(); open[key] = st; }
                        st.Push(n);
                        notes.Add(n);
                        channelMask |= 1 << n.Channel;
                    }
                    else if (type == 0x80 || (type == 0x90 && d2 == 0)) // note off
                    {
                        int key = ((status & 0x0F) << 8) | d1;
                        Stack<Note> st;
                        if (open.TryGetValue(key, out st) && st.Count > 0)
                        {
                            Note n = st.Pop();
                            int dur = tick - n.Tick;
                            n.DurationTicks = dur < 1 ? Math.Max(1, division / 4) : dur;
                        }
                    }
                }
                tracks.Add(new TrackInfo { Name = trackName, Notes = notes, ChannelMask = channelMask });
                pos = end;
            }

            TrackInfo melody = PickMelodyTrack(tracks);
            if (melody == null)
            {
                error = "曲子里没有找到音符";
                return null;
            }

            // 混合轨里可能同时有旋律和鼓点：通道 9 是打击乐，直接丢掉，不要跟着弹成噪音。
            var melodyNotes = new List<Note>();
            foreach (Note n in melody.Notes) if (n.Channel != 9) melodyNotes.Add(n);
            if (melodyNotes.Count == 0)
            {
                error = "曲子里没有可弹奏的音符";
                return null;
            }

            // 把同一时刻附近的装饰音/和弦压缩成一个可弹奏的音符，
            // 否则跟弹模式下用户要在几十毫秒内连敲好几个键，听感也像乱弹。
            List<Note> picked = CollapseCloseNotes(melodyNotes, division);
            if (picked.Count == 0)
            {
                error = "曲子里没有找到可弹奏的音符";
                return null;
            }
            picked.Sort(delegate(Note a, Note b)
            {
                if (a.Tick != b.Tick) return a.Tick.CompareTo(b.Tick);
                return a.MidiPitch.CompareTo(b.MidiPitch);
            });

            int midiMin = picked[0].MidiPitch, midiMax = picked[0].MidiPitch;
            foreach (Note n in picked)
            {
                if (n.MidiPitch < midiMin) midiMin = n.MidiPitch;
                if (n.MidiPitch > midiMax) midiMax = n.MidiPitch;
            }
            foreach (Note n in picked) n.Pitch = NormalizePitch(n.MidiPitch, midiMin, midiMax);

            NormalizeTempos(tempos);
            var song = new Song();
            song.TicksPerQuarter = division;
            song.TempoUsPerQuarter = tempos[0].TempoUsPerQuarter;
            song.Tempos = tempos.ToArray();
            song.TrackName = melody.Name;
            song.Notes = picked.ToArray();
            int last = 0;
            foreach (Note n in song.Notes)
            {
                int e = n.Tick + n.DurationTicks;
                if (e > last) last = e;
            }
            song.TotalTicks = last;
            song.DurationMs = TicksToMs(song, last);
            return song;
        }

        /// <summary>
        /// 解析完整 MIDI（所有轨道、原始音高/力度/音色/控制器），供系统 GM 合成器播放，
        /// 以还原播放器里的真实音色。与 Parse()（挑主旋律供钢琴跟弹）并存。
        /// </summary>
        public static FullSong ParseFull(byte[] data, out string error)
        {
            error = null;
            if (data == null || data.Length < 14)
            {
                error = "文件过小";
                return null;
            }
            if (data[0] != (byte)'M' || data[1] != (byte)'T' || data[2] != (byte)'h' || data[3] != (byte)'d')
            {
                error = "不是有效的 MIDI 文件（缺少 MThd）";
                return null;
            }
            int headerLen = BE32(data, 4);
            if (headerLen < 6 || 8 + headerLen > data.Length)
            {
                error = "MIDI 文件头损坏";
                return null;
            }
            int format = BE16(data, 8);
            int ntrks = BE16(data, 10);
            int division = BE16(data, 12);
            if ((division & 0x8000) != 0) { error = "不支持 SMPTE 时间码的 MIDI"; return null; }
            if (division <= 0 || ntrks < 1 || ntrks > 64) { error = "MIDI 轨道/tick 划分非法"; return null; }
            if (format > 1) { error = "不支持 MIDI format " + format + "（仅支持 0/1）"; return null; }

            var tempos = new List<TempoChange>();
            tempos.Add(new TempoChange { Tick = 0, TempoUsPerQuarter = DefaultTempo });
            var events = new List<FullEvent>();
            int[] programs = new int[16]; // 默认 GM 钢琴 program 0
            int pos = 8 + headerLen;

            for (int t = 0; t < ntrks; t++)
            {
                if (pos + 8 > data.Length) { error = "轨道头被截断"; return null; }
                if (data[pos] != (byte)'M' || data[pos + 1] != (byte)'T' ||
                    data[pos + 2] != (byte)'r' || data[pos + 3] != (byte)'k')
                {
                    error = "轨道 " + t + " 缺少 MTrk";
                    return null;
                }
                int trackLen = BE32(data, pos + 4);
                int start = pos + 8;
                int end = start + trackLen;
                if (end > data.Length) { error = "轨道 " + t + " 数据被截断"; return null; }

                int tick = 0;
                int p = start;
                int runningStatus = -1;
                while (p < end)
                {
                    int vlq, used;
                    if (!ReadVlq(data, p, end, out vlq, out used)) { error = "轨道 " + t + " 的 delta-time 非法"; return null; }
                    p += used;
                    tick += vlq;
                    if (p >= end) break;

                    int statusByte = data[p];
                    int status;
                    if ((statusByte & 0x80) != 0)
                    {
                        status = statusByte; p++;
                        if (status < 0xF0) runningStatus = status;
                    }
                    else
                    {
                        if (runningStatus <= 0) { error = "轨道 " + t + " 出现无状态的 MIDI 事件"; return null; }
                        status = runningStatus;
                    }

                    int type = status & 0xF0;
                    if (status == 0xFF)
                    {
                        if (p >= end) { error = "meta 事件被截断"; return null; }
                        int metaType = data[p++];
                        int len;
                        if (!ReadVlq(data, p, end, out len, out used)) { error = "meta 长度非法"; return null; }
                        p += used;
                        if (p + len > end) { error = "meta 数据被截断"; return null; }
                        if (metaType == 0x51 && len >= 3)
                        {
                            int us = (data[p] << 16) | (data[p + 1] << 8) | data[p + 2];
                            if (us > 0)
                            {
                                TempoChange tc = new TempoChange { Tick = tick, TempoUsPerQuarter = us };
                                if (tick == 0) tempos[0] = tc;
                                else tempos.Add(tc);
                            }
                        }
                        p += len;
                        runningStatus = -1;
                        if (metaType == 0x2F) break;
                        continue;
                    }
                    if (status == 0xF0 || status == 0xF7)
                    {
                        int len;
                        if (!ReadVlq(data, p, end, out len, out used)) { error = "sysex 长度非法"; return null; }
                        p += used + len;
                        if (p > end) { error = "sysex 数据被截断"; return null; }
                        runningStatus = -1;
                        continue;
                    }

                    int dataBytes = (type == 0xC0 || type == 0xD0) ? 1 : 2;
                    if (p + dataBytes > end) { error = "MIDI 事件数据被截断"; return null; }
                    int d1 = data[p];
                    int d2 = dataBytes == 2 ? data[p + 1] : 0;
                    p += dataBytes;

                    int ch = status & 0x0F;
                    FullEvent ev = null;
                    if (type == 0x90 && d2 > 0)
                    {
                        ev = new FullEvent { Tick = tick, Kind = 0, Channel = ch, Data1 = d1, Data2 = d2 };
                    }
                    else if (type == 0x80 || (type == 0x90 && d2 == 0))
                    {
                        ev = new FullEvent { Tick = tick, Kind = 1, Channel = ch, Data1 = d1, Data2 = 0 };
                    }
                    else if (type == 0xC0)
                    {
                        programs[ch] = d1;
                        ev = new FullEvent { Tick = tick, Kind = 2, Channel = ch, Data1 = d1, Data2 = 0 };
                    }
                    else if (type == 0xB0)
                    {
                        ev = new FullEvent { Tick = tick, Kind = 3, Channel = ch, Data1 = d1, Data2 = d2 };
                    }
                    else if (type == 0xE0)
                    {
                        ev = new FullEvent { Tick = tick, Kind = 4, Channel = ch, Data1 = d1, Data2 = d2 };
                    }
                    // aftertouch (0xA0/0xD0) 会产生刺耳效果，忽略；保留 pitch bend 供弯音。
                    if (ev != null) events.Add(ev);
                }
                pos = end;
            }

            if (events.Count == 0) { error = "曲子里没有找到 MIDI 事件"; return null; }
            // 同一 tick：先 program/control、再 note-off、最后 note-on，避免同音高被误关。
            events.Sort(delegate(FullEvent a, FullEvent b)
            {
                if (a.Tick != b.Tick) return a.Tick.CompareTo(b.Tick);
                return a.Kind.CompareTo(b.Kind);
            });
            NormalizeTempos(tempos);

            var song = new FullSong();
            song.TicksPerQuarter = division;
            song.Tempos = tempos.ToArray();
            song.Events = events.ToArray();
            song.Programs = programs;
            int lastTick = 0;
            int noteCount = 0;
            foreach (FullEvent ev in events)
            {
                if (ev.Tick > lastTick) lastTick = ev.Tick;
                if (ev.Kind == 0) noteCount++;
            }
            song.TotalTicks = lastTick;
            song.NoteCount = noteCount;
            var stub = new Song { TicksPerQuarter = division, TempoUsPerQuarter = tempos[0].TempoUsPerQuarter,
                Tempos = tempos.ToArray() };
            song.DurationMs = TicksToMs(stub, lastTick);
            return song;
        }

        private static string DecodeTrackName(byte[] data, int p, int len)
        {
            try
            {
                Encoding enc = Encoding.GetEncoding("GB18030");
                return enc.GetString(data, p, len).TrimEnd('\0');
            }
            catch
            {
                return Encoding.Default.GetString(data, p, len).TrimEnd('\0');
            }
        }

        private static void NormalizeTempos(List<TempoChange> list)
        {
            list.Sort(delegate(TempoChange a, TempoChange b) { return a.Tick.CompareTo(b.Tick); });
            for (int i = list.Count - 1; i > 0; i--)
            {
                if (list[i].Tick == list[i - 1].Tick) list.RemoveAt(i - 1);
            }
            if (list.Count == 0) list.Add(new TempoChange { Tick = 0, TempoUsPerQuarter = DefaultTempo });
        }

        /// <summary>从多个音轨里挑主旋律：排除纯鼓轨和音符过少的轨，优先音区较高、重叠较少的轨。</summary>
        private static TrackInfo PickMelodyTrack(List<TrackInfo> tracks)
        {
            var candidates = new List<TrackInfo>();
            foreach (TrackInfo tr in tracks)
            {
                if (tr.Notes == null || tr.Notes.Count == 0) continue;
                // 通道 9 是打击乐，鼓点不能当旋律弹。
                if ((tr.ChannelMask & ~(1 << 9)) == 0) continue;
                candidates.Add(tr);
            }
            if (candidates.Count == 0) return null;

            int maxCount = 0;
            foreach (TrackInfo tr in candidates) if (tr.Notes.Count > maxCount) maxCount = tr.Notes.Count;
            int minCount = Math.Max(8, maxCount / 10);
            var substantial = new List<TrackInfo>();
            foreach (TrackInfo tr in candidates) if (tr.Notes.Count >= minCount) substantial.Add(tr);
            if (substantial.Count > 0) candidates = substantial;

            TrackInfo best = candidates[0];
            double bestAvg = AveragePitch(best) + NameBonus(best.Name);
            double bestOverlap = OverlapRatio(best);
            int bestCount = best.Notes.Count;

            for (int i = 1; i < candidates.Count; i++)
            {
                TrackInfo tr = candidates[i];
                double avg = AveragePitch(tr) + NameBonus(tr.Name);
                double overlap = OverlapRatio(tr);
                bool better;
                if (avg > bestAvg + 2)
                {
                    better = true;
                }
                else if (avg >= bestAvg - 2)
                {
                    // 音区接近时，重叠少（更像单声部旋律）或音符更多的轨更像主旋律。
                    better = overlap < bestOverlap - 0.05 ||
                             (Math.Abs(overlap - bestOverlap) <= 0.05 && tr.Notes.Count > bestCount);
                }
                else
                {
                    better = false;
                }
                if (better)
                {
                    best = tr; bestAvg = avg; bestOverlap = overlap; bestCount = tr.Notes.Count;
                }
            }
            return best;
        }

        private static double AveragePitch(TrackInfo tr)
        {
            long sum = 0;
            foreach (Note n in tr.Notes) sum += n.MidiPitch;
            return (double)sum / tr.Notes.Count;
        }

        private static double OverlapRatio(TrackInfo tr)
        {
            var sorted = new List<Note>(tr.Notes);
            sorted.Sort(delegate(Note a, Note b) { return a.Tick.CompareTo(b.Tick); });
            int overlap = 0;
            for (int i = 1; i < sorted.Count; i++)
            {
                if (sorted[i].Tick < sorted[i - 1].Tick + sorted[i - 1].DurationTicks) overlap++;
            }
            return (double)overlap / sorted.Count;
        }

        private static double NameBonus(string name)
        {
            string n = (name ?? string.Empty).ToLowerInvariant();
            if (n.Contains("melody") || n.Contains("vocal") || n.Contains("piano") ||
                n.Contains("旋律") || n.Contains("主音") || n.Contains("人声")) return 1.5;
            if (n.Contains("bass") || n.Contains("drum") || n.Contains("伴奏") ||
                n.Contains("低音") || n.Contains(" percussion")) return -1.5;
            return 0;
        }

        /// <summary>把 start tick 间隔小于 division/3 的音符合并：保留更长、更响、更高的那个。</summary>
        private static List<Note> CollapseCloseNotes(List<Note> notes, int division)
        {
            // division/3 对 480tick/四分音符的曲子约 1/12 音符，仍保留正常十六分音符；
            // 对星露谷这种 division=220、音符极密的曲子能把 3300 个音符压到约 240 个可弹音符。
            int gap = Math.Max(1, division / 3);
            var sorted = new List<Note>(notes);
            sorted.Sort(delegate(Note a, Note b)
            {
                if (a.Tick != b.Tick) return a.Tick.CompareTo(b.Tick);
                return a.MidiPitch.CompareTo(b.MidiPitch);
            });
            var result = new List<Note>();
            int i = 0;
            while (i < sorted.Count)
            {
                int j = i + 1;
                int lastTick = sorted[i].Tick;
                // 用「与上一个音符的间隔」而不是「与组首的间隔」成链合并，
                // 这样 5760/5818/5846 这种连续装饰音会被合成一个可弹的音。
                while (j < sorted.Count && sorted[j].Tick - lastTick < gap)
                {
                    lastTick = sorted[j].Tick;
                    j++;
                }
                Note pick = sorted[i];
                for (int k = i + 1; k < j; k++)
                {
                    Note n = sorted[k];
                    if (n.DurationTicks > pick.DurationTicks ||
                        (n.DurationTicks == pick.DurationTicks && n.Velocity > pick.Velocity) ||
                        (n.DurationTicks == pick.DurationTicks && n.Velocity == pick.Velocity && n.MidiPitch > pick.MidiPitch))
                    {
                        pick = n;
                    }
                }
                result.Add(pick);
                i = j;
            }
            return result;
        }

        /// <summary>tick → 毫秒（按 tempo 变化表换算）。纯函数。</summary>
        public static int TicksToMs(Song song, int ticks)
        {
            if (song == null || song.TicksPerQuarter <= 0 || ticks <= 0) return 0;
            long us = 0;
            int prevTick = 0;
            int tempo = song.TempoUsPerQuarter;
            if (song.Tempos != null && song.Tempos.Length > 0)
            {
                for (int i = 0; i < song.Tempos.Length; i++)
                {
                    TempoChange tc = song.Tempos[i];
                    if (tc.Tick <= prevTick) { tempo = tc.TempoUsPerQuarter; continue; }
                    if (tc.Tick >= ticks) break;
                    us += (long)(tc.Tick - prevTick) * tempo / song.TicksPerQuarter;
                    prevTick = tc.Tick;
                    tempo = tc.TempoUsPerQuarter;
                }
            }
            us += (long)(ticks - prevTick) * tempo / song.TicksPerQuarter;
            long ms = us / 1000L;
            if (ms > int.MaxValue) ms = int.MaxValue;
            return (int)ms;
        }

        /// <summary>第 index 个音符的起始毫秒（从 0 开始）。</summary>
        public static int NoteStartMs(Song song, int index)
        {
            if (song == null || song.Notes == null || index < 0 || index >= song.Notes.Length) return 0;
            return TicksToMs(song, song.Notes[index].Tick);
        }

        // ---- 自检用到的最小 MIDI 构造工具 ----
        private static byte[] Cat(params byte[][] parts)
        {
            int len = 0;
            foreach (byte[] p in parts) len += p.Length;
            byte[] result = new byte[len];
            int pos = 0;
            foreach (byte[] p in parts) { Buffer.BlockCopy(p, 0, result, pos, p.Length); pos += p.Length; }
            return result;
        }

        private static byte[] U16(int v) { return new byte[] { (byte)(v >> 8), (byte)v }; }
        private static byte[] U32(int v) { return new byte[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v }; }

        private static byte[] Vlq(int v)
        {
            var bytes = new List<byte>();
            bytes.Add((byte)(v & 0x7F));
            v >>= 7;
            while (v > 0) { bytes.Insert(0, (byte)((v & 0x7F) | 0x80)); v >>= 7; }
            return bytes.ToArray();
        }

        private static byte[] Header(int format, int tracks, int division)
        {
            return Cat(Encoding.ASCII.GetBytes("MThd"), U32(6), U16(format), U16(tracks), U16(division));
        }

        private static byte[] Track(params byte[][] events)
        {
            byte[] body = Cat(events);
            return Cat(Encoding.ASCII.GetBytes("MTrk"), U32(body.Length), body);
        }

        private static byte[] Tempo(int delta, int us)
        {
            return Cat(Vlq(delta), new byte[] { 0xFF, 0x51, 0x03, (byte)(us >> 16), (byte)(us >> 8), (byte)us });
        }

        private static byte[] ProgramChange(int delta, int channel, int program)
        {
            return Cat(Vlq(delta), new byte[] { (byte)(0xC0 | (channel & 0x0F)), (byte)program });
        }

        private static byte[] TrackName(int delta, string name)
        {
            byte[] s = Encoding.UTF8.GetBytes(name);
            return Cat(Vlq(delta), new byte[] { 0xFF, 0x03, (byte)s.Length }, s);
        }

        private static byte[] NoteOn(int delta, int pitch, int velocity)
        {
            return Cat(Vlq(delta), new byte[] { 0x90, (byte)pitch, (byte)velocity });
        }

        private static byte[] NoteOff(int delta, int pitch)
        {
            return Cat(Vlq(delta), new byte[] { 0x80, (byte)pitch, 0x00 });
        }

        private static byte[] EndTrack(int delta)
        {
            return Cat(Vlq(delta), new byte[] { 0xFF, 0x2F, 0x00 });
        }

        /// <summary>自检：最小单轨、多音轨旋律选择、过近装饰音合并、tempo 变化、损坏文件拒绝。</summary>
        public static bool Validate(out string reason)
        {
            reason = null;
            // format 0, 1 track, division 480；tempo=500000(120BPM)；
            // 音符 C4(60)/E4(64)/G4(67)/C5(72)，各持续 480 tick。
            byte[] mini = new byte[] {
                0x4D,0x54,0x68,0x64, 0,0,0,6, 0,0, 0,1, 0x01,0xE0,
                0x4D,0x54,0x72,0x6B, 0,0,0,44,
                0x00, 0xFF,0x51,0x03, 0x07,0xA1,0x20,
                0x00, 0x90,60,100,
                0x83,0x60, 0x80,60,0,
                0x00, 0x90,64,100,
                0x83,0x60, 0x80,64,0,
                0x00, 0x90,67,100,
                0x83,0x60, 0x80,67,0,
                0x00, 0x90,72,100,
                0x83,0x60, 0x80,72,0,
                0x00, 0xFF,0x2F,0x00
            };
            string error;
            Song s = Parse(mini, out error);
            if (s == null) { reason = "parse: " + error; return false; }
            if (s.Notes.Length != 4)
            {
                reason = "note count " + s.Notes.Length;
                return false;
            }
            if (s.TicksPerQuarter != 480 || s.TempoUsPerQuarter != 500000)
            {
                reason = "header/tempo wrong";
                return false;
            }
            if (s.Notes[0].MidiPitch != 60 || s.Notes[3].MidiPitch != 72)
            {
                reason = "pitch parse wrong";
                return false;
            }
            if (s.Notes[0].DurationTicks != 480 || s.Notes[3].Tick != 1440)
            {
                reason = "duration/tick wrong";
                return false;
            }
            // 音高折叠映射：min=60/max=72 → center=66 → 60→6、72→18。
            // 高八度的 84 应折回 18，而不是截断成 24；低两个八度的 36 也应折回 6（与 60 同键位）。
            if (s.Notes[0].Pitch != 6 || s.Notes[3].Pitch != 18 ||
                NormalizePitch(84, 60, 72) != 18 || NormalizePitch(36, 60, 72) != 6)
            {
                reason = "pitch normalize wrong";
                return false;
            }
            if (TicksToMs(s, 480) != 500 || NoteStartMs(s, 3) != 1500 || s.DurationMs != 2000)
            {
                reason = "tick to ms wrong";
                return false;
            }

            // 多音轨：主旋律在高音区，伴奏在低音区；只能留下主旋律的 3 个音符。
            byte[] multi = Cat(
                Header(1, 3, 480),
                Track(Tempo(0, 625000), EndTrack(0)),
                Track(TrackName(0, "Piano"),
                      NoteOn(0, 84, 80), NoteOff(240, 84),
                      NoteOn(0, 86, 80), NoteOff(240, 86),
                      NoteOn(0, 87, 80), NoteOff(240, 87),
                      EndTrack(0)),
                Track(TrackName(0, "Bass"),
                      NoteOn(0, 48, 60), NoteOff(240, 48),
                      NoteOn(0, 50, 60), NoteOff(240, 50),
                      NoteOn(0, 52, 60), NoteOff(240, 52),
                      EndTrack(0)));
            Song s2 = Parse(multi, out error);
            if (s2 == null) { reason = "multi-track parse: " + error; return false; }
            if (s2.Notes.Length != 3 || s2.Notes[0].MidiPitch != 84 || s2.Notes[2].MidiPitch != 87)
            {
                reason = "melody track selection wrong";
                return false;
            }
            if (s2.TempoUsPerQuarter != 625000 || TicksToMs(s2, 480) != 625)
            {
                reason = "multi-track tempo wrong";
                return false;
            }
            if (s2.Notes[0].Pitch != 11 || s2.Notes[2].Pitch != 14)
            {
                reason = "melody pitch normalize wrong";
                return false;
            }

            // 过近的装饰音成链合并：60/72/84 每次相隔 20 tick（< 80），保留更长的 84。
            byte[] close = Cat(
                Header(0, 1, 480),
                Track(Tempo(0, 500000),
                      NoteOn(0, 60, 80),
                      NoteOn(20, 72, 80),
                      NoteOn(20, 84, 80),
                      NoteOff(80, 60),
                      NoteOff(40, 72),
                      NoteOff(40, 84),
                      EndTrack(0)));
            Song s3 = Parse(close, out error);
            if (s3 == null) { reason = "close-note parse: " + error; return false; }
            if (s3.Notes.Length != 1 || s3.Notes[0].MidiPitch != 84)
            {
                reason = "close-note collapse wrong";
                return false;
            }

            // tempo 变化：0 tick 为 500000，240 tick 起改为 400000。
            byte[] tempoChange = Cat(
                Header(0, 1, 480),
                Track(Tempo(0, 500000),
                      NoteOn(0, 60, 80),
                      Tempo(240, 400000),
                      NoteOff(240, 60),
                      EndTrack(0)));
            Song s4 = Parse(tempoChange, out error);
            if (s4 == null) { reason = "tempo-change parse: " + error; return false; }
            if (TicksToMs(s4, 480) != 450)
            {
                reason = "tempo-change ms wrong: " + TicksToMs(s4, 480);
                return false;
            }

            // 音高映射边界：任意 MIDI 音高都落在 0~24
            for (int m = 0; m <= 127; m++)
            {
                int p = NormalizePitch(m, 0, 127);
                if (p < 0 || p >= MusicKeys.PitchCount) { reason = "pitch out of range"; return false; }
            }
            // 损坏文件与 format 2 必须被拒绝
            string badError;
            if (Parse(new byte[] { 1, 2, 3 }, out badError) != null) { reason = "bad file accepted"; return false; }
            byte[] format2 = Cat(
                Header(2, 1, 480),
                Track(Tempo(0, 500000), EndTrack(0)));
            if (Parse(format2, out badError) != null) { reason = "format 2 accepted"; return false; }

            // 完整事件解析：两条轨（旋律 + 贝斯）、program change、不同力度都要保留给 GM 合成器。
            byte[] fullSong = Cat(
                Header(1, 3, 480),
                Track(Tempo(0, 500000), EndTrack(0)),
                Track(ProgramChange(0, 0, 10), NoteOn(0, 84, 100), NoteOff(240, 84), EndTrack(0)),
                Track(ProgramChange(0, 1, 32), NoteOn(0, 48, 60), NoteOff(240, 48), EndTrack(0)));
            FullSong fs = ParseFull(fullSong, out badError);
            if (fs == null) { reason = "ParseFull: " + badError; return false; }
            if (fs.NoteCount != 2 || fs.Events.Length != 6)
            {
                reason = "full event count wrong: notes=" + fs.NoteCount + " events=" + fs.Events.Length;
                return false;
            }
            if (fs.Programs[0] != 10 || fs.Programs[1] != 32)
            {
                reason = "full program change wrong";
                return false;
            }
            bool hasVel100 = false, hasVel60 = false;
            foreach (FullEvent ev in fs.Events)
            {
                if (ev.Kind == 0 && ev.Data2 == 100) hasVel100 = true;
                if (ev.Kind == 0 && ev.Data2 == 60) hasVel60 = true;
            }
            if (!hasVel100 || !hasVel60) { reason = "full velocities lost"; return false; }
            // 完整解析也要拒绝损坏文件。
            if (ParseFull(new byte[] { 1, 2, 3 }, out badError) != null)
            {
                reason = "ParseFull accepted bad file";
                return false;
            }
            return true;
        }
    }
}
