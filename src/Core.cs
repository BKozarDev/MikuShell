// Shared infrastructure for MacShell. No code injection, no handles beyond
// PROCESS_QUERY_LIMITED_INFORMATION, no global hooks in this file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacShell
{
    public interface IModule
    {
        void Start();
        void Stop();
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    public static class Native
    {
        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20;
        public const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4, SW_SHOW = 5, SW_MINIMIZE = 6, SW_SHOWNA = 8, SW_RESTORE = 9;
        public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
        public delegate bool MonitorEnumProc(IntPtr mon, IntPtr dc, ref RECT r, IntPtr l);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetLastActivePopup(IntPtr h);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO i);

        // Starts a program or opens a document the way Explorer does, without ever getting a handle to the new process.
        // Throws Win32Exception; 1223 means the user cancelled.
        public static void Open(string file, string args, string dir, string verb = null)
        {
            var i = new SHELLEXECUTEINFO { Verb = verb, Size = Marshal.SizeOf(typeof(SHELLEXECUTEINFO)), Mask = 0x500, File = file, Args = args, Dir = dir, Show = 1 }; // NOASYNC | NO_UI
            if (!ShellExecuteEx(ref i)) throw new System.ComponentModel.Win32Exception();
        }
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc cb, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFOEX i);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc cb, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int x, int y, uint data, UIntPtr extra);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] public static extern bool SystemParametersInfo(uint a, uint n, ref RECT r, uint f);
        [DllImport("user32.dll")] public static extern int SetWindowCompositionAttribute(IntPtr h, ref WCADATA d);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
        [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] public static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bi, uint usage);
        [DllImport("gdi32.dll")] public static extern int GetObject(IntPtr h, int n, out BITMAP b);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        public static extern int SHCreateItemFromParsingName(string name, IntPtr bc, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory f);
        [DllImport("shell32.dll")] public static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore s);
        [DllImport("ole32.dll")] public static extern int PropVariantClear(ref PROPVARIANT v);

        // Explorer's taskbar. Not our own window of that class, see Tray.cs; that can also belong to another copy of this program.
        public static IntPtr TrayWindow() { IntPtr h = IntPtr.Zero; while ((h = FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero) if (Text(h) != TrayHost.Title) return h; return IntPtr.Zero; }
        public static string Text(IntPtr h) { var s = new StringBuilder(512); GetWindowText(h, s, 512); return s.ToString(); }
        public static string Class(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }

        public static string ProcessPath(uint pid)
        {
            IntPtr p = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (p == IntPtr.Zero) return null;
            try { var s = new StringBuilder(1024); int n = 1024; return QueryFullProcessImageName(p, 0, s, ref n) ? s.ToString() : null; }
            finally { CloseHandle(p); }
        }

        // Presses a key combination, e.g. KeyCombo(0x5B, 0x41) = Win+A.
        public static void KeyCombo(params byte[] vks)
        {
            foreach (byte k in vks) keybd_event(k, 0, 0, UIntPtr.Zero);
            for (int i = vks.Length - 1; i >= 0; i--) keybd_event(vks[i], 0, 2, UIntPtr.Zero);
        }

        // Makes a window never take focus and never show in Alt+Tab.
        public static void MakeOverlay(IntPtr h, bool clickThrough)
        {
            long ex = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64() | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            if (clickThrough) ex |= WS_EX_TRANSPARENT;
            SetWindowLongPtr(h, GWL_EXSTYLE, new IntPtr(ex));
        }

        // Acrylic blur behind OUR OWN window. abgr is 0xAABBGGRR. Window must be non-layered.
        public static bool EnableAcrylic(IntPtr h, uint abgr)
        {
            var a = new ACCENT { State = 4, Flags = 0, Color = abgr, Anim = 0 };
            int size = Marshal.SizeOf(a);
            IntPtr p = Marshal.AllocHGlobal(size);
            try { Marshal.StructureToPtr(a, p, false); var d = new WCADATA { Attr = 19, Data = p, Size = size }; return SetWindowCompositionAttribute(h, ref d) != 0; }
            finally { Marshal.FreeHGlobal(p); }
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHELLEXECUTEINFO { public int Size; public uint Mask; public IntPtr Hwnd; public string Verb, File, Args, Dir; public int Show; public IntPtr Inst, IdList; public string Class; public IntPtr KeyClass; public uint HotKey; public IntPtr Icon, Process; }
    [StructLayout(LayoutKind.Sequential)] public struct ACCENT { public int State, Flags; public uint Color; public int Anim; }
    [StructLayout(LayoutKind.Sequential)] public struct WCADATA { public int Attr; public IntPtr Data; public int Size; }
    [StructLayout(LayoutKind.Sequential)] public struct BITMAP { public int Type, Width, Height, WidthBytes; public short Planes, Bpp; public IntPtr Bits; }
    [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFOHEADER { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPpm, YPpm, ClrUsed, ClrImportant; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEX { public int Size; public RECT Monitor, Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }
    [StructLayout(LayoutKind.Sequential)]
    public struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage; public uint uEdge; public RECT rc; public IntPtr lParam; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] public struct PROPERTYKEY { public Guid Fmt; public uint Pid; }
    [StructLayout(LayoutKind.Explicit, Size = 24)] public struct PROPVARIANT { [FieldOffset(0)] public ushort Vt; [FieldOffset(8)] public IntPtr Ptr; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbm); }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint c);
        [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
        [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
        [PreserveSig] int SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
        [PreserveSig] int Commit();
    }

    public static class Log
    {
        static readonly object Gate = new object();
        public static readonly string Home = Path.GetDirectoryName(typeof(Log).Assembly.Location) + Path.DirectorySeparatorChar; // application files only, replaced during an update
        // Builds under \build\ are tests. Each keeps its files beside itself and has its own name, so it can run beside the copy the user works with.
        public static readonly bool Test = Home.IndexOf("\\build\\", StringComparison.OrdinalIgnoreCase) >= 0;
        // Everything that belongs to the user of this PC: settings, pins, sign-ins, the log, what Windows was like before. So the
        // program folder can be given to somebody else, moved or replaced.
        public static readonly string Dir = Test ? Home : Folder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MacShell", "app"));
        static string Folder(string d) { try { Directory.CreateDirectory(d); } catch { } return d; }
        public static void Write(string s)
        {
            try
            {
                lock (Gate)
                {
                    string f = Path.Combine(Dir, "macshell.log");
                    if (File.Exists(f) && new FileInfo(f).Length > 1000000) File.Delete(f);
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s + Environment.NewLine);
                }
            }
            catch { }
        }
        // Exception messages and stack traces can contain private data.
        public static string Message(Exception e)
        {
            var x = e.GetBaseException();
            return x is IOException || x is UnauthorizedAccessException || x is ArgumentException || x is System.Security.SecurityException ? x.GetType().Name : e.Message;
        }
        public static void Error(string where, Exception e) { e = e.GetBaseException(); var at = new System.Diagnostics.StackTrace(e, false).GetFrames(); Write("ERROR " + where + ": " + e.GetType().Name + " " + e.HResult.ToString("X8") + (at == null ? "" : " in " + string.Join(" < ", at.Take(4).Select(f => { var m = f.GetMethod(); return m == null ? "?" : (m.DeclaringType == null ? "" : m.DeclaringType.Name + ".") + m.Name; })))); } // names of our methods only
    }

    public static class Theme
    {
        public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI");
        // Glyph icons: Segoe Fluent Icons ships with Windows 11.
        public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static readonly Tone Text = Duo(0xFFF0FCFA, 0xFF123238);
        // Small labels need stable ink even when the wallpaper changes behind the glass.
        public static readonly Tone SubText = Duo(0xFFADC6C9, 0xFF46646A), ErrorText = Duo(0xFFFFA9A3, 0xFFAC1828);
        public static readonly Tone Accent = Duo(0xFF24C6B8, 0xFF00877E), AccentText = Duo(0xFF69E9D9, 0xFF006B64);
        // White type needs a deeper teal than a switch or a focus ring.
        public static readonly Tone Selection = Duo(0xFF096D69, 0xFF006C66), Badge = Duo(0xFFCD3469, 0xFFC92763);
        public static readonly SolidColorBrush OnAccent = Brushes.White;
        public const double ControlRadius = 8, CardRadius = 12, PanelRadius = 20;
        public const double CaptionSize = 12, PressOpacity = 0.72, DisabledOpacity = 0.55;
        // Full-screen overlays keep white type in both themes. Keep their exits shorter than their entrances.
        public const double OverviewIn = 260, OverviewOut = 200;
        public const int SlideIn = 175, SlideOut = 150;
        public static double EaseOut(double t) { return 1 - Math.Pow(1 - t, 3); }
        public const float DesktopShade = 0.56f, DesktopShadePlain = 0.62f;
        public static readonly Tone Panel = Duo(0xEE0C1D25, 0xF2EFFAF8), WindowHeader = Duo(0xFF122932, 0xFFE7F5F3);
        public static readonly Tone BarTint = Duo(0xCE091B22, 0xD9F0FCFA);
        public static readonly Tone Glass = Duo(0xDF0A2028, 0xE5EEF9F7), Solid = Duo(0xFF11272E, 0xFFF2FBFA), Rim = Duo(0x4598E8DF, 0xBBFFFFFF);
        public static readonly Tone Menu = Duo(0xF5122832, 0xF9F5FFFD), Stroke = Duo(0x3DA4DAD7, 0x30243C3E), Rule = Duo(0x268BB7BB, 0x1F114040);
        public static readonly Tone Card = Duo(0x1887E1D9, 0xB9FFFFFF), CardHover = Duo(0x24FFFFFF, 0xD9FFFFFF), CardStroke = Duo(0x2182CAC5, 0x23174A51);
        public static readonly Tone Hover = Duo(0x24FFFFFF, 0x14000000), Pressed = Duo(0x36FFFFFF, 0x22000000);
        public static readonly Tone FocusFill = Duo(0x5935CFBF, 0x4000998C);
        public static readonly Tone Inactive = Duo(0x33FFFFFF, 0x1F000000), SwitchOff = Duo(0xFF4F696E, 0xFF9BB6B7);
        public static readonly Tone Dismiss = Duo(0xFF5A5A5F, 0xFFF0F0F3), DismissHover = Duo(0xFF6A6A70, 0xFFFFFFFF);
        // The Dock and its islands sit directly on the desktop, with no second layer under their labels.
        public static readonly Tone DockTint = Duo(0xB5071B25, 0xCEEBF9F7), DockSolid = Duo(0xE00E252E, 0xEBF2FDFA);
        public static readonly Tone DockStroke = Duo(0x5081DBD1, 0xC0FFFFFF), DockDetail = Duo(0xFFABEEE7, 0xFF14615F);
        // The native acrylic APIs take blue before red.
        public static uint Acrylic(SolidColorBrush brush) { var c = brush.Color; return (uint)c.A << 24 | (uint)c.B << 16 | (uint)c.G << 8 | c.R; }
        public static SolidColorBrush Frozen(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
        public static Tone Duo(uint dark, uint light) { return new Tone(Of(dark), Of(light)); } // 0xAARRGGBB
        static SolidColorBrush Of(uint c) { return Frozen((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c); }

        // Which of the two is used now. The choice: dark, light or auto, which follows Windows. Safe from any thread.
        public static bool Light { get { return light; } }
        static volatile bool light;
        public static bool Wants(string choice) { return choice == "light" || (choice == "auto" && WindowsLight()); }
        public static void Set(string choice) { light = Wants(choice); }
        static bool WindowsLight()
        {
            try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) { object v = k == null ? null : k.GetValue("AppsUseLightTheme"); return !(v is int) || (int)v != 0; } }
            catch (Exception e) { Log.Error("theme", e); return false; }
        }
        public static T Pick<T>(T dark, T light) { return Light ? light : dark; }
    }
    // A colour of the dark look and of the light one. Used as a brush it is the one that counts at that moment; what has been drawn with
    // it does not change by itself, so windows are made again when the theme changes. Both are frozen: they hold on to nothing.
    public sealed class Tone
    {
        public readonly SolidColorBrush Dark, Light;
        public Tone(SolidColorBrush dark, SolidColorBrush light) { Dark = dark; Light = light; }
        public static implicit operator SolidColorBrush(Tone t) { return t == null ? null : Theme.Light ? t.Light : t.Dark; }
    }

    public class MonitorInfo
    {
        public IntPtr Handle; public RECT Bounds, Work; public bool Primary; public string Device; public double Scale;
        // The work area together with the distance that maximised windows keep: what panels at the edge go by.
        public RECT Inner { get { int g = (int)Math.Round(AppBar.Gap * Scale); return new RECT { Left = Math.Max(Bounds.Left, Work.Left - g), Top = Math.Max(Bounds.Top, Work.Top - g), Right = Math.Min(Bounds.Right, Work.Right + g), Bottom = Math.Min(Bounds.Bottom, Work.Bottom + g) }; } }
        // The same place, size and scale. The work area and the handle may be others.
        internal bool Same(MonitorInfo n)
        {
            return n.Device == Device && n.Scale == Scale && n.Primary == Primary && n.Bounds.Left == Bounds.Left && n.Bounds.Top == Bounds.Top && n.Bounds.Right == Bounds.Right && n.Bounds.Bottom == Bounds.Bottom;
        }
        internal static bool Same(List<MonitorInfo> a, List<MonitorInfo> b) { return a.Count == b.Count && a.All(m => b.Any(m.Same)); }
        public static List<MonitorInfo> All()
        {
            var list = new List<MonitorInfo>();
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate (IntPtr m, IntPtr dc, ref RECT r, IntPtr l)
            {
                var i = new MONITORINFOEX { Size = Marshal.SizeOf(typeof(MONITORINFOEX)) };
                if (Native.GetMonitorInfo(m, ref i))
                {
                    uint x, y; double s = 1;
                    if (Native.GetDpiForMonitor(m, 0, out x, out y) == 0) s = x / 96.0;
                    list.Add(new MonitorInfo { Handle = m, Bounds = i.Monitor, Work = i.Work, Primary = (i.Flags & 1) != 0, Device = i.Device, Scale = s });
                }
                return true;
            }, IntPtr.Zero);
            return list;
        }
    }

    // Reserves screen space at an edge, the documented way (AppBar).
    public class AppBar
    {
        public const uint Left = 0, Top = 1, Right = 2, Bottom = 3;
        public static double Gap;                                   // what the bar and the Dock leave free next to them, see Gaps.cs; units
        readonly IntPtr hwnd; readonly uint edge; bool registered; IntPtr monitor; RECT granted;
        static readonly List<AppBar> live = new List<AppBar>(), pending = new List<AppBar>(); int wanted; static double lostAt = -1000, delay; static DateTime due = DateTime.MaxValue;
        public AppBar(IntPtr hwnd, uint edge) { this.hwnd = hwnd; this.edge = edge; }
        // Only correct offsets on edges actually reserved by this shell.
        internal static bool ReservesOrigin(MonitorInfo m)
        {
            bool left = m.Work.Left == m.Bounds.Left, top = m.Work.Top == m.Bounds.Top;
            foreach (var b in live)
            {
                if (b.monitor != m.Handle) continue;
                if (b.edge == Left && b.granted.Right == m.Work.Left) left = true;
                if (b.edge == Top && b.granted.Bottom == m.Work.Top) top = true;
            }
            return left && top;
        }
        // Physical pixels. Returns the rectangle granted by the shell. Safe to call again after changes.
        public RECT Reserve(MonitorInfo m, int thickness)
        {
            var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = hwnd, uCallbackMessage = 0x8000 + 77 };
            if (!registered) registered = Native.SHAppBarMessage(0, ref d) != IntPtr.Zero; // ABM_NEW
            d.uEdge = edge; d.rc = m.Bounds;
            Cut(ref d.rc, thickness);
            if (!registered) { monitor = m.Handle; wanted = thickness; if (!pending.Contains(this)) pending.Add(this); return d.rc; }
            pending.Remove(this);
            Native.SHAppBarMessage(2, ref d); // ABM_QUERYPOS
            Cut(ref d.rc, thickness);
            Native.SHAppBarMessage(3, ref d); // ABM_SETPOS
            granted = d.rc; monitor = m.Handle; if (!live.Contains(this)) live.Add(this);
            return d.rc;
        }
        void Cut(ref RECT r, int t) { if (edge == Top) r.Bottom = r.Top + t; else if (edge == Bottom) r.Top = r.Bottom - t; else if (edge == Left) r.Right = r.Left + t; else r.Left = r.Right - t; }
        // Call after Shell.ExplorerRestarted, before Reserve. Removes first: TaskbarCreated also arrives without a restart.
        public void Forget() { Release(); registered = false; }
        public void Release()
        {
            pending.Remove(this); live.Remove(this);
            if (!registered) return;
            var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = hwnd };
            Native.SHAppBarMessage(1, ref d); registered = false; // ABM_REMOVE
        }
        // Another program can silently set the work area back to the full screen, and Explorer then ignores a repeated
        // Reserve. Trims the area to our bars again, for this session only, more slowly if it keeps happening.
        // Called about once a second; does nothing while the reservations hold.
        internal static void Guard(List<MonitorInfo> monitors)
        {
            var lost = new List<RECT>();
            foreach (var m in monitors)
            {
                // Only Explorer can undo the reservation on release, so retry registration before correcting the work area.
                bool added = false;
                foreach (var b in pending.ToArray()) if (b.monitor == m.Handle) { b.Reserve(m, b.wanted); added |= b.registered; }
                if (added) continue; // the work area has just changed
                RECT w = m.Work; bool bad = false; int bottom = 0;
                foreach (var b in live)
                {
                    if (b.monitor != m.Handle) continue;
                    if (b.edge == Top && w.Top < b.granted.Bottom) { w.Top = b.granted.Bottom; bad = true; }
                    if (b.edge == Left && w.Left < b.granted.Right) { w.Left = b.granted.Right; bad = true; }
                    if (b.edge == Right && w.Right > b.granted.Left) { w.Right = b.granted.Left; bad = true; }
                    if (b.edge == Bottom)
                    {
                        bottom += b.granted.Height;
                        if (w.Bottom > b.granted.Top) { w.Bottom = b.granted.Top; bad = true; }
                    }
                }
                // The granted rectangle can itself be shifted up by Explorer. Compare heights,
                // not the position of the Dock's transparent window (which also holds tooltips).
                if (m.Primary) Taskbar.CheckSpace(m, bottom);
                if (bad && w.Height > 200 && w.Width > 200) lost.Add(w);
            }
            if (lost.Count == 0) { due = DateTime.MaxValue; return; }
            if (due == DateTime.MaxValue)
            {
                double now = Environment.TickCount / 1000.0;
                delay = Math.Abs(now - lostAt) < 10 + delay ? Math.Min(10, Math.Max(1, delay * 2)) : 0; lostAt = now;
                due = DateTime.UtcNow.AddSeconds(delay);
            }
            if (DateTime.UtcNow < due) return;
            due = DateTime.MaxValue;
            foreach (var w in lost) { RECT r = w; Native.SystemParametersInfo(0x2F, 0, ref r, 0); } // SPI_SETWORKAREA, not saved
        }
    }

    public class AppWindow { public IntPtr Handle; public uint Pid; public string Title, ExePath, Aumid; }

    // Window tracking and shell-wide events. All events are raised on the UI thread.
    public static class Shell
    {
        public static event Action ForegroundChanged;
        public static event Action WindowsChanged;      // windows opened/closed/renamed; coalesced
        internal static event Action WindowLayoutChanged; // excludes changes to the title alone
        public static event Action DisplaysChanged;     // monitors changed; coalesced, rebuild your windows
        public static event Action ExplorerRestarted;
        public static event Action FullscreenChanged;   // re-check IsFullscreen(monitor)
        public static event Action ColoursChanged;      // the light or dark mode of Windows

        public static IntPtr Foreground { get; private set; }   // last foreground window that is not ours
        public static IntPtr Behind { get; private set; }       // the last one that is not a panel of Windows either (Start, search)
        static Native.WinEventProc proc; static readonly List<IntPtr> hooks = new List<IntPtr>();
        static DispatcherTimer coalesce, slow, display; static HwndSource sink; static uint taskbarCreated; static bool layoutChanged;
        // Many background programs create and immediately destroy hidden helper windows.
        // Only suppress a destruction if we observed the matching hidden creation.
        static readonly HashSet<IntPtr> unseen = new HashSet<IntPtr>();
        static HashSet<string> full = new HashSet<string>();
        static readonly uint myPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        public static void Start()
        {
            if (hooks.Count > 0) return; proc = OnEvent;
            Hook(0x0003, 0x0003);  // EVENT_SYSTEM_FOREGROUND
            Hook(0x0016, 0x0017);  // MINIMIZESTART..END
            Hook(0x8000, 0x8003);  // OBJECT_CREATE..HIDE
            Hook(0x800C, 0x800C);  // NAMECHANGE
            Hook(0x8017, 0x8018);  // CLOAKED..UNCLOAKED
            coalesce = Timer(150, delegate
            {
                coalesce.Stop(); bool layout = layoutChanged; layoutChanged = false;
                Recheck(); Raise(WindowsChanged);
                if (layout) { Raise(WindowLayoutChanged); CheckFullscreen(); }
            });
            slow = Timer(1000, delegate
            {
                Recheck(); var monitors = MonitorInfo.All();
                if (display == null || !display.IsEnabled) AppBar.Guard(monitors);
                CheckFullscreen(monitors);
            }); slow.Start();
            display = Timer(700, delegate { display.Stop(); Raise(DisplaysChanged); CheckFullscreen(); });
            taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
            // A hidden top-level window: message-only windows do not get broadcasts.
            sink = new HwndSource(new HwndSourceParameters("MacShellSink") { Width = 0, Height = 0, WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80 });
            sink.AddHook(Sink);
            Update(Native.GetForegroundWindow()); CheckFullscreen();
        }
        public static void Stop()
        {
            foreach (IntPtr h in hooks) Native.UnhookWinEvent(h); hooks.Clear();
            if (coalesce != null) { coalesce.Stop(); slow.Stop(); display.Stop(); sink.Dispose(); coalesce = null; }
            full.Clear(); unseen.Clear(); layoutChanged = false; Foreground = aligned = IntPtr.Zero;
        }
        static DispatcherTimer Timer(int ms, EventHandler h) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += h; return t; }
        // WINEVENT_OUTOFCONTEXT | SKIPOWNPROCESS: events are delivered to us, nothing is loaded elsewhere.
        static void Hook(uint a, uint b) { hooks.Add(Native.SetWinEventHook(a, b, IntPtr.Zero, proc, 0, 0, 2)); }
        static void Raise(Action a)
        {
            if (a == null) return;
            foreach (Action x in a.GetInvocationList()) { try { x(); } catch (Exception e) { Log.Error("event", e); } }
        }
        static IntPtr Sink(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == taskbarCreated) Raise(ExplorerRestarted);
            else if (msg == 0x7E) { display.Stop(); display.Start(); } // WM_DISPLAYCHANGE
            else if (msg == 0x1A && l != IntPtr.Zero && Marshal.PtrToStringUni(l) == "ImmersiveColorSet") Raise(ColoursChanged); // WM_SETTINGCHANGE
            return IntPtr.Zero;
        }
        static void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time)
        {
            if (ev == 3) { if (hwnd != aligned) aligned = IntPtr.Zero; unseen.Remove(hwnd); Update(hwnd); CheckFullscreen(); return; }
            if (ev >= 0x8000 && (obj != 0 || child != 0 || hwnd == IntPtr.Zero)) return;
            if (ev == 0x8002) Taskbar.Shown(hwnd);
            if (ev == 0x8000 && !Native.IsWindowVisible(hwnd))
            {
                if (unseen.Count >= 1024) unseen.Clear(); // missed events can only cost an extra refresh
                unseen.Add(hwnd); return;
            }
            if (ev == 0x800C && !Native.IsWindowVisible(hwnd)) return;
            if (unseen.Remove(hwnd) && ev == 0x8001) return;
            if (ev != 0x800C) layoutChanged = true;
            if (coalesce != null && !coalesce.IsEnabled) coalesce.Start();
        }
        // The foreground event can arrive early or not at all (restoring a minimised window).
        static void Recheck() { IntPtr h = Native.GetForegroundWindow(); if (h != Foreground) Update(h); }
        static void Update(IntPtr h)
        {
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            if (h == IntPtr.Zero || pid == myPid) return;
            Foreground = h; if (Native.Class(h) != "Windows.UI.Core.CoreWindow") Behind = h; Raise(ForegroundChanged);
        }
        static void CheckFullscreen(List<MonitorInfo> monitors = null)
        {
            var now = new HashSet<string>();
            IntPtr f = Native.GetForegroundWindow(); uint pid; Native.GetWindowThreadProcessId(f, out pid);
            var mons = monitors ?? MonitorInfo.All();
            mons.RemoveAll(m => { if (!Covers(f, pid, m, true)) return false; now.Add(m.Device); return true; });
            // Check the first app on each remaining monitor in one pass, without opening processes or asking for shell properties.
            if (mons.Count != 0) Native.EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
                IntPtr mon = Native.MonitorFromWindow(h, 0); var m = mons.Find(x => x.Handle == mon); if (m == null) return true;
                uint p; Native.GetWindowThreadProcessId(h, out p); if (p == myPid) return true;
                long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
                if ((ex & (Native.WS_EX_TOOLWINDOW | Native.WS_EX_TRANSPARENT)) != 0 || ((ex & Native.WS_EX_APPWINDOW) == 0 && (Native.GetWindow(h, 4) != IntPtr.Zero || (ex & Native.WS_EX_NOACTIVATE) != 0))) return true;
                string c = Native.Class(h); if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" || c == "XamlExplorerHostIslandWindow" || c == "Windows.UI.Core.CoreWindow" || Cloaked(h)) return true;
                if (Covers(h, p, m)) now.Add(m.Device);
                mons.Remove(m); return mons.Count != 0;
            }, IntPtr.Zero);
            if (!now.SetEquals(full)) { full = now; Raise(FullscreenChanged); }
        }
        // Some games request a monitor-sized popup at rcWork's origin. The
        // right/bottom edges then cross into the next screen, and neither
        // Shell nor the game recognises that this is a full-screen window.
        static IntPtr aligned;
        static uint alignedPid;
        internal static bool AtWorkOrigin(RECT window, MonitorInfo screen)
        {
            return window.Left == screen.Work.Left && window.Top == screen.Work.Top &&
                (window.Left != screen.Bounds.Left || window.Top != screen.Bounds.Top) &&
                window.Width == screen.Bounds.Width && window.Height == screen.Bounds.Height;
        }
        internal static bool BorderlessPopup(long style, long ex, RECT client, MonitorInfo m)
        {
            const long Popup = 0x80000000, Child = 0x40000000, Caption = 0x00C00000, Thick = 0x00040000, Maximise = 0x01000000;
            return (style & (Popup | Child | Caption | Thick | Maximise)) == Popup &&
                (ex & (Native.WS_EX_APPWINDOW | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE)) == Native.WS_EX_APPWINDOW &&
                client.Width == m.Bounds.Width && client.Height == m.Bounds.Height;
        }
        static void AlignPopup(IntPtr h, uint pid, MonitorInfo m)
        {
            // One attempt per foreground window. Never fight a program that
            // insists on a position of its own, or interfere with a drag.
            if ((aligned == h && alignedPid == pid) || !AppBar.ReservesOrigin(m) ||
                Native.GetWindow(h, 4) != IntPtr.Zero || Cloaked(h) || Native.MonitorFromWindow(h, 0) != m.Handle) return;
            RECT client;
            if (!MissionNative.GetClientRect(h, out client) ||
                !BorderlessPopup(Native.GetWindowLongPtr(h, -16).ToInt64(), Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64(), client, m) ||
                (DockNative.GetAsyncKeyState(1) & 0x8000) != 0 || Native.GetForegroundWindow() != h) return;
            aligned = h; alignedPid = pid;
            const uint NoOwnerZOrder = 0x0200, Async = 0x4000;
            if (!Native.SetWindowPos(h, IntPtr.Zero, m.Bounds.Left, m.Bounds.Top, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | NoOwnerZOrder | Async)) return;
            // Recheck the actual new rectangle before hiding either panel.
            layoutChanged = true;
            if (coalesce != null && !coalesce.IsEnabled) coalesce.Start();
        }
        internal static bool Covers(IntPtr h, uint pid, MonitorInfo m, bool foreground = false)
        {
            if (h == IntPtr.Zero || pid == myPid || !Native.IsWindowVisible(h) || Native.IsIconic(h)) return false;
            RECT r; if (!Native.GetWindowRect(h, out r)) return false;
            if (r.Left > m.Bounds.Left || r.Top > m.Bounds.Top || r.Right < m.Bounds.Right || r.Bottom < m.Bounds.Bottom)
            {
                if (foreground && AtWorkOrigin(r, m)) AlignPopup(h, pid, m);
                return false;
            }
            // An ordinary maximised window also covers the monitor when nothing reserves space there.
            long style = Native.GetWindowLongPtr(h, -16).ToInt64();
            if ((style & 0x01000000) != 0 && (style & 0x00040000) != 0) return false; // WS_MAXIMIZE + WS_THICKFRAME
            string c = Native.Class(h);
            return c != "Progman" && c != "WorkerW" && c != "Shell_TrayWnd" && c != "XamlExplorerHostIslandWindow" && c != "Windows.UI.Core.CoreWindow" && !Cloaked(h);
        }
        public static bool IsFullscreen(MonitorInfo m) { return full.Contains(m.Device); }
        public static bool Cloaked(IntPtr h) { int c; return Native.DwmGetWindowAttribute(h, 14, out c, 4) == 0 && c != 0; }

        // App windows, topmost first; the same rules the taskbar uses.
        // elsewhere: also those that Windows itself hides, because they are on another desktop.
        public static List<AppWindow> Windows() { return Windows(false); }
        public static List<AppWindow> Windows(bool elsewhere)
        {
            var list = new List<AppWindow>();
            Native.EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                string t; uint pid; if (!IsApp(h, elsewhere, out t, out pid)) return true;
                list.Add(new AppWindow { Handle = h, Pid = pid, Title = t, ExePath = Native.ProcessPath(pid), Aumid = WindowAumid(h) });
                return true;
            }, IntPtr.Zero);
            // In front of a window that does not answer Windows puts a picture of it, and both are there: one is enough.
            foreach (var g in list.Where(w => Native.Class(w.Handle) == "Ghost").ToList()) { IntPtr real = DockNative.HungWindowFromGhostWindow(g.Handle); list.RemoveAll(w => w.Handle == real); }
            return list;
        }
        static bool IsApp(IntPtr h, bool elsewhere, out string t, out uint pid)
        {
            t = null; pid = 0; if (!Native.IsWindowVisible(h)) return false;
            long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
            bool app = (ex & Native.WS_EX_APPWINDOW) != 0;
            if ((ex & Native.WS_EX_TOOLWINDOW) != 0 || (!app && (Native.GetWindow(h, 4) != IntPtr.Zero || (ex & Native.WS_EX_NOACTIVATE) != 0))) return false;
            int cloak; if (Native.DwmGetWindowAttribute(h, 14, out cloak, 4) != 0) cloak = 0;
            if ((ex & Native.WS_EX_TRANSPARENT) != 0 || (cloak != 0 && !(elsewhere && cloak == 2))) return false; // click-through overlays are not app windows
            t = Native.Text(h); if (t.Length == 0) return false;
            string c = Native.Class(h); if (c == "Progman" || c == "WorkerW") return false;
            Native.GetWindowThreadProcessId(h, out pid); return pid != myPid;
        }
        // The two topmost app windows of each monitor, without asking who they belong to. Those that always lie on top do not count.
        public static Dictionary<IntPtr, List<IntPtr>> TopTwo(int monitors)
        {
            var d = new Dictionary<IntPtr, List<IntPtr>>(); int full = 0;
            Native.EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                string t; uint pid; if (Native.IsIconic(h) || (Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64() & 8) != 0 || !IsApp(h, false, out t, out pid)) return true; IntPtr m = Native.MonitorFromWindow(h, 2);
                List<IntPtr> a; if (!d.TryGetValue(m, out a)) d[m] = a = new List<IntPtr>(); if (a.Count < 2) { a.Add(h); if (a.Count == 2) full++; } return full < monitors;
            }, IntPtr.Zero);
            return d;
        }
        public static string WindowAumid(IntPtr h) { return WindowText(h, 5); }
        // System.AppUserModel: 2 the command that starts it again, 3 its icon, 4 its name, 5 the ID.
        public static string WindowText(IntPtr h, uint what)
        {
            Guid iid = typeof(IPropertyStore).GUID; IPropertyStore s;
            if (Native.SHGetPropertyStoreForWindow(h, ref iid, out s) != 0 || s == null) return null;
            try
            {
                var k = new PROPERTYKEY { Fmt = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Pid = what };
                PROPVARIANT v; if (s.GetValue(ref k, out v) != 0) return null;
                try { return v.Vt == 31 ? Marshal.PtrToStringUni(v.Ptr) : null; } finally { Native.PropVariantClear(ref v); }
            }
            finally { Marshal.ReleaseComObject(s); }
        }
        // Only the program that got the last input may take the focus. What was started without a click, by a screen corner, asks for that with an empty mouse message: nothing moves and no key is pressed.
        public static void Claim() { Native.mouse_event(0, 0, 0, 0, UIntPtr.Zero); }
        public static IntPtr Activated;                             // the window that was asked for last
        public static void Activate(IntPtr h)
        {
            Activated = h; if (Native.IsIconic(h)) Show(h, Native.SW_RESTORE, 0xF120); // SC_RESTORE
            Native.SetForegroundWindow(Native.IsWindowEnabled(h) ? h : Native.GetLastActivePopup(h)); // a dialog blocks its owner
        }
        // Windows refuses ShowWindow for a program that runs as administrator; the command from the window menu it lets through.
        public static void Show(IntPtr h, int how, int command) { if (!Native.ShowWindowAsync(h, how)) Native.PostMessage(h, 0x112, new IntPtr(command), IntPtr.Zero); }
        // Asks a window to close. While a dialog blocks it, shows the dialog instead.
        public static void Close(IntPtr h)
        {
            if (Native.IsWindowEnabled(h)) Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); else Activate(h);
        }
    }

    public static class Icons
    {
        static readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        // name: file path, .lnk, or shell name such as "shell:AppsFolder\<AUMID>" or "shell:RecycleBinFolder".
        // Returns a frozen, alpha-correct bitmap, or null.
        public static BitmapSource Get(string name, int size)
        {
            string key = size + "|" + name; BitmapSource b;
            if (cache.TryGetValue(key, out b)) return b;
            b = Load(name, size, 4); // SIIGBF_ICONONLY
            if (b != null) cache[key] = b;
            return b;
        }
        public static void Invalidate(string name) { foreach (var k in new List<string>(cache.Keys)) if (k.EndsWith("|" + name, StringComparison.OrdinalIgnoreCase)) cache.Remove(k); }
        // flags 0 gives a thumbnail when there is one. Not cached. Callable from an STA thread.
        public static BitmapSource Load(string name, int size, int flags)
        {
            Guid iid = typeof(IShellItemImageFactory).GUID; IShellItemImageFactory f; IntPtr hb;
            if (Native.SHCreateItemFromParsingName(name, IntPtr.Zero, ref iid, out f) != 0 || f == null) return null;
            try
            {
                if (f.GetImage(new SIZE { W = size, H = size }, flags, out hb) != 0 || hb == IntPtr.Zero) return null;
                try { return FromHBitmap(hb); } finally { Native.DeleteObject(hb); }
            }
            finally { Marshal.ReleaseComObject(f); }
        }
        static BitmapSource FromHBitmap(IntPtr hb)
        {
            BITMAP bm; if (Native.GetObject(hb, Marshal.SizeOf(typeof(BITMAP)), out bm) == 0) return null;
            var bi = new BITMAPINFOHEADER { Size = 40, Width = bm.Width, Height = -Math.Abs(bm.Height), Planes = 1, BitCount = 32 };
            int stride = bm.Width * 4; var px = new byte[stride * Math.Abs(bm.Height)];
            IntPtr dc = Native.GetDC(IntPtr.Zero);
            try { if (Native.GetDIBits(dc, hb, 0, (uint)Math.Abs(bm.Height), px, ref bi, 0) == 0) return null; } finally { Native.ReleaseDC(IntPtr.Zero, dc); }
            bool alpha = false, straight = false; // straight: some icons are not premultiplied
            for (int i = 3; i < px.Length; i += 4) { byte a = px[i]; if (a != 0) alpha = true; if (px[i - 1] > a || px[i - 2] > a || px[i - 3] > a) straight = true; }
            var b = BitmapSource.Create(bm.Width, Math.Abs(bm.Height), 96, 96, !alpha ? PixelFormats.Bgr32 : straight ? PixelFormats.Bgra32 : PixelFormats.Pbgra32, null, px, stride);
            b.Freeze(); return b;
        }
    }

    // Hides the Windows taskbar and always brings it back.
    public static class Taskbar
    {
        static string StateFile { get { return Path.Combine(Log.Dir, "taskbar.state"); } }
        static DispatcherTimer timer; static bool peek; static bool active; static HashSet<IntPtr> shown;
        static readonly HashSet<IntPtr> needed = new HashSet<IntPtr>();
        static IEnumerable<IntPtr> Bars()
        {
            IntPtr h = Native.TrayWindow(); if (h != IntPtr.Zero) yield return h;
            h = IntPtr.Zero; while ((h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) yield return h;
        }
        static APPBARDATA Data() { return new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = Native.TrayWindow() }; }
        static void SetState(int s) { var d = Data(); d.lParam = new IntPtr(s); Native.SHAppBarMessage(10, ref d); }
        static int Saved()
        {
            string s; try { s = File.ReadAllText(StateFile).Trim(); } catch (FileNotFoundException) { return -1; }
            if (s.Length != 1 || s[0] < '0' || s[0] > '3') throw new InvalidDataException();
            return s[0] - '0';
        }
        // Zero is a valid preference, but also what we get when Explorer is missing.
        static bool Ready(APPBARDATA d) { return d.hWnd != IntPtr.Zero && Native.SHAppBarMessage(5, ref d) != IntPtr.Zero && d.hWnd == Native.TrayWindow(); }

        // Explorer can turn auto-hide off while its windows remain invisible. The usual
        // visibility check then succeeds, but a second taskbar still takes up screen space.
        internal sealed class SpaceWatch
        {
            internal int Extra { get; private set; }
            int? last;
            internal bool Due(MonitorInfo monitor, int reserved, int tick)
            {
                int extra = monitor.Bounds.Bottom - monitor.Work.Bottom - reserved;
                // Wait for two matching work areas after a resize. Don't poll Explorer
                // continuously if the extra space belongs to another program.
                if (extra != Extra) { Extra = extra; return false; }
                if (extra <= 0 || (last.HasValue && unchecked((uint)(tick - last.Value)) < 30000)) return false;
                last = tick; return true;
            }
            internal bool NeedsAutoHide(int extra, uint edge, int height, long state)
            {
                return Extra == extra && edge == AppBar.Bottom && height > 0 && extra >= height && (state == 0 || state == 2);
            }
        }
        static SpaceWatch space;
        internal static void CheckSpace(MonitorInfo monitor, int reserved)
        {
            var watch = space;
            if (watch != null && watch.Due(monitor, reserved, Environment.TickCount)) CheckHidden(watch, watch.Extra);
        }
        static async void CheckHidden(SpaceWatch watch, int extra)
        {
            try
            {
                var d = Data(); IntPtr h = d.hWnd; RECT rect;
                if (h == IntPtr.Zero || Native.IsWindowVisible(h) || !Native.GetWindowRect(h, out rect) || extra < rect.Height) return;
                // Shell messages can wait on Explorer. Only change the state on the UI
                // thread, after confirming that the same Dock still manages this taskbar.
                long state = await System.Threading.Tasks.Task.Run(delegate
                {
                    if (Native.SHAppBarMessage(5, ref d) == IntPtr.Zero) return -1L;
                    var query = d;
                    return Native.SHAppBarMessage(4, ref query).ToInt64();
                });
                if (space != watch || !watch.NeedsAutoHide(extra, d.uEdge, d.rc.Height, state) ||
                    h != Native.TrayWindow() || Native.IsWindowVisible(h) || !Lost) return;
                SetState(1); // keep the original preference saved by Hide for Restore
            }
            catch (Exception e) { Log.Error("taskbar space", e); }
        }
        public static void Hide()
        {
            var d = Data(); if (!Ready(d)) throw new TimeoutException();
            if (Saved() < 0)
            {
                long s = Native.SHAppBarMessage(4, ref d).ToInt64();
                if (s < 0 || s > 3 || !Ready(d)) throw new TimeoutException();
                Exchange.Write(StateFile, s.ToString(), false);
            }
            shown = null; active = true; Conceal();
            if (timer == null)
            {
                timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                timer.Tick += delegate { if (!peek) Apply(); };
                Shell.ExplorerRestarted += delegate { if (active && !peek) Conceal(); };
            }
            timer.Start();
        }
        static void Conceal()
        {
            space = new SpaceWatch(); // invalidate any pending reply from the previous session
            SetState(1); Apply();
        }
        public static event Action PeekChanged;
        public static bool Managed { get { return active; } }       // hidden by us at the moment
        static void Apply()
        {
            foreach (IntPtr h in Bars()) if (Native.IsWindowVisible(h))
            {
                IntPtr m = Native.MonitorFromWindow(h, 2);
                if (Native.ShowWindowAsync(h, Native.SW_HIDE) && m != IntPtr.Zero) needed.Add(m);
            }
        }
        // Explorer shows its taskbars again at every change of the displays, on each monitor. Until the next look of the timer they would stay in sight.
        internal static void Shown(IntPtr h)
        {
            if (!active || peek) return; string c = Native.Class(h);
            if (c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") Apply();
        }
        public static bool Peeking { get { return peek; } }
        // Temporarily shows the real taskbar, for tray icons.
        public static void TogglePeek()
        {
            if (!active) return; // the taskbar is not ours to hide
            peek = !peek;
            if (peek) { space = null; SetState(0); foreach (IntPtr h in Bars()) Native.ShowWindowAsync(h, Native.SW_SHOWNA); }
            else Conceal();
            if (PeekChanged != null) PeekChanged();
        }
        public static bool Lost { get { return File.Exists(StateFile); } }
        // Safe to call at any time and from any process. wait: how long to wait for Explorer, in ms.
        // The saved state is deleted only after Explorer confirms it, so a later try can finish the job.
        public static bool Restore(int wait, Func<bool> stop = null)
        {
            active = peek = false; space = null; if (timer != null) timer.Stop();
            for (int t = 0; ; t += 250)
            {
                if (stop != null && stop()) return false;
                var d = Data();
                if (d.hWnd != IntPtr.Zero)
                {
                    // A posted show is not confirmation. Check the same windows on the next pass, including the secondary bars.
                    var bars = new HashSet<IntPtr>(Bars()); bool visible = bars.Contains(d.hWnd) && shown != null && shown.SetEquals(bars);
                    foreach (IntPtr h in bars) { if (!Native.IsWindowVisible(h)) visible = false; if (!visible) Native.ShowWindowAsync(h, Native.SW_SHOWNA); }
                    // A secondary bar can disappear before its replacement is ready. A disconnected display needs none.
                    if (visible && needed.Count != 0)
                    {
                        var present = new HashSet<IntPtr>(bars.Select(h => Native.MonitorFromWindow(h, 2)));
                        visible = !MonitorInfo.All().Any(m => needed.Contains(m.Handle) && !present.Contains(m.Handle));
                    }
                    shown = bars;
                    try
                    {
                        int s = Saved(); bool restored = s < 0;
                        if (!restored && Ready(d))
                        {
                            long state = Native.SHAppBarMessage(4, ref d).ToInt64();
                            if (state >= 0 && state <= 3 && Ready(d) && (stop == null || !stop()))
                            {
                                restored = (state & 1) == (s & 1); if (!restored) SetState(s);
                            }
                        }
                        if (visible && restored && d.hWnd == Native.TrayWindow() && bars.SetEquals(Bars()) && !bars.Any(h => !Native.IsWindowVisible(h)) && (stop == null || !stop()))
                        {
                            if (s >= 0) File.Delete(StateFile); needed.Clear(); shown = null; return true;
                        }
                    }
                    catch (Exception e) { if (wait > 0 && t == 0) Log.Error("restore", e); }
                }
                if (t >= wait) { if (wait > 0) Log.Write("taskbar not restored yet"); return false; }
                System.Threading.Thread.Sleep(250);
            }
        }
    }
}
