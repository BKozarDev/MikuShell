using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacShell
{
    // Never start a walking overlay without an imported animation.
    internal static class MikuPlay
    {
        static readonly Stopwatch Time = Stopwatch.StartNew();
        static readonly Random Random = new Random();
        static DispatcherTimer pulse;
        static Window overlay;
        internal static MikuMotion Motion = new MikuMotion();
        internal static RECT Bounds;
        internal static bool Paused;
        static double inspect;
        internal static Action<Window> Setup { get; set; }
        internal static Action<double,int,bool> Pose { get; set; }
        internal static bool Custom { get { return Setup != null; } }
        static MonitorInfo screen;
        static Action<string> notify;
        static bool walking, playful, full;
        static double previous, nextAttempt;
        static double Now { get { return Time.Elapsed.TotalSeconds; } }

        internal static void Apply(bool walk, bool prank, Action<string> announce)
        {
            if (!walk || Setup==null || Pose==null) { Stop(); return; }
            notify = announce;
            walking = walk;
            if (!prank) Undo();
            if (prank && !playful) nextAttempt = Now + Random.Next(300, 481);
            playful = prank;
            if (pulse == null)
            {
                pulse = new DispatcherTimer(DispatcherPriority.Background);
                pulse.Tick += Tick;
                Shell.FullscreenChanged += Refresh;
                Shell.DisplaysChanged += Refresh;
                previous = Now;
            }
            Refresh();
            pulse.Start();
        }

        internal static void Stop()
        {
            Undo();
            walking = playful = false;
            notify = null;
            if (pulse != null)
            {
                pulse.Stop();
                pulse.Tick -= Tick;
                pulse = null;
                Shell.FullscreenChanged -= Refresh;
                Shell.DisplaysChanged -= Refresh;
            }
            if (overlay != null) overlay.Close();
            overlay = null;
            Motion = new MikuMotion(); Bounds=default(RECT); Paused=false;
            screen = null;
            Setup = null; Pose = null;
        }

        static void Refresh()
        {
            if (pulse == null) return;
            var monitors = MonitorInfo.All();
            screen = monitors.FirstOrDefault(m => m.Primary) ?? monitors.FirstOrDefault();
            full = screen == null || monitors.Any(Shell.IsFullscreen);
            if (full) { Undo(); Motion.Release(); }
            if (!walking || full)
            {
                if (overlay != null && overlay.IsVisible) overlay.Hide();
                pulse.Interval = TimeSpan.FromMilliseconds(500);
                return;
            }
            pulse.Interval = TimeSpan.FromMilliseconds(40);
            if (overlay == null)
            {

                overlay = new Window {
                    Title = "MikuShell", WindowStyle = WindowStyle.None, AllowsTransparency = true,
                    Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
                    Focusable = false, IsHitTestVisible = true, ShowActivated = false, Topmost = true,
                    Width = 102, Height = 102, ShowInTaskbar = false,
                    WindowStartupLocation = WindowStartupLocation.Manual
                };
                Setup(overlay);
                overlay.SourceInitialized += delegate { Native.MakeOverlay(new WindowInteropHelper(overlay).Handle, false); };
            }
            Walk(Now, 0);
            if (!overlay.IsVisible) overlay.Show();
        }

        static void Tick(object sender, EventArgs args)
        {
            double now = Now, dt = Math.Min(.1, now - previous);
            previous = now;
            if (full) return;
            if (walking) Walk(now, dt);
            if (!playful || Log.Test || Motion.Held) return;
            if (CanUndo)
            {
                if (!Idle()) Undo(); // Return the window as soon as input resumes.
                return;
            }
            if (Paused || now < nextAttempt) return;
            nextAttempt = now + 25;
            try
            {
                if (!Idle() || notify == null || MonitorInfo.All().Any(Shell.IsFullscreen)) return;
                IntPtr target = Candidate();
                if (target == IntPtr.Zero || !Idle() || !Begin(target)) return;
                nextAttempt = now + Random.Next(360, 661);
                notify("Свернула одно окно. Верну через три секунды. Нажми здесь, чтобы вернуть сразу.");
            }
            catch (Exception e) { Undo(); Log.Error("play", e); }
        }

        internal static void Pointer(int x, int y, bool begin)
        {
            if (screen==null || full) return;
            double a=(x-screen.Work.Left)/screen.Scale, b=(y-screen.Work.Top)/screen.Scale;
            if(begin) { Undo(); Motion.Pick(a,b); }
            else Motion.Drag(a,b);
        }

        static void Walk(double now, double dt)
        {
            double scale=screen.Scale;
            var area=screen.Work;
            double width=overlay.Width, height=overlay.Height;
            Motion.Bounds(area.Width/scale-width,area.Height/scale-height-3);
            if (Motion.Detailed && now>=inspect && !Paused) {
                inspect=now+.085;
                IntPtr active=Native.GetForegroundWindow();
                RECT box=new RECT();
                bool valid=active!=IntPtr.Zero && Native.IsWindowVisible(active) && !Native.IsIconic(active) &&
                    Native.GetWindowRect(active,out box) && box.Width>=260 && box.Height>=180 &&
                    box.Top>area.Top && (box.Left>area.Left || box.Right<area.Right);
                Motion.Ledge(valid,(box.Left-area.Left)/scale-width*.82,(box.Right-area.Left)/scale-width*.18,
                    (box.Top-area.Top)/scale-height*.88,(box.Bottom-area.Top)/scale);
            }
            if(!Paused || Motion.Held) Motion.Step(dt);
            Pose(now,Motion.Facing,Motion.Moving && !Paused);
            int x=area.Left+(int)Math.Round(Motion.X*scale), y=area.Top+(int)Math.Round(Motion.Y*scale);
            int w=(int)Math.Round(width*scale), h=(int)Math.Round(height*scale);
            Bounds=new RECT {Left=x,Top=y,Right=x+w,Bottom=y+h};
            Native.SetWindowPos(new WindowInteropHelper(overlay).EnsureHandle(),IntPtr.Zero,x,y,w,h,
                Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LastInput { public uint Size, Tick; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT pt);

        static bool Idle()
        {
            var info = new LastInput { Size = 8 };
            if (!GetLastInputInfo(ref info)) return false;
            uint elapsed = unchecked((uint)Environment.TickCount - info.Tick);
            if (elapsed < 20000 || elapsed >= 120000) return false;
            // A long drag or held modifier can outlast the most recent input event.
            foreach (var key in new[] { 1, 2, 4, 16, 17, 18, 91, 92 })
                if ((DockNative.GetAsyncKeyState(key) & 0x8000) != 0) return false;
            return true;
        }

        static bool Allowed(string exe, string kind, long style, long extended)
        {
            const long required = 0x10CE0000; // WS_VISIBLE, CAPTION, SYSMENU, THICKFRAME, MINIMIZEBOX
            const long excluded = 0xE9000000; // popup, child, minimized, disabled or maximized
            const long special = 0x080800A9; // no-activate, layered, tool, transparent, topmost, dialog
            if ((style & required) != required || (style & excluded) != 0 || (extended & special) != 0) return false;
            switch (exe.ToLowerInvariant())
            {
                case "notepad.exe": return kind == "Notepad";
                case "mspaint.exe": return kind == "MSPaintApp" || kind == "MSPaintAppClass";
                case "notepad++.exe": return kind == "Notepad++";
                case "sublime_text.exe": return kind == "PX_WINDOW_CLASS";
                default: return false;
            }
        }

        static IntPtr Candidate()
        {
            var active = Native.GetForegroundWindow();
            uint activePid;
            if (active == IntPtr.Zero || Native.GetWindowThreadProcessId(active, out activePid) == 0) return IntPtr.Zero;
            IntPtr result = IntPtr.Zero;
            Native.EnumWindows(delegate(IntPtr h, IntPtr unused)
            {
                uint pid;
                if (h == active || !Native.IsWindowVisible(h) || !Native.IsWindowEnabled(h) || Native.IsIconic(h) ||
                    Native.GetWindow(h, 4) != IntPtr.Zero || Native.GetLastActivePopup(h) != h ||
                    Native.GetWindowThreadProcessId(h, out pid) == 0 || pid == activePid ||
                    Native.MonitorFromWindow(h, 0) != screen.Handle || Shell.Cloaked(h) || IsHungAppWindow(h)) return true;
                RECT r;
                if (!Native.GetWindowRect(h, out r) || r.Width < 240 || r.Height < 140 ||
                    (r.Width >= screen.Work.Width && r.Height >= screen.Work.Height)) return true;
                // A visible flag alone includes windows completely obscured by other programs.
                var point = new POINT { X = r.Left + r.Width / 2, Y = r.Top + 18 };
                if (Native.GetAncestor(WindowFromPoint(point), 2) != h) return true;
                string exe = Path.GetFileName(Native.ProcessPath(pid) ?? "");
                if (!Allowed(exe, Native.Class(h), Native.GetWindowLongPtr(h, -16).ToInt64(),
                    Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64())) return true;
                result = h;
                return false;
            }, IntPtr.Zero);
            return Native.GetForegroundWindow() == active ? result : IntPtr.Zero;
        }

        sealed class Pending
        {
            internal IntPtr Window;
            internal uint Pid, Thread;
            internal System.Threading.Timer Timer;
        }
        static readonly object Gate = new object();
        static Pending pending;
        internal static bool CanUndo { get { lock (Gate) return pending != null; } }

        static bool Begin(IntPtr h)
        {
            const int ShowMinNoActive = 7;
            lock (Gate)
            {
                if (pending != null || !walking || !playful || full || !Native.IsWindowVisible(h) || Native.IsIconic(h) ||
                    Native.GetForegroundWindow() == h) return false;
                var state = new Pending { Window = h };
                state.Thread = Native.GetWindowThreadProcessId(h, out state.Pid);
                if (state.Thread == 0) return false;
                // Independent of the drawing timer. Even a busy UI thread must not delay restoration.
                state.Timer = new System.Threading.Timer(_ => Return(state), null, 3000, -1);
                pending = state;
                if (Native.ShowWindowAsync(h, ShowMinNoActive)) return true;
                pending = null;
                state.Timer.Dispose();
                return false;
            }
        }

        static void Return(Pending state)
        {
            lock (Gate)
            {
                if (state == null || state != pending) return;
                state.Timer.Dispose();
                pending = null;
                uint pid;
                if (Native.GetWindowThreadProcessId(state.Window, out pid) != state.Thread || pid != state.Pid ||
                    !Native.IsWindowVisible(state.Window)) return;
                // Undo can run before the target consumes the asynchronous minimize.
                // Queue the inverse on that same window without taking foreground focus.
                Native.ShowWindowAsync(state.Window, Native.SW_SHOWNOACTIVATE);
            }
        }

        internal static void Undo() { lock (Gate) Return(pending); }
    }
}
