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

        public static int CachedClipCount
        {
            get { lock (Sync) { return Players.Count; } }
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
            }
        }
    }
}
