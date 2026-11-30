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

            int petCount = Enum.GetValues(typeof(PetType)).Length;
            int animCount = Enum.GetValues(typeof(PetAnim)).Length;
            int emoteCount = Enum.GetValues(typeof(EmoteType)).Length;
            int foodCount = 0;
            foreach (EmoteType em in Enum.GetValues(typeof(EmoteType)))
            {
                if (PixelSprites.IsFoodEmote(em)) foodCount++;
            }
            Console.WriteLine(string.Format(
                "SELF_TEST_OK: {0} pets x {1} anims x 2 frames + directional sprites + {2} emotes ({3} real foods) + action catalog + window Z-order verified.",
                petCount, animCount, emoteCount, foodCount));
            return 0;
        }
    }
}
