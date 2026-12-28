// A window must not have its title under the menu bar: then it can be neither moved nor closed. It happens when a program opens at a place it
// remembered from before the bar, or chooses one itself. Such a window is moved down, and made lower if it is too high and may be sized.
// Full-screen programs, which take the whole monitor, are left alone, and so is a window that insists.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;

namespace MacShell
{
    class Under
    {
        class Try { public int Count, At; public bool Over; }       // Over: the window insists
        readonly Dictionary<IntPtr, Try> tries = new Dictionary<IntPtr, Try>(); readonly DispatcherTimer soon; readonly Native.WinEventProc proc; IntPtr moved, place, watched; readonly Func<string, int> bar; // the lower edge of the bar on a monitor, 0: no bar there now
        public Under(Func<string, int> bar)
        {
            this.bar = bar; proc = OnEvent; soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; soon.Tick += delegate { soon.Stop(); Look(); };
            moved = Native.SetWinEventHook(0x000B, 0x000B, IntPtr.Zero, proc, 0, 0, 2); // the user has let go of a window
            Shell.WindowsChanged += Soon; Shell.ForegroundChanged += Watch; Shell.FullscreenChanged += Watch; Watch();
        }
        public void Stop() { soon.Stop(); Shell.WindowsChanged -= Soon; Shell.ForegroundChanged -= Watch; Shell.FullscreenChanged -= Watch; if (moved != IntPtr.Zero) Native.UnhookWinEvent(moved); Unhook(); }
        void Unhook() { if (place != IntPtr.Zero) Native.UnhookWinEvent(place); place = watched = IntPtr.Zero; }
        // Only the thread of the active window is listened to for moves.
        void Watch()
        {
            Soon(); IntPtr h = Shell.Foreground, on = Native.MonitorFromWindow(h, 2); if (MonitorInfo.All().Any(m => m.Handle == on && Shell.IsFullscreen(m))) { Unhook(); return; } if (h == watched) return; Unhook(); uint pid, tid = Native.GetWindowThreadProcessId(h, out pid); if (tid == 0) return;
            watched = h; place = Native.SetWinEventHook(0x800B, 0x800B, IntPtr.Zero, proc, pid, tid, 2);
        }
        void OnEvent(IntPtr k, uint e, IntPtr h, int obj, int child, uint thread, uint time) { if (e == 0x000B) tries.Remove(h); if (e == 0x000B || (h == watched && obj == 0 && child == 0)) Soon(); }
        void Soon() { if (!soon.IsEnabled) soon.Start(); }

        void Look()
        {
            if ((MenuBarModule.Win.GetAsyncKeyState(1) & 0x8000) != 0) { soon.Start(); return; } // being dragged
            var all = MonitorInfo.All(); foreach (var h in tries.Keys.Where(h => !Native.IsWindow(h)).ToList()) tries.Remove(h);
            Native.EnumWindows(delegate (IntPtr h, IntPtr l) { Check(h, all); return true; }, IntPtr.Zero);
        }
        // A mode switch can briefly put a caption around an already full-size
        // game client. A queued SetWindowPos would outlive this temporary frame.
        internal static bool FullSizeClient(RECT window, RECT client, RECT screen)
        {
            return client.Width == screen.Width && client.Height == screen.Height &&
                Math.Abs(window.Left - screen.Left) <= 2 && Math.Abs(window.Top - screen.Top) <= 2;
        }
        void Check(IntPtr h, List<MonitorInfo> all)
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Shell.Cloaked(h)) return; RECT f, r; if (GapsNative.DwmGetWindowAttribute(h, 9, out f, 16) != 0 || !Native.GetWindowRect(h, out r)) return;
            IntPtr mon = Native.MonitorFromWindow(h, 2); var m = all.FirstOrDefault(x => x.Handle == mon); if (m == null) return; int low = bar(m.Device); if (low == 0 || f.Top >= low || f.Width < 120 || f.Height < 60) return;
            if (f.Left <= m.Bounds.Left + 2 && f.Top <= m.Bounds.Top + 2 && f.Right >= m.Bounds.Right - 2 && f.Bottom >= m.Bounds.Bottom - 2 && !GapsNative.IsZoomed(h)) return; // full screen
            if (f.Top < m.Bounds.Top - 40 || !Real(h)) return;       // kept outside the screen on purpose; or a part of a program and not a window
            bool sized = (Native.GetWindowLongPtr(h, -16).ToInt64() & 0x40000) != 0, zoomed = GapsNative.IsZoomed(h);
            if (zoomed && sized) return; // Gaps.cs and Windows look after these
            RECT client;
            if (!sized && !zoomed && MissionNative.GetClientRect(h, out client) && FullSizeClient(r, client, m.Bounds)) return;
            Try t; int now = Environment.TickCount; if (!tries.TryGetValue(h, out t)) tries[h] = t = new Try(); if (t.Over) return; if (unchecked(now - t.At) > 3000) t.Count = 0; if (t.Count >= 3) { t.Over = true; return; } t.Count++; t.At = now;
            RECT w = m.Work;
            int top = Math.Max(low, w.Top), room = w.Bottom - top, down = top - f.Top, high = r.Height; if ((sized || zoomed) && f.Height > room) high -= f.Height - room; // the work area may be behind for a moment; // borders that cannot be seen stay as they are
            Native.SetWindowPos(h, IntPtr.Zero, r.Left, r.Top + down, r.Width, high, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | (high == r.Height ? Native.SWP_NOSIZE : 0) | 0x4000); // asynchronous: a hung program does not stop us
        }
        // A window with a place in the taskbar, or a dialog of one that has a title bar.
        static bool Real(IntPtr h)
        {
            long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64(), st = Native.GetWindowLongPtr(h, -16).ToInt64(); if ((ex & (Native.WS_EX_TOOLWINDOW | Native.WS_EX_TRANSPARENT)) != 0 && (ex & Native.WS_EX_APPWINDOW) == 0) return false;
            uint pid; Native.GetWindowThreadProcessId(h, out pid); if (pid == GapsNative.GetCurrentProcessId()) return false; string c = Native.Class(h); if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "XamlExplorerHostIslandWindow" || c == "Windows.UI.Core.CoreWindow") return false;
            bool caption = (st & 0xC00000) == 0xC00000; if (caption) return true; if ((st & 0x60000) == 0) return false; /* neither a sizing border nor a minimise button: a game in a window without a frame */ return Native.GetWindow(h, 4) == IntPtr.Zero && (ex & Native.WS_EX_NOACTIVATE) == 0 && Native.Text(h).Length > 0;
        }
    }
}
