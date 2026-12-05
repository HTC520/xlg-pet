using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace StardewDesktopPet
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                LayeredWindowHelper.SetProcessDPIAware();
            }
            catch
            {
                // Non-fatal on older OS
            }

            if (args != null && args.Length > 0 && args[0] == "--self-test")
            {
                return RunSelfTest();
            }

            // 双击 .mid 打开时，Windows 把文件路径作为命令行参数传进来。
            string midiPath = FindMidiPathArg(args);

            // 全局异常处理：UI 线程异常记录后继续运行，致命异常记录并提示日志位置。
            try
            {
                ErrorLog.InstallHandlers();
            }
            catch (Exception ex)
            {
                // 注册失败（极老的系统）不影响启动，只是没有日志。
                ErrorLog.Report("Startup", ex);
            }

            bool createdNew;
            using (Mutex singleInstance = new Mutex(true, "StardewDesktopPet_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    // 桌宠已在托盘常驻：第二个进程直接退出的话文件就打不开了。
                    // 把曲子投递到信箱，运行中的实例会在 tick 里取走并按设定方式演奏。
                    if (midiPath != null)
                    {
                        try { PetWindow.DropMidiOpenRequest(midiPath); }
                        catch (Exception ex) { ErrorLog.Report("MidiOpenRequest", ex); }
                    }
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                // 首个实例：把启动参数交给窗口，显示后直接导入演奏。
                Application.Run(new PetWindow(midiPath));
                return 0;
            }
        }

        /// <summary>从命令行参数里找出第一个存在的 .mid/.midi 路径（双击文件关联时由 Windows 传入）。</summary>
        internal static string FindMidiPathArg(string[] args)
        {
            if (args == null) return null;
            foreach (string arg in args)
            {
                if (string.IsNullOrEmpty(arg)) continue;
                string path = arg.Trim('"');
                string ext = Path.GetExtension(path);
                if (!string.Equals(ext, ".mid", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(ext, ".midi", StringComparison.OrdinalIgnoreCase)) continue;
                if (File.Exists(path)) return Path.GetFullPath(path);
            }
            return null;
        }

        /// <summary>文件关联的 open 命令（注册表写入与自检共用）。</summary>
        internal static string BuildMidiOpenCommand(string exePath)
        {
            return "\"" + exePath + "\" \"%1\"";
        }

        private static bool FramesDiffer(Bitmap a, Bitmap b)
        {
            if (a == null || b == null || a.Width != b.Width || a.Height != b.Height) return true;
            for (int y = 0; y < a.Height; y++)
            {
                for (int x = 0; x < a.Width; x++)
                {
                    if (a.GetPixel(x, y) != b.GetPixel(x, y)) return true;
                }
            }
            return false;
        }

        private static bool HasVisiblePixels(Bitmap bmp)
        {
            if (bmp == null) return false;
            for (int y = 0; y < bmp.Height; y++)
            {
                for (int x = 0; x < bmp.Width; x++)
                {
                    if (bmp.GetPixel(x, y).A != 0) return true;
                }
            }
            return false;
        }

        private static bool ValidateEating()
        {
            // 轴对齐 L 形靠近：进场锁定一个主轴，走完才切另一轴；双轴进入 4px 紧公差即到位。
            float vx, vy;
            int nextAxis;
            if (!PetWindow.ResolveFeedStep(100f, 20f, 5f, 4f, 0, out nextAxis, out vx, out vy) ||
                vx != 5f || vy != 0f || nextAxis != 0 ||
                !PetWindow.ResolveFeedStep(10f, 100f, 5f, 4f, 1, out nextAxis, out vx, out vy) ||
                vx != 0f || vy != 5f || nextAxis != 1 ||
                PetWindow.ResolveFeedStep(3f, 3f, 5f, 4f, 0, out nextAxis, out vx, out vy) ||
                vx != 0f || vy != 0f ||
                !PetWindow.ResolveFeedStep(100f, 2f, 5f, 4f, 0, out nextAxis, out vx, out vy) || vx != 5f)
            {
                Console.Error.WriteLine("Feed approach (L-shaped path) validation failed.");
                return false;
            }

            // 防「走路来回闪」：模拟两轴距离几乎相等的追食物过程，
            // 全程轴只切换 1 次、朝向最多变化 1 次（旧实现会每 tick 在 X/Y 间横跳）。
            float[] simStarts = { 100f, -100f };
            foreach (float startD in simStarts)
            {
                float simX = startD;
                float simY = startD < 0 ? -95f : 95f;
                int axis = 0;
                int switches = 0;
                int directionChanges = 0;
                int lastDir = -1;
                bool arrived = false;
                for (int tick = 0; tick < 300; tick++)
                {
                    float sx, sy;
                    int nx;
                    if (!PetWindow.ResolveFeedStep(simX, simY, 5f, 4f, axis,
                        out nx, out sx, out sy))
                    {
                        arrived = true;
                        break;
                    }
                    if (nx != axis) switches++;
                    axis = nx;
                    int dir = PetWindow.ResolveFacingDirection(sx, sy, true, false);
                    if (lastDir >= 0 && dir != lastDir) directionChanges++;
                    lastDir = dir;
                    simX -= sx;
                    simY -= sy;
                }
                if (!arrived || switches != 1 || directionChanges > 1 ||
                    Math.Abs(simX) > 4f || Math.Abs(simY) > 4f)
                {
                    Console.Error.WriteLine("Feed approach must not flip direction every tick.");
                    return false;
                }
            }

            // 动物 4 帧进食列序列：小鸡/兔子/猫整行 4 帧，鸭子抬头低头交替，大动物/狗用低头两帧。
            int[] chicken = { 0, 1, 2, 3 };
            int[] duck = { 0, 2, 1, 3 };
            int[] big = { 2, 3, 2, 3 };
            for (int i = 0; i < 4; i++)
            {
                if (PixelSprites.GetEatColumn(PetType.WhiteChicken, i) != chicken[i] ||
                    PixelSprites.GetEatColumn(PetType.Duck, i) != duck[i] ||
                    PixelSprites.GetEatColumn(PetType.Goat, i) != big[i] ||
                    PixelSprites.GetEatColumn(PetType.FarmDog, i) != big[i])
                {
                    Console.Error.WriteLine("Eat column validation failed at frame " + i);
                    return false;
                }
            }

            PetType[] eatPets =
            {
                PetType.WhiteChicken, PetType.Duck, PetType.Rabbit,
                PetType.Goat, PetType.FarmCat, PetType.FarmDog
            };
            foreach (PetType pt in eatPets)
            {
                for (int i = 0; i < 4; i++)
                {
                    Bitmap f = PixelSprites.GetPetEatFrame(pt, i, 0);
                    if (!HasVisiblePixels(f) ||
                        f.Width != PixelSprites.GetFrameWidth(pt) ||
                        f.Height != PixelSprites.GetFrameHeight(pt))
                    {
                        Console.Error.WriteLine("Animal eat frame validation failed: " + pt + " / " + i);
                        return false;
                    }
                }
            }
            if (!FramesDiffer(PixelSprites.GetPetEatFrame(PetType.WhiteChicken, 0, 0),
                              PixelSprites.GetPetEatFrame(PetType.WhiteChicken, 1, 0)))
            {
                Console.Error.WriteLine("Animal eat frames must not be identical.");
                return false;
            }

            // 人物进食统一使用同一张「站立」帧：5 人基底完全一致，
            // 不与喝咖啡 / 拍照帧相同，两帧（frame 0/1）也不再各是一张不同姿势。
            PetType[] humans =
            {
                PetType.Sebastian, PetType.Emily, PetType.Abigail, PetType.Haley, PetType.Penny
            };
            foreach (PetType human in humans)
            {
                if (PixelSprites.GetHumanEatRow(human) != 0 ||
                    FramesDiffer(PixelSprites.GetPetFrame(human, PetAnim.Eat, 0),
                                 PixelSprites.GetPetFrame(human, PetAnim.Idle, 0)) ||
                    FramesDiffer(PixelSprites.GetPetFrame(human, PetAnim.Eat, 0),
                                 PixelSprites.GetPetFrame(human, PetAnim.Eat, 1)) ||
                    !FramesDiffer(PixelSprites.GetPetFrame(human, PetAnim.Eat, 0),
                                  PixelSprites.GetPetFrame(human, PetAnim.Coffee, 0)))
                {
                    Console.Error.WriteLine("Human eat must use one shared standing frame: " + human);
                    return false;
                }
            }

            // 站立品尝：手中食物必须可见、逐口缩小、朝左时整体翻转。
            Bitmap handFull = PixelSprites.GetHumanEatFrame(PetType.Penny, EmoteType.Starfruit, 1, 0, 1, 0, 1);
            Bitmap handSmall = PixelSprites.GetHumanEatFrame(PetType.Penny, EmoteType.Starfruit, 1, 0, 1, 2, 4);
            Bitmap handLeft = PixelSprites.GetHumanEatFrame(PetType.Penny, EmoteType.Starfruit, 1, 0, 3, 0, 1);
            if (!HasVisiblePixels(handFull) || handFull.Width != 16 || handFull.Height != 32 ||
                !FramesDiffer(handFull, handSmall) || !FramesDiffer(handFull, handLeft))
            {
                Console.Error.WriteLine("Human eat composite validation failed.");
                return false;
            }
            Bitmap thumb = PixelSprites.GetFoodThumbnail(EmoteType.Starfruit, 10);
            if (!HasVisiblePixels(thumb) || thumb.Width < 3 || thumb.Width > 10 || thumb.Height > 10)
            {
                Console.Error.WriteLine("Food thumbnail validation failed.");
                return false;
            }

            if (StardewData.GetBiteCount(EmoteType.GiantPumpkin) != 4 ||
                StardewData.GetBiteCount(EmoteType.Starfruit) != 1 ||
                FoodOverlayForm.ResolveFoodScale(0, 4) != 1f ||
                FoodOverlayForm.ResolveFoodScale(1, 4) != 0.75f ||
                FoodOverlayForm.ResolveFoodScale(2, 4) != 0.5f ||
                FoodOverlayForm.ResolveFoodScale(3, 4) != 0.25f)
            {
                Console.Error.WriteLine("Bite progress validation failed.");
                return false;
            }

            // 分层窗口透明像素会穿透鼠标：辣椒等非透明区仅 22% 的素材必须靠
            // 极低 alpha 底色兜底才能点得到。校验兜底值非零且足够低（不挡视线）。
            if (FoodOverlayForm.ClickHitAlpha < 1 || FoodOverlayForm.ClickHitAlpha > 24)
            {
                Console.Error.WriteLine("Food click-hit alpha out of range.");
                return false;
            }

            string haleyLine = StardewData.GetBiteReaction(PetType.Haley, EmoteType.Starfruit, 1, 1);
            string pennyLine = StardewData.GetBiteReaction(PetType.Penny, EmoteType.GiantPumpkin, 4, 4);
            if (haleyLine.IndexOf("拍张照") < 0 || pennyLine.IndexOf("(4/4)") < 0)
            {
                Console.Error.WriteLine("Human eat dialogue validation failed.");
                return false;
            }
            return true;
        }

        private static bool ValidateVoices()
        {
            string badClip;
            if (!PetVoice.ValidateAllClips(out badClip))
            {
                Console.Error.WriteLine("Voice clip validation failed: " + badClip);
                return false;
            }
            // 键盘弹琴：26 字母按 QWERTY 顺序映射 25 个音高，M 循环回 0；25 段音符均可加载。
            string badMusic;
            if (!MusicKeys.ValidateAll(out badMusic) || !new PetConfig().MusicKeyboardEnabled)
            {
                Console.Error.WriteLine("Music keyboard validation failed: " + badMusic);
                return false;
            }
            // 音色与演奏模式的默认值：钢琴(0)、普通弹琴(0)，两种音色均可切换且配置字段存在。
            PetConfig defaults = new PetConfig();
            if (defaults.MusicInstrument != MusicKeys.InstrumentPiano || defaults.MidiMode != 0)
            {
                Console.Error.WriteLine("Music instrument/mode defaults wrong");
                return false;
            }
            // MIDI 演奏：解析 format 0、tempo/音高换算、音符范围、损坏文件拒绝。
            string badMidi;
            if (!MidiPlayer.Validate(out badMidi))
            {
                Console.Error.WriteLine("MIDI player validation failed: " + badMidi);
                return false;
            }
            // GM 合成器：短消息编码/音量换算（不打开设备，便于无音频会话环境自检）。
            string badSynth;
            if (!MidiSynth.Validate(out badSynth))
            {
                Console.Error.WriteLine("MIDI synth validation failed: " + badSynth);
                return false;
            }
            // 降级混音：全音符配对/和弦编组/力度/音高跨度/峰值限幅（不实际播放）。
            string badFallback;
            if (!MidiFallbackSpeaker.Validate(out badFallback))
            {
                Console.Error.WriteLine("MIDI fallback mixer validation failed: " + badFallback);
                return false;
            }
            PetConfig midiCfg = new PetConfig();
            // 默认：普通弹琴模式、尚未导入曲子（文件名允许为空）。
            if (midiCfg.MidiMode != 0 || midiCfg.MidiFile == null)
            {
                Console.Error.WriteLine("MIDI config validation failed.");
                return false;
            }
            // 双击 .mid 打开：命令行路径解析（大小写扩展名 / 引号 / 非 MIDI 参数 / 不存在文件）。
            if (FindMidiPathArg(null) != null ||
                FindMidiPathArg(new[] { "--self-test" }) != null ||
                FindMidiPathArg(new[] { "\"C:\\nope.MID\"" }) != null ||
                !string.Equals(BuildMidiOpenCommand("C:\\pet dir\\StardewPet.exe"),
                    "\"C:\\pet dir\\StardewPet.exe\" \"%1\"", StringComparison.Ordinal))
            {
                Console.Error.WriteLine("MIDI file-open argument validation failed.");
                return false;
            }
            if (PetVoice.AllClipNames.Length != 14 ||
                PetVoice.GetClipName(PetType.Duck, true) != "sing_duck.wav" ||
                PetVoice.GetClipName(PetType.Haley, true) != "sing_human_eat.wav" ||
                PetVoice.GetClipName(PetType.Haley, false) != null ||
                PetVoice.GetClipName(PetType.WhiteChicken, true) == null ||
                PetVoice.GetClipName(PetType.FarmDog, true) == null ||
                PetVoice.GetClipName(PetType.Rabbit, true) != null ||
                PetVoice.GetClipName(PetType.Furnace, true) != null ||
                !PetVoice.HasVoice(PetType.FarmCat) || PetVoice.HasVoice(PetType.Rabbit) ||
                !new PetConfig().AnimalVoiceEnabled)
            {
                Console.Error.WriteLine("Voice mapping / config validation failed.");
                return false;
            }
            // 定时自发声：默认开启，预设 15/25/45 + 自定义 5~240，每次在基准 ±2 内抖动，可关。
            PetConfig periodicCfg = new PetConfig();
            int[] voiceBases = { 15, 25, 45, 5, 60, 240 };
            for (int i = 0; i < voiceBases.Length; i++)
            {
                int lo = Math.Max(5, voiceBases[i] - 2);
                int hi = Math.Min(240, voiceBases[i] + 2);
                for (int seed = 0; seed < 12; seed++)
                {
                    int m = PetWindow.NextPeriodicVoiceMinutes(voiceBases[i], seed);
                    if (m < lo || m > hi)
                    {
                        Console.Error.WriteLine("Periodic voice minutes out of range: " + m);
                        return false;
                    }
                }
            }
            if (PetWindow.ClampPeriodicVoiceMinutes(1) != 5 ||
                PetWindow.ClampPeriodicVoiceMinutes(999) != 240 ||
                !periodicCfg.PeriodicVoiceEnabled || periodicCfg.PeriodicVoiceMinutes != 25)
            {
                Console.Error.WriteLine("Periodic voice config validation failed.");
                return false;
            }
            // 多个叫声必须轮换，不会每次都播同一段。
            string a = PetVoice.GetClipName(PetType.WhiteChicken, true);
            string b = PetVoice.GetClipName(PetType.WhiteChicken, true);
            if (a == b)
            {
                Console.Error.WriteLine("Voice round-robin validation failed.");
                return false;
            }

            // 时长必须落在合理区间（转码流水线不能把片段截断或拉长）。
            foreach (string clip in PetVoice.AllClipNames)
            {
                int ms = SoundEngine.GetDurationMs(PetVoice.GetClip(clip));
                if (ms < 80 || ms > 3000)
                {
                    Console.Error.WriteLine("Voice duration validation failed: " + clip + " " + ms + "ms");
                    return false;
                }
            }

            // 必须走真实的异步播放路径：过去只用 PlaySync 探测，
            // 漏掉了「Play() 之后 using Dispose 把声音掐断」这个缺陷。
            int before = SoundEngine.CachedClipCount;
            byte[] probe = PetVoice.GetClip("sing_duck.wav");
            if (!SoundEngine.Play(probe, "selftest_duck", true) ||
                SoundEngine.CachedClipCount != before + 1 ||
                !SoundEngine.Play(probe, "selftest_duck", false) ||
                SoundEngine.CachedClipCount != before + 1)
            {
                Console.Error.WriteLine("SoundEngine persistent-player validation failed.");
                return false;
            }
            SoundEngine.StopAll();

            // 音量：按比例缩放 16-bit PCM，头部与时长不变；越界音量会被夹到 0~100。
            byte[] half = SoundEngine.ScalePcm(probe, 50);
            byte[] muted = SoundEngine.ScalePcm(probe, 0);
            byte[] over = SoundEngine.ScalePcm(probe, 500);
            bool volumeOk = half != null && half.Length == probe.Length &&
                SoundEngine.GetDurationMs(half) == SoundEngine.GetDurationMs(probe) &&
                muted != null && BitConverter.ToInt16(muted, 44) == 0 &&
                over != null && over.Length == probe.Length &&
                Math.Abs(BitConverter.ToInt16(half, 44) - BitConverter.ToInt16(probe, 44) / 2) <= 1 &&
                Math.Abs(BitConverter.ToInt16(half, 200) - BitConverter.ToInt16(probe, 200) / 2) <= 1;
            if (volumeOk)
            {
                // 改音量会重建缓存，并按新音量正常播放。
                int restored = SoundEngine.Volume;
                try
                {
                    SoundEngine.Volume = 50;
                    volumeOk = SoundEngine.CachedClipCount == 0 &&
                        SoundEngine.Volume == 50 &&
                        SoundEngine.Play(probe, "selftest_volume", true) &&
                        SoundEngine.CachedClipCount == 1;
                    SoundEngine.Volume = 500; // 越界夹到 100
                    volumeOk = volumeOk && SoundEngine.Volume == 100 && SoundEngine.CachedClipCount == 0;
                    SoundEngine.Volume = restored;
                }
                catch
                {
                    SoundEngine.Volume = restored;
                    volumeOk = false;
                }
            }
            if (!volumeOk)
            {
                Console.Error.WriteLine("Sound volume validation failed.");
                return false;
            }
            SoundEngine.StopAll();
            return true;
        }

        /// <summary>
        /// 全局错误日志：以前没有任何全局异常处理，一出错桌宠就无声消失。
        /// 这里用临时文件验证「能写入、含异常信息与调用栈、5 秒内同一处重复异常被抑制、
        /// 不同异常照常各记一条」。
        /// </summary>
        // 日志探针：固定调用点，见 ValidateErrorLog。
        // 必须「真的抛出再捕获」：new 出来没抛过的异常没有调用栈。
        private static bool ErrorProbe(string message)
        {
            try
            {
                throw new InvalidOperationException(message);
            }
            catch (InvalidOperationException ex)
            {
                return ErrorLog.Report("SelfTest", ex);
            }
        }

        private static bool ValidateErrorLog()
        {
            string path = Path.Combine(Path.GetTempPath(), "StardewPet_selftest_error.log");
            ErrorLog.PathOverride = path;
            try
            {
                File.Delete(path);
                ErrorLog.Reset();
                // 探针必须从同一个调用点发出：日志按「异常 + 调用栈首帧」识别同一处错误，
                // 写在不同源码行上会被（正确地）当成不同的错误。
                bool first = ErrorProbe("ERRORLOG_PROBE_A");
                bool duplicate = ErrorProbe("ERRORLOG_PROBE_A");
                bool other = ErrorLog.Report("SelfTest2", new ApplicationException("ERRORLOG_PROBE_B"));
                string text = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
                if (!first || duplicate || !other ||
                    text.IndexOf("ERRORLOG_PROBE_A") < 0 ||
                    text.IndexOf("ERRORLOG_PROBE_B") < 0 ||
                    text.IndexOf("[SelfTest]") < 0 ||
                    text.IndexOf("ErrorProbe") < 0 ||        // 调用栈里有探针方法名（不依赖系统语言）
                    text.IndexOf("System.InvalidOperationException") < 0)
                {
                    Console.Error.WriteLine("Error log validation failed: first=" + first +
                        " duplicate=" + duplicate + " other=" + other + " length=" + text.Length);
                    return false;
                }
                // 第三条不同记录要带出「上一条被抑制」的计数。
                ErrorLog.Reset();
                ErrorProbe("ERRORLOG_PROBE_C");
                ErrorProbe("ERRORLOG_PROBE_C");
                ErrorLog.Report("SelfTest3", new ApplicationException("ERRORLOG_PROBE_D"));
                text = File.ReadAllText(path);
                if (text.IndexOf("+1 repeats") < 0)
                {
                    Console.Error.WriteLine("Error log repeat-suppression validation failed.");
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Error log validation threw: " + ex.Message);
                return false;
            }
            finally
            {
                try { File.Delete(path); } catch { }
                ErrorLog.PathOverride = null;
                ErrorLog.Reset();
            }
        }

        /// <summary>
        /// 走路姿势回归检查：大型农场动物水平行走必须取「侧面」行，
        /// 朝左要有镜像，且每方向必须用满 4 帧迈步循环。
        /// 旧实现把「右」映射到正面大脸站姿行，并把动画压成 2 帧。
        /// </summary>
        private static bool ValidateWalkAnimation()
        {
            if (PixelSprites.BigAnimalRow(0) != 0 || PixelSprites.BigAnimalRow(1) != 1 ||
                PixelSprites.BigAnimalRow(2) != 2 || PixelSprites.BigAnimalRow(3) != 1)
            {
                return false;
            }

            PetType[] big = { PetType.Goat, PetType.Sheep, PetType.WhiteCow, PetType.Ostrich };
            foreach (PetType pt in big)
            {
                if (!PixelSprites.NeedsLeftMirror(pt, 3) ||
                    PixelSprites.NeedsLeftMirror(pt, 1) ||
                    PixelSprites.GetWalkFrameCount(pt) != 4)
                {
                    return false;
                }
                Bitmap right = PixelSprites.GetPetFrame(pt, PetAnim.Walk, 0, 1);
                Bitmap left = PixelSprites.GetPetFrame(pt, PetAnim.Walk, 0, 3);
                Bitmap front = PixelSprites.GetPetFrame(pt, PetAnim.Walk, 0, 0);
                if (!FramesDiffer(right, front) || !FramesDiffer(left, front) ||
                    !FramesDiffer(right, left))
                {
                    Console.Error.WriteLine("Big animal walk frame regression: " + pt);
                    return false;
                }
            }

            foreach (PetType pt in Enum.GetValues(typeof(PetType)))
            {
                if (!PixelSprites.HasDirectionalSprites(pt) || pt == PetType.Furnace) continue;
                if (PixelSprites.GetWalkFrameCount(pt) != 4)
                {
                    Console.Error.WriteLine("Walk frame count regression: " + pt);
                    return false;
                }
                int distinct = 0;
                for (int f = 0; f < 4; f++)
                {
                    bool duplicate = false;
                    for (int g = 0; g < f; g++)
                    {
                        if (!FramesDiffer(PixelSprites.GetPetFrame(pt, PetAnim.Walk, f, 1),
                                          PixelSprites.GetPetFrame(pt, PetAnim.Walk, g, 1)))
                        {
                            duplicate = true;
                        }
                    }
                    if (!duplicate) distinct++;
                }
                if (distinct < 2)
                {
                    Console.Error.WriteLine("Walk cycle is not animated: " + pt);
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// 分辨率 / 显示器变更后的位置恢复：宠物必须被夹回「与它重叠最多的那块屏」的工作区内；
        /// 已经在可见位置时不能被挪动。纯函数，便于自检。
        /// </summary>
        private static bool ValidateScreenRecovery()
        {
            Rectangle[] screens =
            {
                new Rectangle(0, 0, 1920, 1040),      // 主屏工作区（任务栏占 40px）
                new Rectangle(1920, 0, 1080, 1080)    // 右侧副屏
            };
            Rectangle onSecond = new Rectangle(2400, 300, 64, 64);
            Rectangle onFirst = new Rectangle(500, 900, 64, 64);
            if (PetWindow.ResolveVisibleBounds(onSecond, screens) != screens[1] ||
                PetWindow.ResolveVisibleBounds(onFirst, screens) != screens[0] ||
                // 完全落在所有屏幕之外：取中心最近的屏
                PetWindow.ResolveVisibleBounds(new Rectangle(5000, 200, 64, 64), screens) != screens[1] ||
                PetWindow.ResolveVisibleBounds(new Rectangle(-1000, 200, 64, 64), screens) != screens[0])
            {
                return false;
            }
            if (PetWindow.ResolveVisibleBounds(onSecond, new Rectangle[0]) != Rectangle.Empty)
            {
                return false;
            }

            Size window = new Size(112, 118); // 64px 精灵 + 画布边距
            // 在屏内的合法位置：原样保留。
            Point keep = PetWindow.ClampIntoWorkArea(300, 300, window, screens[0], 24, 44, 10);
            // 掉到屏幕右边之外：夹回右边界。
            Point right = PetWindow.ClampIntoWorkArea(2000, 300, window, screens[0], 24, 44, 10);
            // 掉到屏幕下方之外：夹回底部（地板）。
            Point bottom = PetWindow.ClampIntoWorkArea(300, 2000, window, screens[0], 24, 44, 10);
            // 负坐标：夹回主屏左/上边界。
            Point neg = PetWindow.ClampIntoWorkArea(-500, -500, window, screens[0], 24, 44, 10);
            return keep.X == 300 && keep.Y == 300 &&
                   right.X == screens[0].Right - window.Width + 24 - 6 &&
                   bottom.Y == screens[0].Bottom - (window.Height - 10) &&
                   neg.X == screens[0].Left - 24 + 6 && neg.Y == screens[0].Top - 44 + 6;
        }

        /// <summary>
        /// 密码框里敲键盘不能冒出字符气泡：焦点控件是密码框（ES_PASSWORD）或按键是软件注入时，
        /// 只计数、不显示内容。纯函数，便于自检。
        /// </summary>
        private static bool ValidatePasswordPrivacy()
        {
            const int ES_PASSWORD = 0x0020;
            return InputMonitor.ShouldRevealText(false, 0) &&
                InputMonitor.ShouldRevealText(false, 0x50010000) &&
                !InputMonitor.ShouldRevealText(false, ES_PASSWORD) &&
                !InputMonitor.ShouldRevealText(false, ES_PASSWORD | 0x50010000) &&
                !InputMonitor.ShouldRevealText(true, 0);
        }

        /// <summary>
        /// 按键不打断行为回归检查：遍历全部 AIState 与开关组合，断言
        /// ApplyKeyReaction 返回的状态恒等于输入状态；只有在允许的状态下
        /// 才产出气泡文字。旧实现把状态强制切成 KeyboardDance，走路/开心/打盹
        /// 会被按键打断，18 tick 后又强制回 Idle。
        /// </summary>
        private static bool ValidateKeyInput()
        {
            PetWindow.AIState[] states = (PetWindow.AIState[])Enum.GetValues(typeof(PetWindow.AIState));
            bool[] flags = { false, true };
            foreach (PetWindow.AIState s in states)
            {
                foreach (bool menuOpen in flags)
                {
                    foreach (bool yielded in flags)
                    {
                        foreach (bool visible in flags)
                        {
                            foreach (bool enabled in flags)
                            {
                                string bubble;
                                PetWindow.AIState after = PetWindow.ApplyKeyReaction(
                                    s, menuOpen, yielded, visible, enabled,
                                    1, 0, 0, 0, "AB", out bubble);
                                if (after != s)
                                {
                                    Console.Error.WriteLine("Key input changed state: " + s +
                                        " -> " + after + " (menu=" + menuOpen + " yield=" + yielded +
                                        " visible=" + visible + " enabled=" + enabled + ")");
                                    return false;
                                }
                                bool focused = s == PetWindow.AIState.Drag ||
                                    s == PetWindow.AIState.Fall || s == PetWindow.AIState.Flee ||
                                    s == PetWindow.AIState.FeedApproach ||
                                    s == PetWindow.AIState.Eat || s == PetWindow.AIState.Action;
                                bool allowed = !menuOpen && !yielded && visible && enabled && !focused;
                                if (allowed && bubble != "AB")
                                {
                                    Console.Error.WriteLine("Key bubble missing in state " + s);
                                    return false;
                                }
                                if (!allowed && bubble != null)
                                {
                                    Console.Error.WriteLine("Key bubble leaked in state " + s);
                                    return false;
                                }
                            }
                        }
                    }
                }
            }
            // 鼠标点击气泡文字映射：L / R / M。
            string clickBubble;
            PetWindow.ApplyKeyReaction(PetWindow.AIState.Walk, false, false, true, true,
                0, 1, 0, 0, null, out clickBubble);
            if (clickBubble != "L") return false;
            PetWindow.ApplyKeyReaction(PetWindow.AIState.Walk, false, false, true, true,
                0, 0, 1, 0, null, out clickBubble);
            if (clickBubble != "R") return false;
            PetWindow.ApplyKeyReaction(PetWindow.AIState.Walk, false, false, true, true,
                0, 0, 0, 1, null, out clickBubble);
            if (clickBubble != "M") return false;
            return true;
        }

        /// <summary>
        /// 版本资源自检：资源管理器「属性 → 详细信息」必须能看到
        /// 文件说明 / 公司 / 产品 / 版权 / 文件版本。旧 exe 完全没有这些字段，
        /// 属性页空白，容易被当成无发布者信息的未知程序。
        /// 这里读的是 Win32 版本资源（FileVersionInfo），和用户在属性页看到的一致。
        /// </summary>
        private static bool ValidateAssemblyInfo()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                object[] title = asm.GetCustomAttributes(typeof(AssemblyTitleAttribute), false);
                object[] company = asm.GetCustomAttributes(typeof(AssemblyCompanyAttribute), false);
                object[] product = asm.GetCustomAttributes(typeof(AssemblyProductAttribute), false);
                object[] copyright = asm.GetCustomAttributes(typeof(AssemblyCopyrightAttribute), false);
                if (title.Length != 1 || company.Length != 1 || product.Length != 1 || copyright.Length != 1)
                {
                    Console.Error.WriteLine("Assembly metadata attributes missing.");
                    return false;
                }
                if (string.IsNullOrEmpty(((AssemblyTitleAttribute)title[0]).Title) ||
                    string.IsNullOrEmpty(((AssemblyCompanyAttribute)company[0]).Company) ||
                    string.IsNullOrEmpty(((AssemblyProductAttribute)product[0]).Product) ||
                    string.IsNullOrEmpty(((AssemblyCopyrightAttribute)copyright[0]).Copyright))
                {
                    Console.Error.WriteLine("Assembly metadata attributes empty.");
                    return false;
                }
                System.Diagnostics.FileVersionInfo vi =
                    System.Diagnostics.FileVersionInfo.GetVersionInfo(asm.Location);
                if (string.IsNullOrEmpty(vi.FileDescription) ||
                    string.IsNullOrEmpty(vi.CompanyName) ||
                    string.IsNullOrEmpty(vi.ProductName) ||
                    string.IsNullOrEmpty(vi.LegalCopyright) ||
                    vi.FileVersion != "0.0.12.0" ||
                    vi.ProductVersion != "0.0.12")
                {
                    Console.Error.WriteLine("Win32 version resource missing or wrong: desc=" +
                        vi.FileDescription + " company=" + vi.CompanyName +
                        " product=" + vi.ProductName + " copyright=" + vi.LegalCopyright +
                        " file=" + vi.FileVersion + " productVer=" + vi.ProductVersion);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Assembly info validation threw: " + ex.Message);
                return false;
            }
        }

        private static int RunSelfTest()
        {
            foreach (PetType pt in Enum.GetValues(typeof(PetType)))
            {
                foreach (PetAnim anim in Enum.GetValues(typeof(PetAnim)))
                {
                    Bitmap b0 = PixelSprites.GetPetFrame(pt, anim, 0);
                    Bitmap b1 = PixelSprites.GetPetFrame(pt, anim, 1);
                    int expectedW = PixelSprites.GetFrameWidth(pt);
                    int expectedH = PixelSprites.GetFrameHeight(pt);
                    if (b0 == null || b1 == null || b0.Width != expectedW || b0.Height != expectedH ||
                        b1.Width != expectedW || b1.Height != expectedH)
                    {
                        Console.Error.WriteLine("Sprite validation failed: " + pt + " / " + anim);
                        return 1;
                    }
                }

                if (PixelSprites.HasDirectionalSprites(pt) && pt != PetType.Furnace)
                {
                    Bitmap right = PixelSprites.GetPetFrame(pt, PetAnim.Walk, 0, 1);
                    Bitmap left = PixelSprites.GetPetFrame(pt, PetAnim.Walk, 0, 3);
                    if (!FramesDiffer(right, left))
                    {
                        Console.Error.WriteLine("Direction validation failed: " + pt);
                        return 8;
                    }
                }

                PetAction[] actions = PetActions.GetAvailable(pt);
                if (actions == null || actions.Length == 0)
                {
                    Console.Error.WriteLine("Action validation failed: " + pt);
                    return 6;
                }
            }

            foreach (EmoteType em in Enum.GetValues(typeof(EmoteType)))
            {
                Bitmap eb = PixelSprites.GetEmote(em);
                if (eb == null || eb.Width == 0 || eb.Height == 0)
                {
                    Console.Error.WriteLine("Emote validation failed: " + em);
                    return 2;
                }
            }

            PetConfig cfg = PetConfig.Load();
            string fortune = StardewData.GetDailyFortune();
            if (cfg == null || string.IsNullOrEmpty(fortune))
            {
                Console.Error.WriteLine("Config/Data validation failed.");
                return 3;
            }

            if (!PixelSprites.HasEmbeddedSprites())
            {
                Console.Error.WriteLine("Embedded sprite validation failed.");
                return 7;
            }

            if (Assembly.GetExecutingAssembly().GetManifestResourceStream("Starfruit.ico") == null)
            {
                Console.Error.WriteLine("App icon validation failed.");
                return 9;
            }

            for (int slot = 0; slot < 3; slot++)
            {
                Bitmap kb = PixelSprites.GetKeyboardProp(slot);
                if (kb == null || kb.Width != 20 || kb.Height != 7)
                {
                    Console.Error.WriteLine("Keyboard prop validation failed: " + slot);
                    return 4;
                }
            }

            InputStats stats = new InputStats();
            stats.RecordActivity(3, 1, 1, 0);
            if (stats.TodayKeyPresses != 3 || stats.TodayMouseClicks != 2 || stats.GetLast7Days().Count != 7)
            {
                Console.Error.WriteLine("InputStats validation failed.");
                return 5;
            }

            // 朝向必须由当前移动向量决定：食物在右侧时无论上一次漫步方向如何，都应朝右(1)。
            // 这条校验专门防止追食物时沿用 _walkDirX/_walkDirY 残留值导致“倒着走”。
            int[,] facingCases = new int[,]
            {
                // dx, dy, freeRoam, 期望方向
                { 100, 0, 1, 1 },      // 食物在右 → 右
                { -100, 0, 1, 3 },     // 食物在左 → 左
                { 100, -80, 1, 1 },    // 右上但水平为主 → 仍朝右
                { 0, -100, 1, 2 },     // 正上 → 上
                { 0, 100, 1, 0 },      // 正下 → 下
                { 100, -80, 0, 1 }     // 非自由漫步忽略垂直分量 → 右
            };
            for (int i = 0; i < facingCases.GetLength(0); i++)
            {
                int actual = PetWindow.ResolveFacingDirection(
                    facingCases[i, 0], facingCases[i, 1], facingCases[i, 2] != 0, false);
                if (actual != facingCases[i, 3])
                {
                    Console.Error.WriteLine("Facing direction validation failed at case " + i +
                        ": expected " + facingCases[i, 3] + ", got " + actual);
                    return 10;
                }
            }

            // 海莉跳舞/坐下的两帧都必须有画面：她表里 R8-C3 是空白帧，
            // 误用会出现"一帧有、一帧空"的闪烁。
            foreach (PetAnim anim in new[] { PetAnim.Dance, PetAnim.Sit })
            {
                for (int f = 0; f < 2; f++)
                {
                    if (!HasVisiblePixels(PixelSprites.GetPetFrame(PetType.Haley, anim, f)))
                    {
                        Console.Error.WriteLine("Haley animation frame validation failed: " + anim + " / " + f);
                        return 11;
                    }
                }
            }

            if (PixelSprites.GetPetDisplayName(PetType.Penny) != "潘妮" ||
                PetActions.GetLabel(PetType.Haley, PetAction.Coffee) != "拍照")
            {
                Console.Error.WriteLine("Character label validation failed.");
                return 12;
            }

            // 窗口层级规则：关掉置顶 / 正在为全屏游戏让位时，气泡等所有窗口都不能置顶。
            // 全屏判定必须只认「盖满整块屏幕」的窗口，普通最大化窗口（工作区）不算。
            Rectangle screenBounds = new Rectangle(0, 0, 1920, 1080);
            bool fullscreenRulesOk =
                WindowZOrder.CoversFullScreen(new Rectangle(0, 0, 1920, 1080), screenBounds) &&
                !WindowZOrder.CoversFullScreen(new Rectangle(0, 0, 1920, 1040), screenBounds) &&
                WindowZOrder.CoversFullScreen(new Rectangle(-2, -1, 1921, 1080), screenBounds) &&
                WindowZOrder.IsDesktopClassName("Progman") &&
                WindowZOrder.IsDesktopClassName("Shell_TrayWnd") &&
                !WindowZOrder.IsDesktopClassName("RiotWindowClass") &&
                WindowZOrder.ShouldYieldToFullscreen(true, false, true) &&
                !WindowZOrder.ShouldYieldToFullscreen(true, true, true) &&
                !WindowZOrder.ShouldYieldToFullscreen(false, false, true) &&
                !WindowZOrder.ShouldYieldToFullscreen(true, false, false) &&
                WindowZOrder.ShouldBeTopMost(true, false) &&
                !WindowZOrder.ShouldBeTopMost(true, true) &&
                !WindowZOrder.ShouldBeTopMost(false, false) &&
                new PetConfig().AvoidFullscreen;
            if (!fullscreenRulesOk)
            {
                Console.Error.WriteLine("Window Z-order validation failed.");
                return 13;
            }

            if (!ValidateEating())
            {
                Console.Error.WriteLine("Eating sequence validation failed.");
                return 14;
            }

            if (!ValidateVoices())
            {
                Console.Error.WriteLine("Pet voice validation failed.");
                return 15;
            }

            if (!ValidateWalkAnimation())
            {
                Console.Error.WriteLine("Walk animation validation failed.");
                return 16;
            }

            if (!ValidateErrorLog())
            {
                Console.Error.WriteLine("Global error log validation failed.");
                return 17;
            }

            if (!ValidateScreenRecovery())
            {
                Console.Error.WriteLine("Screen-change recovery validation failed.");
                return 18;
            }

            if (!ValidatePasswordPrivacy())
            {
                Console.Error.WriteLine("Password-field privacy validation failed.");
                return 19;
            }

            if (new PetConfig().Volume != 100)
            {
                Console.Error.WriteLine("Default volume validation failed.");
                return 20;
            }

            if (!ValidateAssemblyInfo())
            {
                Console.Error.WriteLine("Assembly info validation failed.");
                return 21;
            }

            if (!ValidateKeyInput())
            {
                Console.Error.WriteLine("Key input does not preserve pet behavior.");
                return 22;
            }

            int petCount = Enum.GetValues(typeof(PetType)).Length;
            int animCount = Enum.GetValues(typeof(PetAnim)).Length;
            int emoteCount = Enum.GetValues(typeof(EmoteType)).Length;
            int foodCount = 0;
            foreach (EmoteType em in Enum.GetValues(typeof(EmoteType)))
            {
                if (PixelSprites.IsFoodEmote(em)) foodCount++;
            }
            Console.WriteLine(string.Format(
                "SELF_TEST_OK: {0} pets x {1} anims x 2 frames + directional sprites + {2} emotes ({3} real foods) + action catalog + window Z-order + eating sequence + 4-frame walk cycle + 14 voice clips + audio pipeline/volume + food click-hit + periodic voice (15/25/45 + custom, ±2min) + keyboard piano (26 keys/25 pitches, piano/flute timbre switch) + MIDI import/auto(follow-loop)/follow/melody-track/full-events/GM-synth/chord-preserving fallback mixer + instrument/mode memory + double-click .mid open + file association + error log + screen-change recovery + password-field privacy + version resources + non-interrupting key input verified.",
                petCount, animCount, emoteCount, foodCount));
            return 0;
        }
    }
}
