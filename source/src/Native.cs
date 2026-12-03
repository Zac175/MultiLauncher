using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MultiLauncher
{
    /// <summary>
    /// Win32 keyboard synthesis (SendInput), clipboard and window-focus helpers, used
    /// only by the typed login method. Nothing here stores or logs what it enters.
    /// </summary>
    internal static class Native
    {
        // ---- window focus -----------------------------------------------------

        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr SetActiveWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

        private const int SW_RESTORE = 9;
        private const int SW_SHOW = 5;
        private const int SW_MINIMIZE = 6;

        /// <summary>Minimize a window to the taskbar (nothing happens when it is gone).</summary>
        public static void Minimize(IntPtr hWnd) { try { if (hWnd != IntPtr.Zero) ShowWindow(hWnd, SW_MINIMIZE); } catch { } }
        /// <summary>Bring a minimized window back to where it was.</summary>
        public static void Restore(IntPtr hWnd) { try { if (hWnd != IntPtr.Zero) ShowWindow(hWnd, SW_RESTORE); } catch { } }
        public static bool IsMinimized(IntPtr hWnd) { try { return hWnd != IntPtr.Zero && IsIconic(hWnd); } catch { return false; } }

        /// <summary>True if the given window is currently the foreground window.</summary>
        public static bool IsForeground(IntPtr hWnd)
        {
            return hWnd != IntPtr.Zero && GetForegroundWindow() == hWnd;
        }

        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);

        /// <summary>The process that owns a window (0 if the window is gone).</summary>
        public static int WindowPid(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !IsWindow(hWnd)) return 0;
            uint pid;
            GetWindowThreadProcessId(hWnd, out pid);
            return (int)pid;
        }

        /// <summary>The process that owns the window keystrokes currently go to.</summary>
        public static int ForegroundPid()
        {
            return WindowPid(GetForegroundWindow());
        }

        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

        /// <summary>Best-effort DPI awareness for machines/runs where the manifest
        /// isn't in effect. Harmless (and ignored) when the manifest already set it.</summary>
        public static void TryEnableDpiAwareness()
        {
            try { SetProcessDPIAware(); } catch { }
        }

        /// <summary>Bring a window to the foreground as reliably as we reasonably can,
        /// using the AttachThreadInput trick to get past Windows' foreground lock.
        /// Returns true only if the window is confirmed foreground afterwards.</summary>
        public static bool FocusWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return false;
            uint thisThread = 0, fgThread = 0, targetThread = 0;
            bool a1 = false, a2 = false;
            try
            {
                if (IsIconic(hWnd)) ShowWindow(hWnd, SW_RESTORE);
                else ShowWindow(hWnd, SW_SHOW);

                IntPtr fg = GetForegroundWindow();
                uint pid;
                fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out pid) : 0;
                targetThread = GetWindowThreadProcessId(hWnd, out pid);
                thisThread = GetCurrentThreadId();

                if (fgThread != 0 && fgThread != thisThread) a1 = AttachThreadInput(thisThread, fgThread, true);
                if (targetThread != 0 && targetThread != thisThread && targetThread != fgThread)
                    a2 = AttachThreadInput(thisThread, targetThread, true);

                for (int i = 0; i < 10; i++)
                {
                    BringWindowToTop(hWnd);
                    SetForegroundWindow(hWnd);
                    SetActiveWindow(hWnd);
                    Thread.Sleep(80);
                    if (GetForegroundWindow() == hWnd) break;
                }
                return GetForegroundWindow() == hWnd;
            }
            catch { return false; }
            finally
            {
                try { if (a2) AttachThreadInput(thisThread, targetThread, false); } catch { }
                try { if (a1) AttachThreadInput(thisThread, fgThread, false); } catch { }
            }
        }

        // ---- keyboard input (SendInput) --------------------------------------

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        // The union MUST carry the mouse struct too, otherwise INPUT is sized wrong
        // on 64-bit and SendInput silently rejects every event.
        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;

        public const ushort VK_BACK = 0x08;
        public const ushort VK_TAB = 0x09;
        public const ushort VK_RETURN = 0x0D;
        public const ushort VK_CONTROL = 0x11;
        public const ushort VK_END = 0x23;
        public const ushort VK_A = 0x41;
        public const ushort VK_V = 0x56;

        private static INPUT KeyUnicode(char c, bool up)
        {
            return new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = c,
                        dwFlags = KEYEVENTF_UNICODE | (up ? KEYEVENTF_KEYUP : 0),
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };
        }

        private static INPUT KeyVirtual(ushort vk, bool up)
        {
            return new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = 0,
                        dwFlags = up ? KEYEVENTF_KEYUP : 0,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };
        }

        private static void Send(params INPUT[] inputs)
        {
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        /// <summary>Type a string as Unicode keystrokes into the focused window.</summary>
        public static void TypeText(string text, int perCharDelayMs = 12)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (char c in text)
            {
                Send(KeyUnicode(c, false), KeyUnicode(c, true));
                if (perCharDelayMs > 0) Thread.Sleep(perCharDelayMs);
            }
        }

        /// <summary>Tap a virtual key (e.g. Tab, Enter).</summary>
        public static void TapKey(ushort vk)
        {
            Send(KeyVirtual(vk, false));
            Thread.Sleep(30);
            Send(KeyVirtual(vk, true));
        }

        /// <summary>Paste from the clipboard (Ctrl+V) into the focused window. Instant, and it
        /// fires the same paste/input events a web login expects. Needs the window in front.</summary>
        public static void Paste()
        {
            Send(KeyVirtual(VK_CONTROL, false));
            Thread.Sleep(20);
            Send(KeyVirtual(VK_V, false));
            Thread.Sleep(20);
            Send(KeyVirtual(VK_V, true));
            Thread.Sleep(20);
            Send(KeyVirtual(VK_CONTROL, true));
            Thread.Sleep(60);
        }

        // ---- clipboard ----

        /// <summary>Put text on the clipboard for one paste, marked so that Windows does not
        /// keep it: it stays out of clipboard history (Win+V), is not synced to other devices,
        /// and clipboard managers that follow the convention ignore it. The caller clears the
        /// clipboard straight after pasting.</summary>
        public static bool SetClipboardSecret(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                var data = new System.Windows.Forms.DataObject();
                data.SetData(System.Windows.Forms.DataFormats.UnicodeText, text);
                // Documented Windows formats: presence of the first is enough; the other two
                // are a DWORD of 0 ("no").
                data.SetData("ExcludeClipboardContentFromMonitorProcessing", new System.IO.MemoryStream(new byte[4]));
                data.SetData("CanIncludeInClipboardHistory", new System.IO.MemoryStream(new byte[4]));
                data.SetData("CanUploadToCloudClipboard", new System.IO.MemoryStream(new byte[4]));
                // Convention followed by third-party clipboard managers.
                data.SetData("Clipboard Viewer Ignore", new System.IO.MemoryStream(new byte[4]));
                System.Windows.Forms.Clipboard.SetDataObject(data, true, 6, 80);
                return true;
            }
            catch { return false; }
        }

        public static void ClearClipboard()
        {
            for (int i = 0; i < 3; i++)
            {
                try { System.Windows.Forms.Clipboard.Clear(); return; }
                catch { Thread.Sleep(60); }
            }
        }

        // ---- background paste (experimental: no foreground needed) ----

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder sb, int max);
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private const uint WM_KEYDOWN = 0x0100;
        private const uint WM_KEYUP = 0x0101;
        private const uint WM_CHAR = 0x0102;

        /// <summary>The main Chromium content window (the largest render-widget child), which
        /// is the ONE window we post input to - posting to several would multiply the text.</summary>
        private static IntPtr PrimaryRenderWidget(IntPtr win)
        {
            IntPtr best = IntPtr.Zero;
            long bestArea = -1;
            foreach (var h in GetDescendantWindows(win))
            {
                var sb = new System.Text.StringBuilder(256);
                GetClassName(h, sb, sb.Capacity);
                if (string.Equals(sb.ToString(), "Chrome_RenderWidgetHostHWND", StringComparison.OrdinalIgnoreCase))
                {
                    RECT r;
                    if (GetWindowRect(h, out r))
                    {
                        long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                        if (area > bestArea) { bestArea = area; best = h; }
                    }
                }
            }
            return best != IntPtr.Zero ? best : win;
        }

        private static void PostKey(IntPtr h, ushort vk)
        {
            try
            {
                PostMessage(h, WM_KEYDOWN, (IntPtr)vk, IntPtr.Zero);
                PostMessage(h, WM_KEYUP, (IntPtr)vk, IntPtr.Zero);
            }
            catch { }
        }

        /// <summary>Type real characters into the focused web input WITHOUT foregrounding, by
        /// posting WM_CHAR to Battle.net's Chromium content window. (This is why a stray
        /// posted 'V' earlier showed up as a literal letter - here we post the exact text.)</summary>
        public static void TypeTextBackground(IntPtr win, char[] text, int perCharMs = 8)
        {
            if (text == null || text.Length == 0) return;
            IntPtr h = PrimaryRenderWidget(win);
            foreach (char c in text)
            {
                try { PostMessage(h, WM_CHAR, (IntPtr)c, IntPtr.Zero); } catch { }
                if (perCharMs > 0) Thread.Sleep(perCharMs);
            }
        }

        /// <summary>Clear the focused field in the background: jump to the end, then backspace.</summary>
        public static void ClearFieldBackground(IntPtr win, int count = 80)
        {
            IntPtr h = PrimaryRenderWidget(win);
            PostKey(h, VK_END);
            Thread.Sleep(20);
            for (int i = 0; i < count; i++) { PostKey(h, VK_BACK); Thread.Sleep(3); }
        }

        /// <summary>Press Enter in the background (submit) without foregrounding.</summary>
        public static void SubmitBackground(IntPtr win)
        {
            PostKey(PrimaryRenderWidget(win), VK_RETURN);
        }

        /// <summary>Select all text in the focused field (Ctrl+A), so a following TypeText
        /// replaces any pre-filled value (e.g. a remembered email) instead of appending.</summary>
        public static void SelectAll()
        {
            Send(KeyVirtual(VK_CONTROL, false));
            Thread.Sleep(25);
            Send(KeyVirtual(VK_A, false));
            Thread.Sleep(25);
            Send(KeyVirtual(VK_A, true));
            Thread.Sleep(25);
            Send(KeyVirtual(VK_CONTROL, true));
            Thread.Sleep(60);
        }

        // ---- mouse (used to click login-page elements by their screen location) ----

        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, IntPtr dwExtraInfo);

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }

        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;

        /// <summary>Move the pointer to a screen point and left-click there.</summary>
        public static void ClickScreen(int x, int y)
        {
            SetCursorPos(x, y);
            Thread.Sleep(60);
            mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, IntPtr.Zero);
            Thread.Sleep(40);
            mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, IntPtr.Zero);
            Thread.Sleep(60);
        }

        public static POINT GetCursor() { POINT p; GetCursorPos(out p); return p; }
        public static void SetCursor(POINT p) { SetCursorPos(p.X, p.Y); }

        // ---- window enumeration (to reach Battle.net's Chromium render windows) ----

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc cb, IntPtr lParam);

        /// <summary>All descendant window handles of a window (children, grandchildren, ...).</summary>
        public static System.Collections.Generic.List<IntPtr> GetDescendantWindows(IntPtr parent)
        {
            var list = new System.Collections.Generic.List<IntPtr>();
            if (parent == IntPtr.Zero) return list;
            try { EnumChildWindows(parent, (h, l) => { list.Add(h); return true; }, IntPtr.Zero); }
            catch { }
            return list;
        }
    }
}
