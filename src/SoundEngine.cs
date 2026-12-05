using System;
using System.Collections.Generic;
using System.IO;
using System.Media;

namespace StardewDesktopPet
{
    /// <summary>
    /// 全局唯一的 PCM 播放器。
    ///
    /// Win32 PlaySound(SND_ASYNC | SND_MEMORY) 要求 WAV 缓冲区在整个播放期间保持有效，
    /// 而且同一进程同一时刻只有一个异步声音通道。早期实现里
    ///     using (SoundPlayer p = new SoundPlayer(stream)) { p.Play(); }
    /// 会在 Play() 返回后立刻 Dispose()：Dispose 会 Stop() 并释放内部缓冲区，
    /// 于是声音被当场掐断，听感就是「完全没声音」或只有极短的一声「嗒」。
    /// 注意 PlaySync() 能正常发声，所以用同步播放做的探测发现不了这个缺陷。
    ///
    /// 这里改为按 clip 缓存常驻的 SoundPlayer（Load 一次，永不 Dispose），
    /// 并对「同一段还在响」做节流，避免长音效被下一口进食打断成卡带。
    /// </summary>
    public static class SoundEngine
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, SoundPlayer> Players =
            new Dictionary<string, SoundPlayer>();

        private static string _lastKey;
        private static int _lastStartTick;
        private static int _lastDurationMs;
        private static int _volume = 100;
        // MIDI 混音播放器：独立于节流与缓存字典，避免被宠物叫声打断 / 复用旧缓冲区。
        private static SoundPlayer _loopPlayer;
        private static string _loopKey;
        private static SoundPlayer _transientPlayer;

        public static int CachedClipCount
        {
            get { lock (Sync) { return Players.Count; } }
        }

        /// <summary>
        /// 统一音量 0~100。System.Media.SoundPlayer 本身没有音量接口，所以这里在加载时
        /// 按比例预缩放 16-bit PCM 样本（时长、音高不变）。改音量会清空常驻播放器缓存，
        /// 下次播放按新音量重新生成；拖动滑块不会无限堆积播放器。
        /// </summary>
        public static int Volume
        {
            get { lock (Sync) { return _volume; } }
            set
            {
                int v = Math.Max(0, Math.Min(100, value));
                lock (Sync)
                {
                    if (v == _volume) return;
                    _volume = v;
                    ResetPlayers();
                }
            }
        }

        private static void ResetPlayers()
        {
            foreach (SoundPlayer p in Players.Values)
            {
                try { p.Stop(); } catch { }
                // SoundPlayer 的 Dispose 只释放托管资源，此时没有声音在播，安全。
                try { p.Dispose(); } catch { }
            }
            Players.Clear();
            _lastKey = null;
            _lastStartTick = 0;
            _lastDurationMs = 0;
            StopLoop();
            StopTransient();
        }

        /// <summary>
        /// 返回按音量缩放后的 PCM WAV 副贝（头部 44 字节原样保留）。
        /// 只处理 16-bit PCM；其它格式或数据不足时原样复制。纯函数，供自检覆盖。
        /// </summary>
        public static byte[] ScalePcm(byte[] wav, int volumePercent)
        {
            if (wav == null || wav.Length < 44) return null;
            byte[] copy = (byte[])wav.Clone();
            int k = Math.Max(0, Math.Min(100, volumePercent));
            if (k == 100) return copy;
            // format tag 必须是 1（PCM）且位深 16，否则不碰样本。
            if (BitConverter.ToInt16(copy, 20) != 1 || BitConverter.ToInt16(copy, 34) != 16) return copy;
            int declared = BitConverter.ToInt32(copy, 40);
            int n = Math.Min(declared / 2, (copy.Length - 44) / 2);
            double gain = k / 100.0;
            for (int i = 0; i < n; i++)
            {
                int offset = 44 + i * 2;
                short s = BitConverter.ToInt16(copy, offset);
                double v = Math.Round(s * gain);
                if (v > short.MaxValue) v = short.MaxValue;
                if (v < short.MinValue) v = short.MinValue;
                short scaled = (short)v;
                copy[offset] = (byte)scaled;
                copy[offset + 1] = (byte)(scaled >> 8);
            }
            return copy;
        }

        /// <summary>从标准 PCM WAV 头计算时长（毫秒）；格式异常返回 0。</summary>
        public static int GetDurationMs(byte[] wav)
        {
            if (wav == null || wav.Length < 44) return 0;
            try
            {
                int channels = BitConverter.ToInt16(wav, 22);
                int rate = BitConverter.ToInt32(wav, 24);
                int bits = BitConverter.ToInt16(wav, 34);
                int dataSize = BitConverter.ToInt32(wav, 40);
                if (channels <= 0 || rate <= 0 || bits < 8 || dataSize <= 0) return 0;
                long bytesPerSec = (long)rate * channels * (bits / 8);
                if (bytesPerSec <= 0) return 0;
                return (int)((long)dataSize * 1000L / bytesPerSec);
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// 播放一段 WAV。返回 true 表示请求已受理（含「仍在播放所以跳过」），
        /// false 表示数据无效或音频设备异常，调用方应回退到其它提示方式。
        /// force=true 忽略节流，用于托盘的「试听」按钮。
        /// </summary>
        public static bool Play(byte[] wav, string key, bool force)
        {
            if (wav == null || wav.Length < 44) return false;
            if (string.IsNullOrEmpty(key)) key = "default";
            int volume = Volume;
            // SoundPlayer 没有音量接口：加载前按当前音量缩放样本。
            wav = ScalePcm(wav, volume);
            if (wav == null) return false;
            key = key + "@" + volume;
            int duration = GetDurationMs(wav);

            lock (Sync)
            {
                int now = Environment.TickCount;
                // SND_ASYNC 是进程级单通道：任何新声音都会先停掉正在播的那段，
                // 与 key 是否相同无关。叫声会轮换（cluck_0 -> cluck_1 ...），
                // 所以必须按「当前有无声音在播」做全局节流，否则 1.7 秒的长叫声
                // 会被 0.75 秒后的下一口进食打断成卡带。
                // 保护上限 500ms：长音效后半段仍允许用户主动操作立刻得到反馈。
                int guardMs = Math.Min(_lastDurationMs - 100, 500);
                if (!force && _lastKey != null && guardMs > 0 &&
                    now - _lastStartTick < guardMs)
                {
                    return true;
                }

                try
                {
                    SoundPlayer player;
                    if (!Players.TryGetValue(key, out player))
                    {
                        // 实例与内部 PCM 缓冲区必须常驻到进程结束，绝不能 using/Dispose。
                        player = new SoundPlayer(new MemoryStream(wav));
                        player.Load();
                        Players[key] = player;
                    }
                    player.Play();
                    _lastKey = key;
                    _lastStartTick = now;
                    _lastDurationMs = duration;
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// 循环播放一段预混好的 WAV（MIDI 自动播放）。与一次性音效分离：不受节流影响，
        /// 也不被宠物叫声打断。同一 key 反复调用会先停掉旧的播放器，避免叠加。
        /// </summary>
        public static bool PlayLoop(byte[] wav, string key)
        {
            if (wav == null || wav.Length < 44 || string.IsNullOrEmpty(key)) return false;
            wav = ScalePcm(wav, Volume);
            if (wav == null) return false;
            lock (Sync)
            {
                StopLoop();
                try
                {
                    SoundPlayer player = new SoundPlayer(new MemoryStream(wav));
                    player.Load();
                    player.PlayLooping();
                    _loopPlayer = player;
                    _loopKey = key;
                    // 让全局节流认为有声音在播，宠物叫声不会立刻插入打断旋律。
                    _lastKey = key;
                    _lastStartTick = Environment.TickCount;
                    _lastDurationMs = GetDurationMs(wav);
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>停止 MIDI 循环播放（切模式 / 全屏让位 / 退出时）。</summary>
        public static void StopLoop()
        {
            lock (Sync)
            {
                if (_loopPlayer != null)
                {
                    try { _loopPlayer.Stop(); } catch { }
                    try { _loopPlayer.Dispose(); } catch { }
                    _loopPlayer = null;
                }
                _loopKey = null;
            }
        }

        /// <summary>
        /// 播放一段一次性的预混 WAV（跟弹和弦）：每次都新建播放器，绝不复用旧缓冲区，
        /// 否则同一 key 会永远播放第一段混音。Win32 单通道会自然截断上一段，符合跟弹手感。
        /// </summary>
        public static bool PlayTransient(byte[] wav, string key)
        {
            if (wav == null || wav.Length < 44 || string.IsNullOrEmpty(key)) return false;
            wav = ScalePcm(wav, Volume);
            if (wav == null) return false;
            lock (Sync)
            {
                try
                {
                    if (_transientPlayer != null)
                    {
                        try { _transientPlayer.Stop(); } catch { }
                        try { _transientPlayer.Dispose(); } catch { }
                    }
                    SoundPlayer player = new SoundPlayer(new MemoryStream(wav));
                    player.Load();
                    player.Play();
                    _transientPlayer = player;
                    _lastKey = key;
                    _lastStartTick = Environment.TickCount;
                    _lastDurationMs = GetDurationMs(wav);
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>停止跟弹和弦的临时播放器。</summary>
        public static void StopTransient()
        {
            lock (Sync)
            {
                if (_transientPlayer != null)
                {
                    try { _transientPlayer.Stop(); } catch { }
                    try { _transientPlayer.Dispose(); } catch { }
                    _transientPlayer = null;
                }
            }
        }

        public static bool IsLooping { get { lock (Sync) { return _loopPlayer != null; } } }

        public static string LoopKey { get { lock (Sync) { return _loopKey; } } }

        /// <summary>自检/退出时用；返回上一段的时长。</summary>
        public static int LastDurationMs
        {
            get { lock (Sync) { return _lastDurationMs; } }
        }

        public static void StopAll()
        {
            lock (Sync)
            {
                _lastKey = null;
                _lastStartTick = 0;
                _lastDurationMs = 0;
                // 异步通道是进程级单例，停任意一个实例即可。
                foreach (SoundPlayer p in Players.Values)
                {
                    try { p.Stop(); } catch { }
                }
                StopLoop();
                StopTransient();
            }
        }
    }
}
