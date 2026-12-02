using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace StardewDesktopPet
{
    /// <summary>
    /// 统一管理桌宠所有窗口的 Z 序，并识别前台的“无边框全屏”窗口（例如 LOL 的无边框模式）。
    ///
    /// 旧实现里气泡/食物/面板窗口各自硬编码 TopMost + WS_EX_TOPMOST，
    /// 因此关闭「窗口置顶」后只有宠物本体降级，气泡依旧盖在所有窗口之上；
    /// 而且 HWND_NOTOPMOST 会把窗口放到普通窗口组的最上面，全屏游戏仍可能被宠物压住。
    /// 现在所有窗口只通过这里的 Apply() 决定层级，并由 PetWindow 统一驱动。
    /// </summary>
    internal static class WindowZOrder
    {
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        private const uint SWP_NOMOVE = 0x0001;
        private const uint SWP_NOSIZE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint ZOrderFlags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);

        /// <summary>
        /// 窗口矩形是否盖满整块屏幕（留 2px 容差，兼容无边框窗口的阴影边/1px 偏移）。
        /// 普通最大化窗口只占 WorkingArea，不会被误判为全屏。
        /// </summary>
        public static bool CoversFullScreen(Rectangle windowRect, Rectangle screenBounds)
        {
            return windowRect.Left <= screenBounds.Left + 2 &&
                   windowRect.Top <= screenBounds.Top + 2 &&
                   windowRect.Right >= screenBounds.Right - 2 &&
                   windowRect.Bottom >= screenBounds.Bottom - 2;
        }

        // 桌面壁纸层、任务栏、桌面图标视图都不算“全屏程序”。
        public static bool IsDesktopClassName(string className)
        {
            if (string.IsNullOrEmpty(className)) return false;
            switch (className)
            {
                case "Progman":
                case "WorkerW":
                case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd":
                case "SysListView32":
                case "SHELLDLL_DefView":
                    return true;
                default:
                    return false;
            }
        }

        // 纯函数：是否需要临时让位。菜单弹出时不切换，避免菜单层级抖动、抢鼠标捕获。
        public static bool ShouldYieldToFullscreen(bool avoidFullscreen, bool menuOpen, bool fullscreenDetected)
        {
            return avoidFullscreen && !menuOpen && fullscreenDetected;
        }

        // 纯函数：最终是否置顶。配置置顶 且 没有在全屏让位，才为真。
        public static bool ShouldBeTopMost(bool configTopMost, bool yieldToFullscreen)
        {
            return configTopMost && !yieldToFullscreen;
        }

        /// <summary>返回前台那个盖满整块屏幕的窗口句柄；没有则返回 IntPtr.Zero。</summary>
        public static IntPtr FindForegroundFullscreenWindow()
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return IntPtr.Zero;

            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == (uint)Process.GetCurrentProcess().Id) return IntPtr.Zero;

            StringBuilder cls = new StringBuilder(128);
            GetClassName(hwnd, cls, cls.Capacity);
            if (IsDesktopClassName(cls.ToString())) return IntPtr.Zero;

            RECT r;
            if (!GetWindowRect(hwnd, out r)) return IntPtr.Zero;
            Rectangle rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            if (rect.Width <= 0 || rect.Height <= 0) return IntPtr.Zero;

            foreach (Screen scr in Screen.AllScreens)
            {
                if (CoversFullScreen(rect, scr.Bounds)) return hwnd;
            }
            return IntPtr.Zero;
        }

        /// <summary>
        /// topMost=true → 置顶组；否则先移出置顶组，再排到 behind（前台全屏窗口）之下。
        /// behind 传 IntPtr.Zero 时就是普通的“不置顶”。
        /// </summary>
        public static void Apply(IntPtr hwnd, bool topMost, IntPtr behind)
        {
            if (hwnd == IntPtr.Zero) return;
            if (topMost)
            {
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, ZOrderFlags);
                return;
            }

            SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, ZOrderFlags);
            if (behind != IntPtr.Zero && behind != hwnd)
            {
                // 直接排到全屏窗口后面：即便该游戏窗口是后激活的普通窗口，也不会被宠物盖住。
                SetWindowPos(hwnd, behind, 0, 0, 0, 0, ZOrderFlags);
            }
        }

        /// <summary>
        /// 让 hwnd 排在 lower 之上（进食时宠物本体必须盖住桌面食物）。
        /// 两者都已在同一个 Z 序组里，这里只调整组内顺序。
        /// </summary>
        public static void PlaceAbove(IntPtr hwnd, IntPtr lower)
        {
            if (hwnd == IntPtr.Zero || lower == IntPtr.Zero || hwnd == lower) return;
            SetWindowPos(hwnd, lower, 0, 0, 0, 0, ZOrderFlags);
        }
    }
}
