// Compile only MikuPlay.cs against this fake desktop. No shell bootstrap,
// operating-system window handles, input sampling or on-disk preferences.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace MacShell
{
    struct RECT
    {
        public int Left, Top, Right, Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }
    struct POINT { public int X, Y; }
    class MonitorInfo
    {
        public bool Primary => true;
        public double Scale => 1;
        public IntPtr Handle => new IntPtr(20);
        public RECT Work => new RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
        public static List<MonitorInfo> All() => new List<MonitorInfo> { new MonitorInfo() };
    }
    static class Shell
    {
        public static bool Full;
        public static event Action FullscreenChanged;
        public static event Action DisplaysChanged;
        public static bool IsFullscreen(MonitorInfo m) => Full;
        public static bool Cloaked(IntPtr h) => false;
        public static void ChangeScreen(bool full)
        {
            Full = full;
            FullscreenChanged?.Invoke();
            DisplaysChanged?.Invoke();
        }
    }

    // These names shadow the two WPF types inside the test executable only.
    // The note can draw into memory, but an actual Window cannot be created.
    sealed class Window
    {
        public static Window Current;
        public string Title;
        public WindowStyle WindowStyle;
        public ResizeMode ResizeMode;
        public WindowStartupLocation WindowStartupLocation;
        public bool AllowsTransparency, Focusable, IsHitTestVisible, ShowActivated, Topmost, ShowInTaskbar, IsVisible;
        public double Width, Height;
        public Brush Background;
        public object Content;
        public event EventHandler SourceInitialized;
        bool initialized;

        public Window() { Current = this; }
        public void Init()
        {
            if (initialized) return;
            initialized = true;
            SourceInitialized?.Invoke(this, EventArgs.Empty);
        }
        public void Show() { IsVisible = true; }
        public void Hide() { IsVisible = false; }
        public void Close() { IsVisible = false; Current = null; }
    }
    sealed class WindowInteropHelper
    {
        readonly Window window;
        public WindowInteropHelper(Window window) { this.window = window; }
        public IntPtr Handle => new IntPtr(22);
        public IntPtr EnsureHandle() { window.Init(); return Handle; }
    }

    static class Log
    {
        public static bool Test => true;
        public static void Error(string where, Exception error) { throw new Exception(where, error); }
    }
    static class DockNative
    {
        public static short GetAsyncKeyState(int key) { throw new Exception("Input must not be sampled"); }
    }
    static class Native
    {
        public static uint Pid = 111;
        public static bool Minimized, Refuse, ClickThrough, Hidden;
        public static readonly List<int> Commands = new List<int>();
        public const uint SWP_NOACTIVATE = 16, SWP_NOZORDER = 4;
        public const int GWL_EXSTYLE = -20, SW_SHOWNOACTIVATE = 4;

        public static void MakeOverlay(IntPtr h, bool transparent) { ClickThrough = transparent; }
        public static void SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags)
        {
            if (h != new IntPtr(22) || (flags & SWP_NOACTIVATE) == 0 || x < 0 || x + w > 1920 || y + height > 1080)
                throw new Exception("Unexpected overlay position or activation");
        }
        public static bool IsWindowVisible(IntPtr h) => !Hidden;
        public static bool IsWindowEnabled(IntPtr h) => true;
        public static bool IsIconic(IntPtr h) => Minimized;
        public static IntPtr GetWindow(IntPtr h, int i) => IntPtr.Zero;
        public static IntPtr GetLastActivePopup(IntPtr h) => h;
        public static IntPtr GetForegroundWindow() => new IntPtr(23);
        public static bool GetWindowRect(IntPtr h, out RECT r) { r = new RECT(); return true; }
        public static IntPtr GetAncestor(IntPtr h, int i) => h;
        public static IntPtr MonitorFromWindow(IntPtr h, int i) => h;
        public static IntPtr GetWindowLongPtr(IntPtr h, int i) => h;
        public static string Class(IntPtr h) => "Notepad";
        public static string ProcessPath(uint id) => "notepad.exe";
        public static uint GetWindowThreadProcessId(IntPtr h, out uint pid) { pid = Pid; return 123; }
        public static void EnumWindows(Func<IntPtr, IntPtr, bool> cb, IntPtr data)
        {
            throw new Exception("No desktop enumeration in a test");
        }
        public static bool ShowWindowAsync(IntPtr h, int cmd)
        {
            if (h != new IntPtr(24) || (cmd != 4 && cmd != 7)) throw new Exception("Unsafe window command");
            if (Refuse) return false;
            Commands.Add(cmd);
            Minimized = cmd == 7;
            return true;
        }
    }

    static class Probe
    {
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;
        static int checks;
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("Failed: " + label);
            ++checks;
        }
        // Exercise the real time-limited state transition without waiting for
        // the random schedule or asking Windows for the last input timestamp.
        static bool Begin(int handle = 24) => (bool)typeof(MikuPlay).GetMethod("Begin", Hidden)
            .Invoke(null, new object[] { new IntPtr(handle) });
        static bool Allowed(string exe = "notepad.exe", string kind = "Notepad", long style = 0x10CF0000, long extra = 0)
            => (bool)typeof(MikuPlay).GetMethod("Allowed", Hidden).Invoke(null, new object[] { exe, kind, style, extra });

        static void Bind()
        {
            MikuPlay.Setup = window => { window.Width = window.Height = 102; };
            MikuPlay.Pose = (time,direction,moving) => {};
        }
        static void TestMotion()
        {
            var m = new MikuMotion { Detailed=true };
            m.Bounds(800,600);
            m.Pick(m.X+10,m.Y+10); m.Drag(310,110); m.Step(.04);
            Check(m.Held && m.X==300 && m.Y==100 && m.Pose>=5 && m.Pose<=10,"held by pointer");
            m.Release(); m.Step(.04);
            Check(m.Pose==4 && m.Y>100,"gravity");
            for(int i=0;i<36;i++) m.Step(.04);
            Check(m.Moving && m.Y==600,"land then walk");
            m.Pick(m.X,m.Y); m.Drag(0,55); m.Release();
            Check(m.State==MikuMotion.Mode.Wall,"wall catch");
            for(int i=0;i<20;i++) m.Step(.04);
            Check(m.State==MikuMotion.Mode.Ceiling && m.X>0 && m.Y==0,"ceiling");
            for(int i=0;i<150;i++) m.Step(.04);
            Check(m.Y==600,"ceiling drop");
            m=new MikuMotion {Detailed=true};
            m.Bounds(800,600); m.Ledge(true,m.X,772,200,590);
            for(int i=0;i<115;i++)m.Step(.04);
            Check(m.State==MikuMotion.Mode.Ledge,"sitting on window");
            m.Ledge(false,0,0,0,0);
            Check(m.State==MikuMotion.Mode.Falling,"lost ledge");
        }

        static void TestRestoration(Action stop, string label)
        {
            if (!MikuPlay.Custom) Bind();
            MikuPlay.Apply(true, true, null);
            Check(Begin() && Native.Minimized && MikuPlay.CanUndo, "setup " + label);
            stop();
            Check(!Native.Minimized && !MikuPlay.CanUndo, label);
        }

        [STAThread]
        static void Main()
        {
            Check(Allowed(), "Notepad");
            Check(Allowed("Notepad++.exe", "Notepad++"), "Notepad++");
            Check(!Allowed("explorer.exe", "CabinetWClass"), "shell");
            Check(!Allowed("game.exe", "Notepad"), "game");
            Check(!Allowed("notepad.exe", "#32770"), "dialog");
            foreach (long n in new long[] { 0x80000000L, 0x40000000, 0x20000000, 0x08000000, 0x01000000 })
                Check(!Allowed(style: n | 0x10CF0000), "unsafe style " + n);
            foreach (long n in new long[] { 8, 128, 0x80000, 0x20, 0x08000000, 1 })
                Check(!Allowed(extra: n), "unsafe extended style " + n);

            MikuPlay.Apply(false, true, null);
            Check(Window.Current == null && !Begin(), "no walking");
            MikuPlay.Apply(true, false, null);
            Check(Window.Current==null && !Begin(), "no second character when frames missing");
            TestMotion(); Bind();
            MikuPlay.Apply(true,false,null);
            Check(!Begin(), "no pranks");
            Check(!Native.ClickThrough && Window.Current.IsHitTestVisible && !Window.Current.Focusable &&
                !Window.Current.ShowActivated && !Window.Current.ShowInTaskbar, "single interactive character");
            MikuPlay.Apply(true, true, null);
            var attempt = typeof(MikuPlay).GetField("nextAttempt", Hidden);
            double first = (double)attempt.GetValue(null);
            Check(first >= 300, "no immediate prank at startup");
            MikuPlay.Apply(true, true, null);
            Check((double)attempt.GetValue(null) == first, "refresh preserves cooldown");
            Shell.ChangeScreen(true);
            Check(!Window.Current.IsVisible && !Begin(), "fullscreen");
            Shell.ChangeScreen(false);
            Check(Window.Current.IsVisible && !Begin(23), "active window excluded");
            Native.Hidden = true;
            Check(!Begin(), "hidden window");
            Native.Hidden = false;
            Native.Minimized = true;
            Check(!Begin(), "window already minimized");
            Native.Minimized = false;
            Native.Refuse = true;
            Check(!Begin() && !MikuPlay.CanUndo, "refused minimize");
            Native.Refuse = false;
            Check(Begin() && MikuPlay.CanUndo && !Begin(), "single window");
            MikuPlay.Undo();
            MikuPlay.Undo();
            Check(!Native.Minimized && !MikuPlay.CanUndo && Native.Commands.Count == 2 &&
                Native.Commands[0] == 7 && Native.Commands[1] == 4, "undo exactly once without activation");

            TestRestoration(() => MikuPlay.Apply(false, false, null), "both disabled");
            TestRestoration(MikuPlay.Stop, "stop");
            TestRestoration(() => MikuPlay.Apply(true, false, null), "pranks disabled");
            TestRestoration(() => MikuPlay.Apply(false, true, null), "walking disabled");
            TestRestoration(() => Shell.ChangeScreen(true), "game enters fullscreen");
            Shell.ChangeScreen(false);
            Check(Begin(), "reuse setup");
            ++Native.Pid;
            MikuPlay.Undo();
            Check(Native.Minimized && !MikuPlay.CanUndo, "window handle reused by another process");
            Native.Minimized = false;

            var timer = Stopwatch.StartNew();
            Check(Begin() && Native.Minimized, "timer setup");
            while (MikuPlay.CanUndo && timer.ElapsedMilliseconds < 4100) Thread.Sleep(10);
            Check(!MikuPlay.CanUndo && !Native.Minimized && timer.ElapsedMilliseconds <= 4000,
                "timer restores even without dispatcher messages");
            MikuPlay.Stop();
            Check(Window.Current == null, "overlay released");
            timer.Stop();

            // No artwork or image loading needed to exercise the optional view callbacks.
            int setups = 0, poses = 0;
            MikuPlay.Setup = window => { ++setups; window.Width = 96; window.Height = 90; };
            MikuPlay.Pose = (seconds, direction, moving) => { ++poses; };
            MikuPlay.Apply(true, false, null);
            Check(setups == 1 && poses > 0 && !Window.Current.ShowActivated, "custom view initialized");
            int before = poses;
            Shell.ChangeScreen(true);
            Check(!Window.Current.IsVisible && poses == before, "custom view pauses in fullscreen");
            Shell.ChangeScreen(false);
            Check(setups == 1 && poses > before, "custom view resumes");
            MikuPlay.Stop();
            Check(!MikuPlay.Custom && MikuPlay.Pose == null, "custom view callbacks released");
            Console.WriteLine("Play OK: " + checks + " mock checks, auto-restore " + timer.ElapsedMilliseconds + " ms");
        }
    }
}
