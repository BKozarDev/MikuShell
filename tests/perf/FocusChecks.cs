#if CURRENT
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace MacShell
{
    static partial class Perf
    {
        // Opt-in only. A second process acts as the island owner. No hooks, real
        // Telegram Web page, Discord connection or messages are needed.
        sealed class FocusProbe : IslandWindow
        {
            public FocusProbe(bool left) : base("MacShell flyout test", "Test", "test", 360, 460, 320, 400, left, new Border()) { }
            public int Visits;
            public bool Active { get { return Native.GetForegroundWindow() == hwnd; } }
            protected override string Folder { get { return Log.Dir; } }
            protected override void Opening() { }
            protected override void Opened() { }
            protected override void Closed() { }
            protected override void Fit() { }
            protected override void Focus() { Visits++; }
            protected override void Ended() { }
        }
        static Window FocusHost()
        {
            return new Window { Title = "MacShell focus test", WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize, Width = 220, Height = 150, Top = -24000, Left = -24000,
                ShowActivated = false, ShowInTaskbar = false, Content = new TextBox() };
        }
        static void FocusChecks()
        {
            var before = Native.GetForegroundWindow();
            var root = FocusHost();
            var h = new WindowInteropHelper(root).EnsureHandle();
            try
            {
                root.Show(); Shell.Claim(); Native.SetForegroundWindow(h); Pump(60);
                Check(Native.GetForegroundWindow() == h, "test host could not take focus");
                var info = new ProcessStartInfo(typeof(Perf).Assembly.Location, "focus-probe")
                {
                    CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var child = Process.Start(info))
                {
                    var time = Stopwatch.StartNew();
                    while (!child.HasExited && time.ElapsedMilliseconds < 15000) Pump(25);
                    Check(child.HasExited, "flyout check timed out");
                    Console.Write(child.StandardOutput.ReadToEnd());
                    Check(child.ExitCode == 0, child.StandardError.ReadToEnd());
                }
                Check(Native.GetForegroundWindow() == h, "test did not restore host");
            }
            finally
            {
                if (Native.GetForegroundWindow() == h && Native.IsWindowVisible(before) && !Native.IsIconic(before))
                    Native.SetForegroundWindow(before);
                root.Close();
            }
        }

        static void ProbeFocus()
        {
            IntPtr source = Native.GetForegroundWindow();
            Check(Native.Text(source) == "MacShell focus test", "expected test host");
            var b = new RECT { Left = -25000, Right = -23000, Top = -25000, Bottom = -23900 };
            var spot = new IslandSpot { Monitor = new MonitorInfo { Bounds = b, Work = b, Scale = 1, Device = "test" } };
            foreach (var left in new[] { true, false })
            using (var view = new FocusProbe(left))
            {
                for (int i = 0; i < 3; i++)
                {
                    Check(Native.GetForegroundWindow() == source, "focus moved away");
                    view.Visits = 0;
                    view.Open(spot, true); Pump(i == 0 ? 270 : 65);
                    Check(view.Active && view.Visits > 0, "flyout did not receive focus");
                    int calls = view.Visits;
                    view.Close(); Pump(110);
                    Check(Native.GetForegroundWindow() == source, "focus was not returned on close");
                    Check(calls == 1, "same input control was focused more than once");
                }
                var other = FocusHost();
                var next = new WindowInteropHelper(other).EnsureHandle();
                try
                {
                    other.Show();
                    view.Open(spot, true); Pump(65); Check(view.Active, "flyout did not activate");
                    Native.SetForegroundWindow(next); Pump(225);
                    Check(Native.GetForegroundWindow() == next, "flyout stole focus back");
                    view.Close(); Pump(90);
                    Check(Native.GetForegroundWindow() == next, "close changed another active window");
                }
                finally
                {
                    if (Native.GetForegroundWindow() == next) Native.SetForegroundWindow(source);
                    other.Close();
                }
                Console.WriteLine((left ? "Left" : "Right") + " flyout: three reopenings, single focus, explicit switch preserved");
            }
        }
    }
}
#endif
