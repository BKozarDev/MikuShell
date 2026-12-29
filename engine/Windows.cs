using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;

namespace MikuEngine
{
    // Physical coordinates. Each canvas is either one monitor or their union.
    [StructLayout(LayoutKind.Sequential)]
    internal struct Box
    {
        public int Left, Top, Right, Bottom;
        internal int Width { get { return Right - Left; } }
        internal int Height { get { return Bottom - Top; } }

        internal bool Covers(Box r)
        {
            return Left <= r.Left + 1 && Top <= r.Top + 1 && Right >= r.Right - 1 && Bottom >= r.Bottom - 1;
        }

        internal static Box Span(Screen[] targets)
        {
            return new Box
            {
                Left = targets.Min(m => m.Bounds.Left), Top = targets.Min(m => m.Bounds.Top),
                Right = targets.Max(m => m.Bounds.Right), Bottom = targets.Max(m => m.Bounds.Bottom)
            };
        }
    }

    internal sealed class Screen
    {
        internal string Device;
        internal Box Bounds, Work;
        internal bool Primary;
    }

    internal static class Win
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Info
        {
            public int Size;
            public Box Monitor, Work;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }
        [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct PowerStatus { public byte Ac, Flags, Percent, Saver; public uint Remaining, Total; }

        delegate bool WindowCallback(IntPtr hwnd, IntPtr arg);
        delegate bool DisplayCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr arg);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr rect, DisplayCallback callback, IntPtr arg);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref Info info);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback, IntPtr arg);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Box rect);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int kind, out int cloaked, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr w, IntPtr l, uint flags, uint wait, out IntPtr result);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd, ref Point p);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint color, byte alpha, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] internal static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus status);

        internal static bool SavingPower
        {
            get { PowerStatus p; return GetSystemPowerStatus(out p) && p.Saver == 1; }
        }

        internal static Screen[] Screens()
        {
            var list = new List<Screen>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, dc, rect, arg) =>
            {
                var info = new Info { Size = Marshal.SizeOf(typeof(Info)) };
                if (GetMonitorInfo(monitor, ref info) && info.Monitor.Width > 0 && info.Monitor.Height > 0)
                    list.Add(new Screen { Device = info.Device, Bounds = info.Monitor, Work = info.Work, Primary = (info.Flags & 1) != 0 });
                return true;
            }, IntPtr.Zero);
            return list.OrderByDescending(s => s.Primary).ThenBy(s => s.Device, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        // Include a maximized app even after a foreground window on another
        // monitor gains focus. Ignore shell surfaces and other virtual desktops.
        internal static HashSet<string> Covered(Screen[] monitors)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var cls = new StringBuilder(128);
            EnumWindows((window, arg) =>
            {
                if (!IsWindowVisible(window) || IsIconic(window)) return true;
                long flags = GetWindowLongPtr(window, -20).ToInt64();
                if ((flags & (0x80 | 0x20 | 0x08000000)) != 0) return true;
                Box r;
                if (!GetWindowRect(window, out r)) return true;
                bool maximized = IsZoomed(window);
                foreach (var m in monitors)
                {
                    if (result.Contains(m.Device) || !(r.Covers(m.Bounds) || (maximized && r.Covers(m.Work)))) continue;
                    int cloaked;
                    if (DwmGetWindowAttribute(window, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                    cls.Clear();
                    GetClassName(window, cls, cls.Capacity);
                    switch (cls.ToString())
                    {
                        case "Progman": case "WorkerW": case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd":
                        case "XamlExplorerHostIslandWindow": case "Windows.UI.Core.CoreWindow": return true;
                    }
                    result.Add(m.Device);
                }
                return result.Count != monitors.Length;
            }, IntPtr.Zero);
            return result;
        }

        // Raised Windows 11 desktop: keep our window immediately behind the
        // icon view. Classic desktop: use its lower WorkerW sibling. Fail
        // closed if neither exists. Never change Explorer's styles or parent.
        internal static bool FindDesktop(out IntPtr parent, out IntPtr icons)
        {
            parent = icons = IntPtr.Zero;
            IntPtr pm = FindWindow("Progman", null);
            if (pm == IntPtr.Zero) return false;
            uint shellPid;
            GetWindowThreadProcessId(pm, out shellPid);
            for (int pass = 0; pass < 3; ++pass)
            {
                if (pass > 0)
                {
                    IntPtr result;
                    SendMessageTimeout(pm, 0x052C, new IntPtr(pass == 1 ? 13 : 0), new IntPtr(pass == 1 ? 1 : 0), 2, 250, out result);
                }
                var view = FindWindowEx(pm, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (view != IntPtr.Zero && FindWindowEx(pm, IntPtr.Zero, "WorkerW", null) != IntPtr.Zero)
                { parent = pm; icons = view; return true; }
                IntPtr host = IntPtr.Zero;
                EnumWindows((w, _) =>
                {
                    uint pid;
                    GetWindowThreadProcessId(w, out pid);
                    if (pid != shellPid || FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero) return true;
                    var sibling = FindWindowEx(IntPtr.Zero, w, "WorkerW", null);
                    if (sibling == IntPtr.Zero || !IsWindowVisible(sibling)) return true;
                    GetWindowThreadProcessId(sibling, out pid);
                    if (pid != shellPid) return true;
                    host = sibling;
                    return false;
                }, IntPtr.Zero);
                if (host != IntPtr.Zero) { parent = host; return true; }
            }
            return false;
        }

        const int ChildStyle = 0x40000000 | 0x08000000 | 0x04000000 | 0x02000000; // disabled child, clip children and siblings
        const int ExStyle = 0x08000000 | 0x20 | 0x80; // no activation, transparent to input, tool window

        internal static HwndSource Wpf(IntPtr parent, Box rect)
        {
            if (!IsWindow(parent)) throw new InvalidOperationException("Lost wallpaper parent");
            return new HwndSource(new HwndSourceParameters("MikuEngine", rect.Width, rect.Height)
            {
                ParentWindow = parent, WindowStyle = ChildStyle, ExtendedWindowStyle = ExStyle
            });
        }

        // A raised Win11 desktop has no redirected bitmap on Progman. Give
        // DWM an opaque redirected layer of our own. WPF and WebView2 draw
        // as ordinary children, without relying on per-pixel child updates.
        internal static IntPtr Surface(IntPtr parent, bool raised, Box rect)
        {
            const int layered = 0x00080000;
            var host = CreateWindowEx(ExStyle | (raised ? layered : 0), "STATIC", "",
                ChildStyle, 0, 0, rect.Width, rect.Height, parent, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (host == IntPtr.Zero) throw new InvalidOperationException("Missing wallpaper host");
            if (raised && !SetLayeredWindowAttributes(host, 0, 255, 2)) {
                DestroyWindow(host);
                throw new InvalidOperationException("Missing desktop composition layer");
            }
            return host;
        }

        internal static void Fill(IntPtr child, Box rect)
        {
            if (!SetWindowPos(child, IntPtr.Zero, 0, 0, rect.Width, rect.Height, 0x10 | 0x40))
                throw new InvalidOperationException("Wallpaper surface unavailable");
        }

        internal static bool NeedsPlacement(IntPtr host, IntPtr parent, IntPtr icons, Box rect)
        {
            Box actual;
            if (!IsWindowVisible(host) || !GetWindowRect(host,out actual) || !actual.Equals(rect)) return true;
            if (icons == IntPtr.Zero) return false;
            // After a theme or monitor change Explorer may move its background
            // above an otherwise valid layer. Only repair our own position.
            IntPtr wall = FindWindowEx(parent,IntPtr.Zero,"WorkerW",null);
            if (wall == IntPtr.Zero) return false;
            IntPtr at = icons;
            for (int i=0; i<128; ++i) {
                at=FindWindowEx(parent,at,null,null);
                if (at==host) return false;
                if (at==wall || at==IntPtr.Zero) return true;
            }
            return false;
        }

        internal static void Place(IntPtr host, IntPtr parent, IntPtr icons, Box rect)
        {
            var p = new Point { X = rect.Left, Y = rect.Top };
            if (!IsWindow(parent) || !ScreenToClient(parent, ref p) ||
                !SetWindowPos(host, icons, p.X, p.Y, rect.Width, rect.Height, 0x10 | 0x40))
                throw new InvalidOperationException("Wallpaper host changed");
        }
    }

    // A hidden top-level window receives broadcasts even when our renderers
    // are children in a different process. The registration dies on Dispose.
    internal sealed class Session : IDisposable
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("wtsapi32.dll")] static extern bool WTSRegisterSessionNotification(IntPtr window, uint flags);
        [DllImport("wtsapi32.dll")] static extern bool WTSUnRegisterSessionNotification(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr window, ref Guid setting, uint flags);
        [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(IntPtr registration);

        readonly HwndSource window;
        readonly IntPtr power;
        readonly uint explorer = RegisterWindowMessage("TaskbarCreated");
        bool locked, asleep, dark;
        internal bool Paused { get { return locked || asleep || dark; } }
        internal Action Changed, Reset;

        internal Session()
        {
            window = new HwndSource(new HwndSourceParameters("MikuEngine Events", 0, 0)
            { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x08000080 });
            window.AddHook(Messages);
            WTSRegisterSessionNotification(window.Handle, 0);
            var screen = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
            power = RegisterPowerSettingNotification(window.Handle, ref screen, 0);
        }

        IntPtr Messages(IntPtr windowHandle, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x007E || (explorer != 0 && msg == explorer)) Reset?.Invoke();
            else if (msg == 0x02B1) // WM_WTSSESSION_CHANGE
            {
                if ((int)w == 7 || (int)w == 4 || (int)w == 2) locked = true;
                if ((int)w == 8 || (int)w == 3 || (int)w == 1) locked = false;
                Changed?.Invoke();
            }
            else if (msg == 0x0218)
            {
                if ((int)w == 4) asleep = true;
                if ((int)w == 7 || (int)w == 18) asleep = false;
                if ((int)w == 0x8013 && l != IntPtr.Zero && Marshal.ReadInt32(l, 16) == 4)
                    dark = Marshal.ReadInt32(l, 20) == 0;
                Changed?.Invoke();
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            Changed = Reset = null;
            if (power != IntPtr.Zero) UnregisterPowerSettingNotification(power);
            WTSUnRegisterSessionNotification(window.Handle);
            window.RemoveHook(Messages);
            window.Dispose();
        }
    }
}
