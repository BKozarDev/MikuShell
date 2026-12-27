// Where the mouse is, for functions that wait for it at an edge of the screen: the hot corners and the hidden Dock. The position is read
// twenty times a second, and only while someone wants it; there is no mouse hook.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MacShell
{
    // UI thread only.
    static class Pointer
    {
        static Action<POINT> moved; static Delegate[] listeners; static Timer timer;
        public static event Action<POINT> Moved
        {
            add
            {
                if (value == null) return;
                moved += value; listeners = moved.GetInvocationList();
                if (timer != null) return;
                // WM_TIMER uses the same UI thread without queuing a new WPF operation on each tick.
                timer = new Timer { Interval = 50 }; timer.Tick += Tick; timer.Start();
            }
            remove
            {
                moved -= value; listeners = moved == null ? null : moved.GetInvocationList();
                if (listeners == null && timer != null) { timer.Dispose(); timer = null; }
            }
        }
        static void Tick(object sender, EventArgs args)
        {
            POINT p; if (listeners == null || !Native.GetCursorPos(out p)) return; // refused on the lock screen
            foreach (Action<POINT> a in listeners) try { a(p); } catch (Exception e) { Log.Error("pointer", e); }
        }
    }

    // Hot corners: the mouse rests in a corner of a monitor for a moment, and the chosen action runs.
    public class HotCornersModule : IModule
    {
        const int Dwell = 120;
        class Spot { public MonitorInfo Monitor; public int X, Y, N; }
        List<Spot> spots = new List<Spot>(); Spot inside; int since; bool done = true; // done: also at the start, the mouse has to come first
        static readonly int[] Buttons = { 1, 2, 4 };

        bool wanted;
        public void Start() { Shell.DisplaysChanged += Find; Features.Changed += Look; Find(); Look(); }
        public void Stop() { Watch(false); Features.Changed -= Look; Shell.DisplaysChanged -= Find; }
        void Look() { Watch(Features.Config.Corners.Any(c => c != "none")); }
        void Watch(bool on) { if (on == wanted) return; wanted = on; if (on) { done = true; Pointer.Moved += OnMove; } else Pointer.Moved -= OnMove; }

        // Only corners where the mouse really stops: none next to another monitor, there it would fire in passing.
        void Find() { spots = Real(MonitorInfo.All()); inside = null; done = true; }
        static List<Spot> Real(List<MonitorInfo> all)
        {
            var l = new List<Spot>(); Func<int, int, bool> screen = (x, y) => all.Any(m => x >= m.Bounds.Left && x < m.Bounds.Right && y >= m.Bounds.Top && y < m.Bounds.Bottom);
            foreach (var m in all)
                for (int n = 0; n < 4; n++)
                {
                    bool right = n % 2 == 1, low = n > 1; int x = right ? m.Bounds.Right - 1 : m.Bounds.Left, y = low ? m.Bounds.Bottom - 1 : m.Bounds.Top;
                    if (!screen(x + (right ? 1 : -1), y) && !screen(x, y + (low ? 1 : -1))) l.Add(new Spot { Monitor = m, X = x, Y = y, N = n });
                }
            return l;
        }
        internal static string Describe() { return string.Join(";", Real(MonitorInfo.All()).Select(s => s.N + "@" + s.X + "," + s.Y)); } // for the tests

        void OnMove(POINT p)
        {
            Spot at = null; foreach (var s in spots) if (Math.Abs(p.X - s.X) <= 1 && Math.Abs(p.Y - s.Y) <= 1) at = s;
            if (at == null) { inside = null; done = false; return; }
            if (done) return; if (at != inside) { inside = at; since = Environment.TickCount; return; }
            if (unchecked(Environment.TickCount - since) < Dwell) return;
            done = true; // once for each visit, also when nothing comes of it
            if (Shell.IsFullscreen(at.Monitor) || Buttons.Any(k => (DockNative.GetAsyncKeyState(k) & 0x8000) != 0)) return;
            Do(Features.Config.Corners[at.N], at.Monitor);
        }
        // With our own function switched off, what Windows has for it.
        internal static void Do(string act, MonitorInfo m)
        {
            if (act == "none") return; if (act != "lock") Shell.Claim(); MenuBarModule.Dismiss();
            switch (act)
            {
                case "mission": if (Features.Active("mission")) MissionModule.Toggle(); else MenuBarModule.WinKey(0x09); break;
                case "app":
                    if (!Features.Active("mission")) { MenuBarModule.WinKey(0x09); break; }
                    if (MissionModule.IsOpen) { MissionModule.Toggle(); break; }
                    var all = Shell.Windows(); var f = all.FirstOrDefault(w => w.Handle == Shell.Foreground); if (f == null) { MissionModule.Toggle(); break; }
                    MissionModule.Toggle(new HashSet<IntPtr>(all.Where(w => f.Aumid != null || w.Aumid != null ? f.Aumid == w.Aumid : f.ExePath != null ? f.ExePath == w.ExePath : f.Pid == w.Pid).Select(w => w.Handle))); break;
                case "desktop": MenuBarModule.WinKey(0x44); break;
                case "notes": if (Features.Active("notes")) NotesModule.Toggle(m); else MenuBarModule.WinKey(0x4E); break;
                case "pad": if (Features.Active("start")) StartModule.Toggle(); else StartModule.Windows_(); break;
                case "spot": if (Features.Active("spot")) SpotlightModule.Toggle(); else MenuBarModule.WinKey(0x53); break;
                case "lock": LockWorkStation(); break;
            }
        }
        [DllImport("user32.dll")] static extern bool LockWorkStation();
    }
}
