using System;
using System.Drawing;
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



            bool createdNew;
            using (Mutex singleInstance = new Mutex(true, "StardewDesktopPet_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new PetWindow());
                return 0;
            }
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
            return true;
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

            int petCount = Enum.GetValues(typeof(PetType)).Length;
            int animCount = Enum.GetValues(typeof(PetAnim)).Length;
            int emoteCount = Enum.GetValues(typeof(EmoteType)).Length;
            int foodCount = 0;
            foreach (EmoteType em in Enum.GetValues(typeof(EmoteType)))
            {
                if (PixelSprites.IsFoodEmote(em)) foodCount++;
            }
            Console.WriteLine(string.Format(
                "SELF_TEST_OK: {0} pets x {1} anims x 2 frames + directional sprites + {2} emotes ({3} real foods) + action catalog + window Z-order + eating sequence + 4-frame walk cycle + 14 voice clips + audio pipeline verified.",
                petCount, animCount, emoteCount, foodCount));
            return 0;
        }
    }
}
