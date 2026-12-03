using System;
using System.Collections.Generic;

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
    /// 音高：MIDI note（0~127）整体平移到键盘弹琴的 25 个音高（0~24 = C3~C5）。
    /// 平移量取「让曲子音高范围居中」的偏移，再做 0~24 截断，保证任意曲子都能弹。
    /// 播放复用 MusicKeys 的变速音符（同一个 flute 基准音），不引入新素材。
    /// </summary>
    public static class MidiPlayer
    {
        /// <summary>一个音符：绝对 tick、原始 MIDI 音高、持续 tick、映射到 0~24 的键盘音高。</summary>
        public sealed class Note
        {
            public int Tick;
            public int MidiPitch;
            public int DurationTicks;
            public int Pitch; // 归一化后的 0~24 键盘音高
        }

        /// <summary>一首解析好的曲子。</summary>
        public sealed class Song
        {
            public int TicksPerQuarter;      // division（每四分音符 tick 数）
            public int TempoUsPerQuarter;    // 首个 tempo 事件（微秒/四分音符），默认 500000
            public Note[] Notes;             // 按 tick 升序
            public int TotalTicks;           // 最后一个音符结束 tick
            public int DurationMs;           // 曲子总时长（毫秒）
        }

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
        /// 把 MIDI 音高平移到 0~24：让曲子的音高范围居中于 12，再截断。
        /// 纯函数，供自检覆盖上下边界。
        /// </summary>
        public static int NormalizePitch(int midiPitch, int midiMin, int midiMax)
        {
            int center = (midiMin + midiMax) / 2;
            int p = midiPitch - center + 12;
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

            int tempo = 500000; // 默认 120 BPM
            var raw = new List<Note>(); // 未归一化的音符（Pitch 暂未填）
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
                // 每个通道+音高保存一个 note-on 的 tick 栈，用于配对 note-off
                var open = new Dictionary<int, Stack<int>>();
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
                        if (metaType == 0x51 && len >= 3 && tick == 0)
                        {
                            tempo = (data[p] << 16) | (data[p + 1] << 8) | data[p + 2];
                            if (tempo <= 0) tempo = 500000;
                        }
                        p += len;
                        if (metaType == 0x2F) break; // end of track
                        continue;
                    }
                    if (status == 0xF0 || status == 0xF7) // sysex：长度是 VLQ
                    {
                        int len;
                        if (!ReadVlq(data, p, end, out len, out used)) { error = "sysex 长度非法"; return null; }
                        p += used + len;
                        if (p > end) { error = "sysex 数据被截断"; return null; }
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
                        Stack<int> st;
                        if (!open.TryGetValue(key, out st)) { st = new Stack<int>(); open[key] = st; }
                        st.Push(tick);
                        var n = new Note();
                        n.Tick = tick;
                        n.MidiPitch = d1;
                        n.DurationTicks = division / 4; // 缺省时长，note-off 时覆盖
                        raw.Add(n);
                    }
                    else if (type == 0x80 || (type == 0x90 && d2 == 0)) // note off
                    {
                        int key = ((status & 0x0F) << 8) | d1;
                        Stack<int> st;
                        if (open.TryGetValue(key, out st) && st.Count > 0)
                        {
                            int onTick = st.Pop();
                            int dur = tick - onTick;
                            if (dur < 1) dur = division / 4;
                            // 找到对应的未定音符（同一 tick + 同一音高）补上时长
                            for (int i = raw.Count - 1; i >= 0; i--)
                            {
                                if (raw[i].Tick == onTick && raw[i].MidiPitch == d1 && raw[i].DurationTicks == division / 4)
                                {
                                    raw[i].DurationTicks = dur;
                                    break;
                                }
                            }
                        }
                    }
                }
                pos = end;
            }

            if (raw.Count == 0)
            {
                error = "曲子里没有找到音符";
                return null;
            }
            raw.Sort(delegate(Note a, Note b)
            {
                if (a.Tick != b.Tick) return a.Tick.CompareTo(b.Tick);
                return a.MidiPitch.CompareTo(b.MidiPitch);
            });

            int midiMin = raw[0].MidiPitch, midiMax = raw[0].MidiPitch;
            foreach (Note n in raw)
            {
                if (n.MidiPitch < midiMin) midiMin = n.MidiPitch;
                if (n.MidiPitch > midiMax) midiMax = n.MidiPitch;
            }
            foreach (Note n in raw) n.Pitch = NormalizePitch(n.MidiPitch, midiMin, midiMax);

            var song = new Song();
            song.TicksPerQuarter = division;
            song.TempoUsPerQuarter = tempo;
            song.Notes = raw.ToArray();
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

        /// <summary>tick → 毫秒（按 tempo 换算）。纯函数。</summary>
        public static int TicksToMs(Song song, int ticks)
        {
            if (song == null || song.TicksPerQuarter <= 0) return 0;
            long us = (long)ticks * song.TempoUsPerQuarter / song.TicksPerQuarter;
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

        /// <summary>自检：用一段内嵌的最小 MIDI（120BPM，4 个音符）验证解析与音高映射。</summary>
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
            // 音高居中映射：min=60/max=72 → center=66 → 60→6、72→18（都落在 0~24）。
            if (s.Notes[0].Pitch != 6 || s.Notes[3].Pitch != 18)
            {
                reason = "pitch normalize wrong";
                return false;
            }
            if (TicksToMs(s, 480) != 500 || NoteStartMs(s, 3) != 1500 || s.DurationMs != 2000)
            {
                reason = "tick to ms wrong";
                return false;
            }
            // 音高映射边界：任意 MIDI 音高都落在 0~24
            for (int m = 0; m <= 127; m++)
            {
                int p = NormalizePitch(m, 0, 127);
                if (p < 0 || p >= MusicKeys.PitchCount) { reason = "pitch out of range"; return false; }
            }
            // 损坏文件必须被拒绝
            string badError;
            if (Parse(new byte[] { 1, 2, 3 }, out badError) != null) { reason = "bad file accepted"; return false; }
            return true;
        }
    }
}
