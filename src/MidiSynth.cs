using System;
using System.Runtime.InteropServices;

namespace StardewDesktopPet
{
    /// <summary>
    /// 系统 GM 合成器输出（Windows multimedia MIDI API）。
    ///
    /// 早先 MIDI 演奏是把单个采样（原长笛，现钢琴）变速后逐音播放：单声道、固定音长、单音色，
    /// 听起来和播放器里的原曲差很远。这里改为把 MIDI 短消息发给系统合成器
    /// （本机是 Microsoft GS Wavetable Synth，32 复音），由它按 General MIDI 音色
    /// 还原钢琴/弦乐/贝斯、和弦、力度、延音和真实音长 —— 这才是"播放器里的声音"。
    ///
    /// 沙箱/远程会话里 midiOutOpen 可能返回 MMSYSERR_ALLOCATED(1)，此时 TryOpen 返回
    /// null，调用方回退到原来的钢琴单音方案，功能不会失效，只是音色降级。
    /// </summary>
    public sealed class MidiSynth : IDisposable
    {
        private const uint MIDI_MAPPER = 0xFFFFFFFF;
        private const uint CALLBACK_NULL = 0x00000000;
        private const uint MMSYSERR_NOERROR = 0;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct MidiOutCaps
        {
            public ushort wMid;
            public ushort wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szPname;
            public ushort wTechnology;
            public ushort wVoices;
            public ushort wNotes;
            public ushort wChannelMask;
            public uint dwSupport;
        }

        [DllImport("winmm.dll")]
        private static extern uint midiOutGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Ansi)]
        private static extern uint midiOutGetDevCaps(uint id, ref MidiOutCaps caps, uint cb);
        [DllImport("winmm.dll")]
        private static extern uint midiOutOpen(out IntPtr handle, uint deviceId,
            IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")]
        private static extern uint midiOutShortMsg(IntPtr handle, uint message);
        [DllImport("winmm.dll")]
        private static extern uint midiOutReset(IntPtr handle);
        [DllImport("winmm.dll")]
        private static extern uint midiOutClose(IntPtr handle);
        [DllImport("winmm.dll")]
        private static extern uint midiOutSetVolume(IntPtr handle, uint volume);

        private static readonly object Sync = new object();
        private IntPtr _handle = IntPtr.Zero;
        private int _lastVolume = -1;
        private bool _disposed;

        public bool Available { get { return _handle != IntPtr.Zero; } }

        private MidiSynth() { }

        /// <summary>列出系统 MIDI 输出设备名称（自检/诊断用）。</summary>
        public static string[] ListDevices()
        {
            try
            {
                uint n = midiOutGetNumDevs();
                var names = new string[n];
                int size = Marshal.SizeOf(typeof(MidiOutCaps));
                for (uint i = 0; i < n; i++)
                {
                    MidiOutCaps caps = new MidiOutCaps();
                    uint r = midiOutGetDevCaps(i, ref caps, (uint)size);
                    names[i] = r == MMSYSERR_NOERROR ? caps.szPname : ("device " + i);
                }
                return names;
            }
            catch
            {
                return new string[0];
            }
        }

        /// <summary>尝试打开系统默认合成器；打不开时返回 null 并给出原因，调用方回退到钢琴方案。</summary>
        public static MidiSynth TryOpen(out string reason)
        {
            reason = null;
            IntPtr h;
            uint r;
            try
            {
                r = midiOutOpen(out h, MIDI_MAPPER, IntPtr.Zero, IntPtr.Zero, CALLBACK_NULL);
                if (r != MMSYSERR_NOERROR)
                {
                    reason = "midiOutOpen failed: " + r;
                    return null;
                }
            }
            catch (Exception ex)
            {
                reason = ex.Message;
                return null;
            }
            if (h == IntPtr.Zero)
            {
                reason = "null MIDI handle";
                return null;
            }
            MidiSynth synth = new MidiSynth();
            synth._handle = h;
            return synth;
        }

        /// <summary>组装一个 MIDI 短消息（status 已含通道，data1/data2 为 7 位）。纯函数供自检覆盖。</summary>
        public static uint ShortMessage(int status, int data1, int data2)
        {
            return (uint)((status & 0xFF) | ((data1 & 0x7F) << 8) | ((data2 & 0x7F) << 16));
        }

        /// <summary>把 0~100 的音量换算成 midiOutSetVolume 的 16 位左右声道值。纯函数。</summary>
        public static uint VolumeWord(int percent)
        {
            int v = Math.Max(0, Math.Min(100, percent));
            int word = (int)Math.Round(v * 65535.0 / 100.0);
            return (uint)((word << 16) | word);
        }

        private bool Send(uint message)
        {
            if (_handle == IntPtr.Zero) return false;
            try
            {
                return midiOutShortMsg(_handle, message) == MMSYSERR_NOERROR;
            }
            catch
            {
                return false;
            }
        }

        public bool NoteOn(int channel, int pitch, int velocity)
        {
            return Send(ShortMessage(0x90 | (channel & 0x0F), pitch, velocity));
        }

        public bool NoteOff(int channel, int pitch)
        {
            return Send(ShortMessage(0x80 | (channel & 0x0F), pitch, 0));
        }

        public bool ProgramChange(int channel, int program)
        {
            return Send(ShortMessage(0xC0 | (channel & 0x0F), program, 0));
        }

        public bool ControlChange(int channel, int control, int value)
        {
            return Send(ShortMessage(0xB0 | (channel & 0x0F), control, value));
        }

        /// <summary>弯音轮：d1 为低 7 位、d2 为高 7 位（14 位值）。</summary>
        public bool SendPitchBend(int channel, int d1, int d2)
        {
            return Send(ShortMessage(0xE0 | (channel & 0x0F), d1, d2));
        }

        /// <summary>同步总音量（只在数值变化时调用，避免逐事件刷设备）。</summary>
        public void SyncVolume(int percent)
        {
            if (_handle == IntPtr.Zero || percent == _lastVolume) return;
            _lastVolume = percent;
            try { midiOutSetVolume(_handle, VolumeWord(percent)); } catch { }
        }

        /// <summary>发送 CC123（All Notes Off）到全部通道，避免切模式后音符悬挂。</summary>
        public void AllNotesOff()
        {
            for (int ch = 0; ch < 16; ch++) ControlChange(ch, 123, 0);
            if (_handle != IntPtr.Zero)
            {
                try { midiOutReset(_handle); } catch { }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (Sync)
            {
                if (_handle == IntPtr.Zero) return;
                try { AllNotesOff(); } catch { }
                try { midiOutClose(_handle); } catch { }
                _handle = IntPtr.Zero;
            }
        }

        /// <summary>自检：消息编码与音量换算（不实际打开设备，便于在无音频会话的环境运行）。</summary>
        public static bool Validate(out string reason)
        {
            reason = null;
            if (ShortMessage(0x90, 60, 100) != 0x00643C90 ||
                ShortMessage(0x80, 60, 0) != 0x00003C80 ||
                ShortMessage(0xC0, 5, 0) != 0x000005C0 ||
                ShortMessage(0xB0, 7, 120) != 0x007807B0)
            {
                reason = "MIDI short message encoding wrong";
                return false;
            }
            if (VolumeWord(0) != 0 || VolumeWord(100) != 0xFFFFFFFF ||
                (VolumeWord(50) & 0xFFFF) != ((VolumeWord(50) >> 16) & 0xFFFF))
            {
                reason = "MIDI volume word wrong";
                return false;
            }
            // 列举设备不应抛异常；没有设备是合法情况（会走钢琴降级）。
            try { ListDevices(); }
            catch (Exception ex) { reason = "MIDI device list: " + ex.Message; return false; }
            return true;
        }
    }
}
