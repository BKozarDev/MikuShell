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
    // The default note is click-through. A manually imported sprite can supply its own view.
    internal static class MikuPlay
    {
        static readonly Stopwatch Time = Stopwatch.StartNew();
        static readonly Random Random = new Random();
        static DispatcherTimer pulse;
        static Window overlay;
        static Note note;
        internal static Action<Window> Setup { get; set; }
        internal static Action<double,int,bool> Pose { get; set; }
        internal static bool Custom { get { return Setup != null; } }
        static MonitorInfo screen;
        static Action<string> notify;
        static bool walking, playful, full;
        static double previous, x = -1, nextRest, restUntil, nextAttempt;
        static int direction = 1;
        static double Now { get { return Time.Elapsed.TotalSeconds; } }

        internal static void Apply(bool walk, bool prank, Action<string> announce)
        {
            if (!walk) { Stop(); return; }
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
                nextRest = Now + 8;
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
            note = null;
            screen = null;
            Setup = null; Pose = null;
        }

        static void Refresh()
        {
            if (pulse == null) return;
            var monitors = MonitorInfo.All();
            screen = monitors.FirstOrDefault(m => m.Primary) ?? monitors.FirstOrDefault();
            full = screen == null || monitors.Any(Shell.IsFullscreen);
            if (full) Undo();
            if (!walking || full)
            {
                if (overlay != null && overlay.IsVisible) overlay.Hide();
                pulse.Interval = TimeSpan.FromMilliseconds(500);
                return;
            }
            pulse.Interval = TimeSpan.FromMilliseconds(40);
            if (overlay == null)
            {
                note = new Note();
                overlay = new Window {
                    Title = "MikuShell ♪", WindowStyle = WindowStyle.None, AllowsTransparency = true,
                    Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
                    Focusable = false, IsHitTestVisible = false, ShowActivated = false, Topmost = true,
                    Width = 54, Height = 58, ShowInTaskbar = false, Content = note,
                    WindowStartupLocation = WindowStartupLocation.Manual
                };
                if (Custom) Setup(overlay);
                overlay.SourceInitialized += delegate { Native.MakeOverlay(new WindowInteropHelper(overlay).Handle, !Custom); };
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
            if (!playful || Log.Test) return;
            if (CanUndo)
            {
                if (!Idle()) Undo(); // Return the window as soon as input resumes.
                return;
            }
            if (now < nextAttempt) return;
            nextAttempt = now + 25;
            try
            {
                if (!Idle() || notify == null || MonitorInfo.All().Any(Shell.IsFullscreen)) return;
                IntPtr target = Candidate();
                if (target == IntPtr.Zero || !Idle() || !Begin(target)) return;
                nextAttempt = now + Random.Next(360, 661);
                notify("Свернула одно окно. Верну через три секунды. Нажми здесь, чтобы вернуть сразу.");
            }
            catch (Exception e) { Undo(); Log.Error("note", e); }
        }

        static void Walk(double now, double dt)
        {
            double scale = screen.Scale;
            var area = screen.Work;
            double width = overlay.Width, height = overlay.Height;
            double end = Math.Max(0, area.Width / scale - width);
            if (x < 0) x = end * .23;
            if (now >= nextRest)
            {
                restUntil = now + 1.2 + Random.NextDouble() * 2;
                nextRest = restUntil + Random.Next(7, 16);
                if (Random.Next(3) == 0) direction *= -1;
            }
            bool moving = now >= restUntil;
            if (moving) x += direction * 37 * dt;
            if (x <= 0 || x >= end) { x = Math.Max(0, Math.Min(end, x)); direction = x <= 0 ? 1 : -1; }
            if (Pose != null) Pose(now,direction,moving);
            else note.Pose(now, direction, moving);
            var h = new WindowInteropHelper(overlay).EnsureHandle();
            Native.SetWindowPos(h, IntPtr.Zero, area.Left + (int)Math.Round(x * scale),
                area.Bottom - (int)Math.Round((height + 3) * scale), (int)Math.Round(width * scale), (int)Math.Round(height * scale),
                Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
        }

        sealed class Note : FrameworkElement
        {
            static readonly Brush Ink = ColorBrush(11, 44, 59), Pink = ColorBrush(255, 111, 151);
            static readonly Pen Outline = Line(Ink, 2.3), Legs = Line(Ink, 3.3), Shoe = Line(Pink, 3.8);
            static readonly Geometry Flag = Geometry.Parse("M31 32 L31 6 Q32 3 35 5 C37 11 50 10 45 24 Q42 17 36 17 L36 35 Z");
            static readonly Brush Body = new LinearGradientBrush(Color.FromRgb(146, 255, 226), Color.FromRgb(25, 197, 193), 75);
            static readonly Brush Shadow = new SolidColorBrush(Color.FromArgb(59, 8, 31, 50));
            double t;
            int facing;
            bool moving;
            static Brush ColorBrush(byte r, byte g, byte b) { return new SolidColorBrush(Color.FromRgb(r, g, b)); }
            static Pen Line(Brush b, double width)
            {
                return new Pen(b, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            }
            internal void Pose(double seconds, int direction, bool walk)
            {
                t = seconds; facing = direction; moving = walk; InvalidateVisual();
            }
            protected override void OnRender(DrawingContext dc)
            {
                double phase = t * 10, stride = moving ? Math.Sin(phase) : 0;
                double hop = moving ? 2.5 * Math.Abs(stride) : .6 * Math.Sin(t * 3);
                dc.DrawEllipse(Shadow, null, new Point(24, 54), 15 - hop, 2.1);
                if (facing < 0) dc.PushTransform(new ScaleTransform(-1, 1, 27, 0));
                for (int i = -1; i <= 1; i += 2)
                {
                    double heel = 23 + i * (5 + 4.5 * stride);
                    double y = 52 - (moving ? Math.Max(0, i * Math.Cos(phase)) * 4.5 : 0);
                    dc.DrawLine(Legs, new Point(23 + i * 5, 39 - hop), new Point(heel, y));
                    dc.DrawLine(Outline, new Point(heel - 1, y + 1), new Point(heel + 5, y + 1));
                    dc.DrawLine(Shoe, new Point(heel, y), new Point(heel + 4, y));
                }
                dc.PushTransform(new TranslateTransform(0, -hop));
                dc.DrawGeometry(Body, Outline, Flag);
                dc.DrawEllipse(Body, Outline, new Point(23, 33.5), 14.5, 11.5);
                double eye = t % 4.7 < .13 ? .55 : 2.9;
                dc.DrawEllipse(Ink, null, new Point(21, 33), 1.55, eye);
                dc.DrawEllipse(Ink, null, new Point(30, 33), 1.55, eye);
                dc.DrawEllipse(Pink, null, new Point(15.8, 36), 2.4, 1.55);
                dc.DrawEllipse(Pink, null, new Point(34, 36), 1.8, 1.4);
                dc.DrawEllipse(Brushes.White, null, new Point(17, 27), 2.6, 1.2);
                dc.Pop();
                if (facing < 0) dc.Pop();
            }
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
