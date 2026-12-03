using System;
using System.IO;

namespace StardewDesktopPet
{
    /// <summary>
    /// 键盘弹琴：把键盘上 26 个英文字母按 QWERTY 顺序映射到 assets/music 的 25 个音高。
    ///
    /// 顺序取标准打字顺序 QWERTYUIOP / ASDFGHJKL / ZXCVBNM（共 26 个字母），
    /// 前 25 个依次对应音高 0~24（C3~C5），第 26 个字母 M 循环回音高 0（与 Q 同音）。
    /// 音符是 44032Hz 单声道 16-bit PCM，已由 build.bat 嵌入 exe（music_00.wav ~ music_24.wav）。
    /// </summary>
    public static class MusicKeys
    {
        // QWERTY 打字顺序；索引 % PitchCount 得到音高，故 M(索引25) 回到 0。
        public const string QwertyOrder = "QWERTYUIOPASDFGHJKLZXCVBNM";
        public const int PitchCount = 25;

        private static readonly byte[][] Clips = new byte[PitchCount][];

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

        /// <summary>音高索引 → 嵌入资源名（0~24 → music_00.wav ~ music_24.wav）。</summary>
        public static string ResourceName(int pitch)
        {
            if (pitch < 0 || pitch >= PitchCount) return null;
            return "music_" + pitch.ToString("00") + ".wav";
        }

        private static byte[] GetClip(int pitch)
        {
            if (pitch < 0 || pitch >= PitchCount) return null;
            byte[] cached = Clips[pitch];
            if (cached != null) return cached;

            string name = ResourceName(pitch);
            using (Stream s = typeof(MusicKeys).Assembly.GetManifestResourceStream(name))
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
            Clips[pitch] = cached;
            return cached;
        }

        /// <summary>按下一个字母键：找到对应音高并播放。返回是否成功受理。</summary>
        public static bool PlayLetter(char letter)
        {
            int pitch = LetterToPitch(letter);
            if (pitch < 0) return false;
            byte[] wav = GetClip(pitch);
            if (wav == null || wav.Length < 44) return false;
            // force=true：绕过「上一段还在响就跳过」的节流，保证每次按键都有音。
            return SoundEngine.Play(wav, ResourceName(pitch), true);
        }

        /// <summary>自检：26 个字母映射覆盖全部 25 个音高，且 25 个嵌入音符是标准 PCM。</summary>
        public static bool ValidateAll(out string badReason)
        {
            badReason = null;
            // 26 个字母必须全部映射成功，且只有 M 与 Q 重复（都落到 0）。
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

            for (int p = 0; p < PitchCount; p++)
            {
                byte[] d = GetClip(p);
                if (d == null || d.Length < 48 ||
                    d[0] != (byte)'R' || d[1] != (byte)'I' || d[2] != (byte)'F' || d[3] != (byte)'F' ||
                    d[8] != (byte)'W' || d[9] != (byte)'A' || d[10] != (byte)'V' || d[11] != (byte)'E' ||
                    BitConverter.ToInt16(d, 20) != 1 ||       // PCM
                    BitConverter.ToInt16(d, 22) != 1 ||       // mono
                    BitConverter.ToInt16(d, 34) != 16 ||      // 16 bit
                    BitConverter.ToInt32(d, 24) <= 0 ||
                    BitConverter.ToInt32(d, 40) < 2000 ||
                    BitConverter.ToInt32(d, 40) + 44 != d.Length ||
                    SoundEngine.GetDurationMs(d) < 100)
                {
                    badReason = ResourceName(p) + " (invalid PCM)";
                    return false;
                }
            }
            return true;
        }
    }
}
