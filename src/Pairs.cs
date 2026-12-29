// Two windows that were put side by side stay a pair: after another program has covered them, one click in the Dock brings both back.
// As the snap groups of Windows, whose own have no way in for other programs. The pair is found by the places of the windows, and
// forgotten when one of them is closed or put somewhere else.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace MacShell
{
    class WindowPair { public IntPtr A, B; public RECT AtA, AtB; public int Moved; public IntPtr Other(IntPtr h) { return h == A ? B : A; } public bool Has(IntPtr h) { return h == A || h == B; } } // A: left or above; AtA, AtB: what is visible of them

    static class Pairs
    {
        static readonly List<WindowPair> all = new List<WindowPair>(); static DispatcherTimer timer; const int Most = 12, Slack = 12;
        internal static Func<int, Dictionary<IntPtr, List<IntPtr>>> Source = Shell.TopTwo; // tests show only their own windows
        public static void Start() { if (timer != null) return; Shell.DisplaysChanged += all.Clear; timer = new DispatcherTimer(TimeSpan.FromMilliseconds(1200), DispatcherPriority.Background, delegate { if (!Features.Active("peek")) { all.Clear(); return; } try { Look(); } catch (Exception e) { Log.Error("pairs", e); } }, Dispatcher.CurrentDispatcher); timer.Start(); }
        public static void Stop() { if (timer == null) return; timer.Stop(); timer = null; Shell.DisplaysChanged -= all.Clear; all.Clear(); }
        public static WindowPair Of(IntPtr h) { return all.LastOrDefault(p => p.Has(h) && Native.IsWindow(p.Other(h))); } // the latest

        internal static void Look()
        {
            all.RemoveAll(p => !Native.IsWindow(p.A) || !Native.IsWindow(p.B) || Left(p));
            var mons = MonitorInfo.All();
            foreach (var s in Source(mons.Count))
            {
                var mon = mons.FirstOrDefault(m => m.Handle == s.Key); if (mon == null || s.Value.Count < 2) continue; IntPtr a = s.Value[0], b = s.Value[1]; if (IsZoomed(a) || IsZoomed(b)) continue;
                RECT ra, rb; if (!Shown(a, out ra) || !Shown(b, out rb)) continue; int way = Beside(ra, rb, mon.Work, mon.Scale); if (way == 0) continue; if (way < 0) { var h = a; a = b; b = h; var r = ra; ra = rb; rb = r; }
                var had = all.FirstOrDefault(p => p.Has(a) && p.Has(b)); if (had != null) { if (all[all.Count - 1] != had) { all.Remove(had); all.Add(had); } continue; }
                all.Add(new WindowPair { A = a, B = b, AtA = ra, AtB = rb }); if (all.Count > Most) all.RemoveAt(0);
            }
        }
        // A window on its way up or down is for a moment somewhere else, so it has to be seen there twice.
        static bool Left(WindowPair p) { bool away = Away(p.A, p.AtA) || Away(p.B, p.AtB); p.Moved = away ? p.Moved + 1 : 0; return p.Moved > 1; }
        static bool Away(IntPtr h, RECT at) { RECT r; if (Native.IsIconic(h) || IsZoomed(h) || Shell.Cloaked(h) || !Shown(h, out r)) return false; return Math.Abs(r.Left - at.Left) > Slack || Math.Abs(r.Top - at.Top) > Slack || Math.Abs(r.Right - at.Right) > Slack || Math.Abs(r.Bottom - at.Bottom) > Slack; }
        internal static bool Shown(IntPtr h, out RECT r) { return Bounds(h, 9, out r, 16) == 0 && r.Right > r.Left && r.Bottom > r.Top; } // without the invisible border
        // 1: b is to the right of a or below it, -1: the other way round, 0: they only happen to be there.
        internal static int Beside(RECT a, RECT b, RECT work, double scale)
        {
            int gap = (int)(40 * scale), w = work.Right - work.Left, h = work.Bottom - work.Top; if (w <= 0 || h <= 0) return 0;
            if (Math.Abs(a.Top - b.Top) <= gap && Math.Abs(a.Bottom - b.Bottom) <= gap && a.Bottom - a.Top >= h * 0.8 && a.Right - a.Left + b.Right - b.Left >= w * 0.8) { if (Math.Abs(b.Left - a.Right) <= gap) return 1; if (Math.Abs(a.Left - b.Right) <= gap) return -1; }
            if (Math.Abs(a.Left - b.Left) <= gap && Math.Abs(a.Right - b.Right) <= gap && a.Right - a.Left >= w * 0.8 && a.Bottom - a.Top + b.Bottom - b.Top >= h * 0.8) { if (Math.Abs(b.Top - a.Bottom) <= gap) return 1; if (Math.Abs(a.Top - b.Bottom) <= gap) return -1; }
            return 0;
        }
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int Bounds(IntPtr h, int a, out RECT r, int size);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        // Enlarged meanwhile, or back at the size it had before the pair: to its place in the pair. Everything else is still there.
        public static void Settle(WindowPair p) { Settle(p.A, p.AtA); Settle(p.B, p.AtB); }
        static void Settle(IntPtr h, RECT at)
        {
            if (Native.IsIconic(h)) return; if (IsZoomed(h)) Native.ShowWindow(h, 4); else if (!Away(h, at)) return; RECT all, seen; if (!Native.GetWindowRect(h, out all) || !Shown(h, out seen)) return; // SW_SHOWNOACTIVATE
            int l = at.Left - (seen.Left - all.Left), t = at.Top - (seen.Top - all.Top); Native.SetWindowPos(h, IntPtr.Zero, l, t, at.Right - at.Left + (all.Right - all.Left) - (seen.Right - seen.Left), at.Bottom - at.Top + (all.Bottom - all.Top) - (seen.Bottom - seen.Top), Native.SWP_NOACTIVATE | 4 | 0x4000); // NOZORDER, ASYNCWINDOWPOS
        }
    }
}
