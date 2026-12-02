using System;
using System.Collections.Generic;
using System.IO;

namespace StardewDesktopPet
{
    /// <summary>
    /// 真实角色叫声：素材来自 assets/sing（星露谷的 4-bit MS ADPCM 音频）。
    /// 这些文件已由 tools/decode_sing.py 转成标准 PCM WAV 并嵌入 exe，
    /// 因为 System.Media.SoundPlayer 只保证 PCM 能稳定播放。
    /// 关闭开关或角色没有对应音效时，调用方回退到 RetroAudio 的复古程序音。
    /// </summary>
    public static class PetVoice
    {
        public static bool Enabled { get; set; }

        private static readonly Dictionary<string, byte[]> Clips = new Dictionary<string, byte[]>();
        private static readonly Dictionary<PetType, int> Counters = new Dictionary<PetType, int>();

        public static readonly string[] AllClipNames =
        {
            "sing_cluck_0.wav", "sing_cluck_1.wav", "sing_cluck_2.wav",
            "sing_duck.wav",
            "sing_goat_0.wav", "sing_goat_1.wav",
            "sing_cow_0.wav", "sing_cow_1.wav", "sing_cow_2.wav",
            "sing_cat_0.wav", "sing_cat_1.wav",
            "sing_dog_bark.wav", "sing_dog_pant.wav",
            "sing_human_eat.wav"
        };

        static PetVoice()
        {
            Enabled = true;
        }

        // 同一角色的多个叫声轮流播放，避免每次都听到同一段。
        private static string Pick(PetType pet, params string[] names)
        {
            if (names == null || names.Length == 0) return null;
            int n;
            if (!Counters.TryGetValue(pet, out n)) n = 0;
            Counters[pet] = n + 1;
            return "sing_" + names[n % names.Length] + ".wav";
        }

        /// <summary>eating=true 为进食/咀嚼，false 为抚摸、动作、切换伙伴等互动。</summary>
        public static string GetClipName(PetType pet, bool eating)
        {
            switch (pet)
            {
                case PetType.BlueChicken:
                case PetType.WhiteChicken:
                case PetType.GoldenChicken:
                case PetType.VoidChicken:
                case PetType.Ostrich: // 鸵鸟同属家禽，复用咯咯叫
                    return Pick(pet, "cluck_0", "cluck_1", "cluck_2");
                case PetType.Duck:
                    return "sing_duck.wav";
                case PetType.Goat:
                case PetType.Sheep: // 绵羊未提供专属素材，复用山羊
                    return Pick(pet, "goat_0", "goat_1");
                case PetType.WhiteCow:
                    return Pick(pet, "cow_0", "cow_1", "cow_2");
                case PetType.FarmCat:
                    return Pick(pet, "cat_0", "cat_1");
                case PetType.FarmDog:
                    return Pick(pet, "dog_bark", "dog_pant");
                case PetType.Sebastian:
                case PetType.Emily:
                case PetType.Abigail:
                case PetType.Haley:
                case PetType.Penny:
                    // 人物只有「吃东西」音效，其它互动沿用复古 chirp。
                    return eating ? "sing_human_eat.wav" : null;
                default: // Rabbit / Furnace 没有对应素材
                    return null;
            }
        }

        public static bool HasVoice(PetType pet)
        {
            return GetClipName(pet, true) != null;
        }

        public static byte[] GetClip(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            byte[] cached;
            if (Clips.TryGetValue(name, out cached)) return cached;

            using (Stream s = typeof(PetVoice).Assembly.GetManifestResourceStream(name))
            {
                if (s == null) return null;
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[8192];
                    int read;
                    while ((read = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, read);
                    cached = ms.ToArray();
                }
            }
            Clips[name] = cached;
            return cached;
        }

        /// <summary>播放成功返回 true；没有对应音效或音频设备异常时返回 false，由调用方回退。</summary>
        public static bool Play(PetType pet, bool eating)
        {
            return PlayCore(pet, eating, false);
        }

        /// <summary>托盘「试听」专用：忽略节流，且不受开关状态影响。</summary>
        public static bool TestPlay(PetType pet)
        {
            return PlayCore(pet, true, true);
        }

        private static bool PlayCore(PetType pet, bool eating, bool force)
        {
            if (!Enabled) return false;
            string name = GetClipName(pet, eating);
            byte[] wav = GetClip(name);
            if (wav == null || wav.Length < 44) return false;
            // 常驻播放器：不能用 using(SoundPlayer) + 异步 Play()，否则声音会被立刻掐断。
            return SoundEngine.Play(wav, name, force);
        }

        /// <summary>
        /// 自检用：所有嵌入音效必须是标准的 22050Hz 单声道 16-bit PCM，
        /// 且波形不能削波、不能是静音、不能有明显直流偏移或首尾爆音。
        /// </summary>
        public static bool ValidateAllClips(out string badName)
        {
            badName = null;
            foreach (string name in AllClipNames)
            {
                byte[] d = GetClip(name);
                if (d == null || d.Length < 48 ||
                    d[0] != (byte)'R' || d[1] != (byte)'I' || d[2] != (byte)'F' || d[3] != (byte)'F' ||
                    d[8] != (byte)'W' || d[9] != (byte)'A' || d[10] != (byte)'V' || d[11] != (byte)'E' ||
                    BitConverter.ToInt16(d, 20) != 1 ||       // PCM
                    BitConverter.ToInt16(d, 22) != 1 ||       // mono
                    BitConverter.ToInt32(d, 24) != 22050 ||   // 标准采样率，避免兼容性/音高问题
                    BitConverter.ToInt16(d, 34) != 16 ||      // 16 bit
                    BitConverter.ToInt32(d, 40) < 2000 ||     // data bytes
                    BitConverter.ToInt32(d, 40) + 44 != d.Length ||
                    SoundEngine.GetDurationMs(d) < 80)
                {
                    badName = name + " (header)";
                    return false;
                }

                int n = BitConverter.ToInt32(d, 40) / 2;
                long sum = 0;
                long sumSq = 0;
                int peak = 0;
                int clipped = 0;
                // A wrong MS ADPCM decode injects a hard jump at every 128-sample
                // block boundary. At 22050 Hz that becomes a periodic impulse
                // train every 64 samples (~345 Hz "electrical" buzz). Compare the
                // mean sample-to-sample jump for each residue class mod 64 with
                // the global mean: clean clips stay below ~1.5x, a broken decode
                // reaches 3x-15x.
                double sumDiff = 0;
                double[] residueSum = new double[64];
                int[] residueCount = new int[64];
                short prev = 0;
                for (int i = 0; i < n; i++)
                {
                    short s = BitConverter.ToInt16(d, 44 + i * 2);
                    int a = s < 0 ? -s : s;
                    if (a > peak) peak = a;
                    if (a >= 32767) clipped++;
                    sum += s;
                    sumSq += (long)s * s;
                    if (i > 0)
                    {
                        double diff = Math.Abs((double)s - prev);
                        sumDiff += diff;
                        int r = i & 63;
                        residueSum[r] += diff;
                        residueCount[r]++;
                    }
                    prev = s;
                }
                double meanDiff = sumDiff / Math.Max(1, n - 1);
                double worstDiff = 0;
                for (int r = 0; r < 64; r++)
                {
                    double m = residueSum[r] / Math.Max(1, residueCount[r]);
                    if (m > worstDiff) worstDiff = m;
                }
                double buzzRatio = worstDiff / Math.Max(meanDiff, 0.000001);
                double dc = (double)sum / Math.Max(1, n);
                double rms = Math.Sqrt((double)sumSq / Math.Max(1, n));
                if (buzzRatio > 2.0)
                {
                    badName = name + " (block-boundary buzz x" + buzzRatio.ToString("F1") + ")";
                    return false;
                }
                if (clipped > 0 || peak > 30000 || peak < 3000 || rms < 250 ||
                    Math.Abs(dc) > 400 ||
                    Math.Abs(BitConverter.ToInt16(d, 44)) > peak * 0.2 ||
                    Math.Abs(BitConverter.ToInt16(d, 44 + (n - 1) * 2)) > peak * 0.2)
                {
                    badName = name + " (waveform peak=" + peak + " rms=" + (int)rms +
                              " dc=" + (int)dc + " clipped=" + clipped + ")";
                    return false;
                }
            }
            foreach (PetType pt in Enum.GetValues(typeof(PetType)))
            {
                string clip = GetClipName(pt, true);
                if (clip != null && GetClip(clip) == null)
                {
                    badName = clip + " (missing resource)";
                    return false;
                }
            }
            return true;
        }
    }
}
