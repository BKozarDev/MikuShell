// Two independent shortcuts for the Windows Snipping Tool. Resolve the monitor
// at key-down and leave all UI Automation calls off the shell's dispatcher.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacShell
{
    internal sealed class MonitorCapture : IModule
    {
        const int Id = 1;
        static int busy;
        readonly bool video;
        readonly Func<MonitorInfo, string> test;
        readonly SnippingTool tool = new SnippingTool();
        HwndSource sink, notice;
        DispatcherTimer timeout;
        bool registered;
        volatile int generation;

        internal MonitorCapture(bool video, Func<MonitorInfo, string> test = null)
        {
            this.video = video; this.test = test;
        }

        public void Start()
        {
            if (sink != null) return;
            char key = video ? 'Z' : 'X';
            sink = new HwndSource(new HwndSourceParameters("MacShellCapture" + key)
            {
                ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = 0, Height = 0 // HWND_MESSAGE
            });
            sink.AddHook(Receive);
            registered = MenuBarModule.Win.RegisterHotKey(sink.Handle, Id, 0x4000 | 8 | 4, key); // NOREPEAT, Win, Shift
            if (!registered)
            {
                Stop();
                throw new InvalidOperationException("Не удалось назначить Win+Shift+" + key + ". Проверьте, не занято ли сочетание.");
            }
        }

        public void Stop()
        {
            generation++;
            if (sink != null)
            {
                if (registered) MenuBarModule.Win.UnregisterHotKey(sink.Handle, Id);
                registered = false;
                sink.RemoveHook(Receive);
                sink.Dispose();
                sink = null;
            }
            HideNotice();
        }

        IntPtr Receive(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message != 0x312 || w != new IntPtr(Id) || !registered) return IntPtr.Zero;
            handled = true;
            if (Interlocked.CompareExchange(ref busy, 1, 0) == 0) Run();
            return IntPtr.Zero;
        }

        async void Run()
        {
            int serial = generation;
            var foreground = Native.GetForegroundWindow();
            MonitorInfo monitor = null;
            string message = null;
            try
            {
                HideNotice();
                monitor = Target(Features.Active("captureWindow"));
                if (monitor == null) return;
                message = await Task.Run(() => test != null ? test(monitor) :
                    tool.Execute(video, monitor, foreground, () => serial != generation));
            }
            catch (Exception e) { Log.Error("snipping tool", e); message = "Не удалось управлять «Ножницами». Попробуйте ещё раз."; }
            finally { Interlocked.Exchange(ref busy, 0); }
            if (serial == generation && monitor != null && message != null)
                try { Notify(monitor, message); }
                catch (Exception e) { HideNotice(); Log.Error("capture notice", e); }
        }

        static MonitorInfo Target(bool byWindow)
        {
            POINT p;
            bool cursor = Native.GetCursorPos(out p);
            IntPtr m = IntPtr.Zero;
            if (byWindow)
            {
                var h = Native.GetForegroundWindow();
                if (h != IntPtr.Zero && Native.IsWindowVisible(h) && !Native.IsIconic(h))
                {
                    string c = Native.Class(h);
                    if (c != "Progman" && c != "WorkerW") m = Native.MonitorFromWindow(h, 0);
                }
            }
            return Select(MonitorInfo.All(), cursor ? (POINT?)p : null, m);
        }

        internal static MonitorInfo Select(List<MonitorInfo> monitors, POINT? cursor, IntPtr windowMonitor)
        {
            if (windowMonitor != IntPtr.Zero)
            {
                var found = monitors.Find(m => m.Handle == windowMonitor);
                if (found != null) return found;
            }
            if (cursor.HasValue)
            {
                var p = cursor.Value;
                foreach (var m in monitors)
                {
                    var b = m.Bounds;
                    if (p.X >= b.Left && p.X < b.Right && p.Y >= b.Top && p.Y < b.Bottom) return m;
                }
            }
            return monitors.Find(m => m.Primary) ?? monitors.FirstOrDefault();
        }

        void Notify(MonitorInfo m, string message)
        {
            var text = new TextBlock
            {
                Text = message,
                FontFamily = Theme.Font, FontWeight = FontWeights.Medium, FontSize = 14, Foreground = Theme.Text,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
            };
            var card = new Border
            {
                Background = Theme.Menu, BorderBrush = Theme.Rim, BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 8, 16, 8), CornerRadius = new CornerRadius(Theme.CardRadius), Child = text
            };
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            int w = (int)Math.Ceiling(card.DesiredSize.Width * m.Scale), h = (int)Math.Ceiling(card.DesiredSize.Height * m.Scale);
            int x = m.Bounds.Left + (m.Bounds.Width - w) / 2, y = m.Bounds.Top + (int)Math.Round(102 * m.Scale);
            notice = new HwndSource(new HwndSourceParameters("MacShellCaptureNotice")
            {
                PositionX = x, PositionY = y, Width = w, Height = h, UsesPerPixelOpacity = true,
                WindowStyle = unchecked((int)0x80000000),
                ExtendedWindowStyle = (int)(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT)
            });
            notice.CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
            double k = m.Scale / notice.CompositionTarget.TransformToDevice.M11;
            if (Math.Abs(k - 1) > 0.001) card.LayoutTransform = new ScaleTransform(k, k);
            notice.RootVisual = card;
            Motion.Menu.Play(text);
            Native.SetWindowPos(notice.Handle, Native.HWND_TOPMOST, x, y, w, h, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            timeout = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2900) };
            timeout.Tick += delegate { HideNotice(); };
            timeout.Start();
        }

        void HideNotice()
        {
            if (timeout != null) { timeout.Stop(); timeout = null; }
            if (notice != null) { notice.Dispose(); notice = null; }
        }
    }
}
