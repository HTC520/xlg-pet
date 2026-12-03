using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace StardewDesktopPet
{
    public sealed class InputMonitor : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WH_MOUSE_LL = 14;

        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;

        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int WM_MBUTTONDOWN = 0x0207;

        private delegate IntPtr LowLevelHookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelHookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        private readonly LowLevelHookProc _kbProc;
        private readonly LowLevelHookProc _mouseProc;
        private IntPtr _kbHookId = IntPtr.Zero;
        private IntPtr _mouseHookId = IntPtr.Zero;

        // Track pressed virtual keys to avoid counting OS key-repeat holds as multiple presses
        private readonly HashSet<uint> _heldKeys = new HashSet<uint>();

        private int _pendingKeys;
        private int _pendingLeftClicks;
        private int _pendingRightClicks;
        private int _pendingMiddleClicks;
        private int _lastKeySlot;
        private readonly object _textLock = new object();
        private string _pendingText = string.Empty;

        // 键盘弹琴：字母按键入队，由 PetWindow 的 tick 消费。绝不在低级钩子回调里加载/播放音频，
        // 否则首次资源加载的几十毫秒会拖慢整个系统的键盘输入。
        private readonly Queue<char> _musicKeys = new Queue<char>();
        private readonly object _musicLock = new object();

        /// <summary>取出一个待弹的字母；队列空时返回 false。纯出队，不改任何状态。</summary>
        public bool TryDequeueMusicKey(out char letter)
        {
            lock (_musicLock)
            {
                if (_musicKeys.Count == 0) { letter = '\0'; return false; }
                letter = _musicKeys.Dequeue();
                return true;
            }
        }

        public void ClearMusicKeys()
        {
            lock (_musicLock) { _musicKeys.Clear(); }
        }

        public bool IsInstalled
        {
            get { return _kbHookId != IntPtr.Zero || _mouseHookId != IntPtr.Zero; }
        }

        public InputMonitor()
        {
            _kbProc = KeyboardHookCallback;
            _mouseProc = MouseHookCallback;
        }

        public void Install()
        {
            if (IsInstalled) return;
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                IntPtr hMod = curModule != null ? GetModuleHandle(curModule.ModuleName) : IntPtr.Zero;
                _kbHookId = SetWindowsHookEx(WH_KEYBOARD_LL, _kbProc, hMod, 0);
                _mouseHookId = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, hMod, 0);
            }
        }

        public bool ConsumePending(out int keys, out int leftClicks, out int rightClicks, out int middleClicks, out int keySlot, out string typedText)
        {
            keys = Interlocked.Exchange(ref _pendingKeys, 0);
            leftClicks = Interlocked.Exchange(ref _pendingLeftClicks, 0);
            rightClicks = Interlocked.Exchange(ref _pendingRightClicks, 0);
            middleClicks = Interlocked.Exchange(ref _pendingMiddleClicks, 0);
            keySlot = _lastKeySlot;
            lock (_textLock)
            {
                typedText = _pendingText;
                _pendingText = string.Empty;
            }
            return (keys + leftClicks + rightClicks + middleClicks) > 0;
        }

        private static string KeyToText(uint vk)
        {
            if (vk >= 0x41 && vk <= 0x5A) return ((char)(vk + 32)).ToString();
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk == 0x20) return "Space";
            if (vk == 0x0D) return "Enter";
            if (vk == 0x08) return "Backspace";
            if (vk == 0x09) return "Tab";
            if (vk == 0x1B) return "Esc";
            if (vk == 0x25) return "←";
            if (vk == 0x26) return "↑";
            if (vk == 0x27) return "→";
            if (vk == 0x28) return "↓";
            if (vk >= 0x70 && vk <= 0x7B) return "F" + (vk - 0x6F);
            if (vk >= 0xA0 && vk <= 0xA5) return "Shift";
            if (vk == 0x14) return "Caps";
            if (vk == 0x11) return "Ctrl";
            if (vk == 0x12) return "Alt";
            if (vk == 0x2D) return "Ins";
            if (vk == 0x2E) return "Del";
            if (vk == 0x24) return "Home";
            if (vk == 0x23) return "End";
            if (vk == 0x21) return "PgUp";
            if (vk == 0x22) return "PgDn";

            int mapped = MapVirtualKey(vk, 2); // MAPVK_VK_TO_CHAR
            if (mapped > 0 && mapped < 0x10000)
            {
                char ch = (char)mapped;
                if (!char.IsControl(ch)) return ch.ToString();
            }
            return "Key";
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int MapVirtualKey(uint uCode, uint uMapType);

        // LLKHF_INJECTED：由软件（自动填充、远程控制、输入法注入）写入的按键，不是人敲的。
        private const uint LLKHF_INJECTED = 0x10;
        // ES_PASSWORD：原生密码编辑框样式。
        private const int ES_PASSWORD = 0x0020;
        private const int GWL_STYLE = -16;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GUITHREADINFO
        {
            public int cbSize;
            public uint flags;
            public IntPtr hwndActive;
            public IntPtr hwndFocus;
            public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner;
            public IntPtr hwndMoveSize;
            public IntPtr hwndCaret;
            public RECT rcCaret;
        }

        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLongW(IntPtr hWnd, int nIndex);

        /// <summary>
        /// 这次按键是否可以在头顶气泡里显示内容。injected=软件注入、focusedStyle 含 ES_PASSWORD
        /// （焦点在密码框）时都不显示。纯函数，供自检覆盖。
        /// 说明：只能识别原生密码框（WinForms/系统对话框等）；浏览器或 WPF 自绘的密码框识别不了，
        /// 这类场景可以关掉「按键字符气泡」。
        /// </summary>
        public static bool ShouldRevealText(bool injected, int focusedStyle)
        {
            if (injected) return false;
            return (focusedStyle & ES_PASSWORD) == 0;
        }

        /// <summary>当前焦点控件的窗口样式（GWL_STYLE）；取不到时返回 0（视为普通控件）。</summary>
        private static int GetFocusedStyle()
        {
            try
            {
                GUITHREADINFO gti = new GUITHREADINFO();
                gti.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
                // 取前台线程（idThread=0 表示前台线程）的信息。
                if (!GetGUIThreadInfo(0, ref gti) || gti.hwndFocus == IntPtr.Zero) return 0;
                return GetWindowLongW(gti.hwndFocus, GWL_STYLE);
            }
            catch
            {
                return 0;
            }
        }

        private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    int msg = wParam.ToInt32();
                    KBDLLHOOKSTRUCT kbd = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));

                    if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
                    {
                        if (_heldKeys.Add(kbd.vkCode))
                        {
                            bool injected = (kbd.flags & LLKHF_INJECTED) != 0;
                            Interlocked.Increment(ref _pendingKeys);
                            _lastKeySlot = (int)(kbd.vkCode % 3);
                            // 密码框 / 软件注入的按键：照常计入统计（不含内容），但不显示字符、不弹琴。
                            if (ShouldRevealText(injected, GetFocusedStyle()))
                            {
                                string text = KeyToText(kbd.vkCode);
                                lock (_textLock)
                                {
                                    if (_pendingText.Length >= 8)
                                    {
                                        _pendingText = _pendingText.Substring(_pendingText.Length - 6);
                                    }
                                    _pendingText += text;
                                }
                                // A~Z（虚拟键 0x41~0x5A）入队给弹琴功能；只入队英文字母本身。
                                if (kbd.vkCode >= 0x41 && kbd.vkCode <= 0x5A)
                                {
                                    char letter = (char)(kbd.vkCode + 32);
                                    lock (_musicLock)
                                    {
                                        if (_musicKeys.Count < 16) _musicKeys.Enqueue(letter);
                                    }
                                }
                            }
                        }
                    }
                    else if (msg == WM_KEYUP || msg == WM_SYSKEYUP)
                    {
                        _heldKeys.Remove(kbd.vkCode);
                    }
                }
            }
            catch (Exception ex)
            {
                // 低级钩子回调里的异常会被抛回原生调用方并导致进程崩溃，必须就地吃掉并记录。
                ErrorLog.Report("KeyboardHook", ex);
            }
            return CallNextHookEx(_kbHookId, nCode, wParam, lParam);
        }

        private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    int msg = wParam.ToInt32();
                    if (msg == WM_LBUTTONDOWN)
                    {
                        Interlocked.Increment(ref _pendingLeftClicks);
                        _lastKeySlot = 0;
                    }
                    else if (msg == WM_RBUTTONDOWN)
                    {
                        Interlocked.Increment(ref _pendingRightClicks);
                        _lastKeySlot = 2;
                    }
                    else if (msg == WM_MBUTTONDOWN)
                    {
                        Interlocked.Increment(ref _pendingMiddleClicks);
                        _lastKeySlot = 1;
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorLog.Report("MouseHook", ex);
            }
            return CallNextHookEx(_mouseHookId, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (_kbHookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_kbHookId);
                _kbHookId = IntPtr.Zero;
            }
            if (_mouseHookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_mouseHookId);
                _mouseHookId = IntPtr.Zero;
            }
        }
    }
}
