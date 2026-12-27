// Launchpad: a grid of all programs over the blurred desktop, on the monitor with the pointer.
// From the bottom: Base (a live thumbnail of the desktop, nothing else in it), the blur (MissionGlass) and Stage, which takes the
// input. The pages are drawn once into compositor surfaces and moved by the compositor itself, so turning them stays smooth
// whatever this program is doing. The windows are kept, hidden, between two uses; the pages go after ten minutes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacShell
{
    public class LaunchpadModule : IModule
    {
        enum Phase { Closed, Opening, Open, Closing }
        const double OpenMs = Theme.OverviewIn, CloseMs = Theme.OverviewOut;

        static LaunchpadModule current;
        Phase now = Phase.Closed; bool stopped, launched, focused, down, dragging, caret, refresh; int opened, away, focusAt, page, selected = -1, hot = -1; IntPtr before; POINT cursor;
        volatile bool rendering, stalled; volatile int runs, beat, guards;
        PadStage stage; List<AppEntry> items = new List<AppEntry>(); string query = ""; int wheel, lastTurn, ticks;
        readonly Stopwatch clock = new Stopwatch(); double fade, fadeFrom; DispatcherTimer watch, prewarm, cool;
        Point pressAt; double dragFrom; readonly Queue<KeyValuePair<int, double>> trail = new Queue<KeyValuePair<int, double>>();

        // ---------------------------------------------------------------- for the other modules, UI thread only
        public static bool IsOpen { get { return current != null && (current.now == Phase.Opening || current.now == Phase.Open); } }
        public static void Toggle() { var m = current; if (m != null) m.Guard(m.ToggleNow); }
        // Something else is about to take the screen.
        public static void Dismiss() { var m = current; if (m != null) m.Guard(delegate { m.Close(false); }); }

        public void Start()
        {
            current = this; AppIndex.Acquire(); AppIndex.Changed += OnApps;
            watch = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(80) }; watch.Tick += delegate { Guard(Watch); };
            cool = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(10) }; cool.Tick += delegate { cool.Stop(); if (now == Phase.Closed && stage != null) stage.Cool(); };
            // The first use of the graphics device costs a few hundred ms; spend them now, not at the first click.
            prewarm = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(3) };
            prewarm.Tick += delegate { if (!AppIndex.Loaded) return; prewarm.Stop(); if (now == Phase.Closed) Guard(Prepare); };
            prewarm.Start();
            Shell.DisplaysChanged += Kill; Shell.FullscreenChanged += OnFullscreen;
        }
        public void Stop()
        {
            if (stopped) return; stopped = true; if (current == this) current = null;
            Shell.DisplaysChanged -= Kill; Shell.FullscreenChanged -= OnFullscreen; AppIndex.Changed -= OnApps;
            prewarm.Stop(); cool.Stop(); Kill(); watch.Stop();
            if (stage != null) try { stage.Dispose(); } catch (Exception e) { Log.Error("launchpad stop", e); } stage = null;
            if (!Features.Active("mission")) MissionGlass.Clear(); // otherwise the overview uses the same ones
            AppIndex.Release();
        }
        // Any error takes the grid off the screen at once.
        void Guard(Action a) { try { a(); } catch (Exception e) { Log.Error("launchpad", e); Kill(); } }

        // ---------------------------------------------------------------- open
        void ToggleNow()
        {
            if (now == Phase.Closed) Open();
            else if (now == Phase.Closing) { if (!launched) { Run(Phase.Opening); focusAt = Environment.TickCount; Native.SetForegroundWindow(stage.Handle); } } // changed their mind half way
            else if (unchecked(Environment.TickCount - opened) > MissionNative.GetDoubleClickTime()) Close(true); // the second half of a double click must not close it
        }
        static MonitorInfo Target()
        {
            var all = MonitorInfo.All().Where(m => !Shell.IsFullscreen(m)).ToList(); POINT p; Native.GetCursorPos(out p);
            return all.FirstOrDefault(m => p.X >= m.Bounds.Left && p.X < m.Bounds.Right && p.Y >= m.Bounds.Top && p.Y < m.Bounds.Bottom) ?? all.FirstOrDefault(m => m.Primary) ?? all.FirstOrDefault();
        }
        void Prepare() { var m = Target(); if (m == null) return; Setup(m); stage.Draw(0); cool.Stop(); cool.Start(); }
        void Setup(MonitorInfo m)
        {
            if (stage == null) stage = new PadStage(m.Bounds, Message);
            query = ""; items = AppIndex.All; page = 0; selected = hot = -1;
            stage.Use(m, new PadLayout(m, m.Bounds.Top, m.Bounds.Bottom)); Fill();
        }
        void Open()
        {
            if (MissionModule.IsOpen) MissionModule.Toggle(); SpotlightModule.Dismiss(); NotesModule.Dismiss();
            var m = Target(); if (m == null) return; var w = Stopwatch.StartNew(); cool.Stop();
            before = Native.GetForegroundWindow(); Native.GetCursorPos(out cursor); opened = Environment.TickCount;
            launched = focused = down = dragging = refresh = false; away = 0; fade = 0; wheel = 0;
            // Lift our bars above other topmost windows, keeping their order; the grid then goes right below them.
            var bars = Bars(); for (int i = bars.Count - 1; i >= 0; i--) Native.SetWindowPos(bars[i], Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            bars = Bars(); int top = m.Bounds.Top, bottom = m.Bounds.Bottom; Room(m, bars, ref top, ref bottom);
            if (stage == null) stage = new PadStage(m.Bounds, Message);
            query = ""; items = AppIndex.All; page = 0; selected = hot = -1; stage.Use(m, new PadLayout(m, top, bottom)); Fill(); stage.Draw(0);
            now = Phase.Opening; stage.Show(bars.Count > 0 ? bars[bars.Count - 1] : Native.HWND_TOPMOST);
            Sentry(); watch.Start(); Run(Phase.Opening); focusAt = Environment.TickCount; Native.SetForegroundWindow(stage.Handle); AppIndex.Refresh();
            LastOpen = w.Elapsed.TotalMilliseconds;
        }
        internal static double LastOpen;                            // for the tests
        // Our other visible topmost windows (Dock, top bars, their menus), topmost first.
        List<IntPtr> Bars()
        {
            var l = new List<IntPtr>(); uint me = (uint)MissionNative.GetCurrentProcessId();
            Native.EnumWindows(delegate (IntPtr h, IntPtr x)
            {
                uint pid; Native.GetWindowThreadProcessId(h, out pid);
                if (pid == me && Native.IsWindowVisible(h) && (Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64() & 8) != 0 && (stage == null || !stage.Owns(h)) && !Native.Text(h).StartsWith("MacShellMission")) l.Add(h);
                return true;
            }, IntPtr.Zero);
            return l;
        }
        // Between the top bar and the Dock, if they are on this monitor.
        static void Room(MonitorInfo m, List<IntPtr> own, ref int top, ref int bottom)
        {
            RECT r; IntPtr dock = DockModule.LowestWindow;
            foreach (var h in own)
            {
                bool d = h == dock; if ((!d && Native.Text(h) != "MacShellBar") || !Native.GetWindowRect(h, out r)) continue;
                if (r.Right <= m.Bounds.Left || r.Left >= m.Bounds.Right || r.Bottom <= m.Bounds.Top || r.Top >= m.Bounds.Bottom) continue;
                if (d) bottom = Math.Min(bottom, r.Top); else top = Math.Max(top, r.Bottom);
            }
        }

        // ---------------------------------------------------------------- what is shown
        int Pages { get { return Math.Max(1, (items.Count + stage.L.PerPage - 1) / stage.L.PerPage); } }
        void Fill()
        {
            page = Math.Min(page, Pages - 1); stage.SetItems(items, query, AppIndex.Loaded, AppIndex.Version);
            if (selected >= 0 && selected / stage.L.PerPage != page) Leave();
            stage.Turn(page, false); stage.Search(query, caret); stage.Dots(Pages, page); Mark();
        }
        void Mark() { stage.Select(selected, hot); }
        void SetQuery(string s)
        {
            if (s.Length > 100 || s == query) return; query = s; bool any = s.Trim().Length > 0;
            items = any ? AppIndex.Find(s, 1000) : AppIndex.All; page = 0; selected = any && items.Count > 0 ? 0 : -1; hot = -1; caret = true; ticks = 0; Fill(); stage.Draw(0);
        }
        void OnApps()
        {
            if (now != Phase.Opening && now != Phase.Open) return;
            if (down) { refresh = true; return; } // keep the page under the finger until release
            refresh = false;
            Guard(delegate
            {
                var sel = selected >= 0 && selected < items.Count ? items[selected] : null;
                items = query.Trim().Length > 0 ? AppIndex.Find(query, 1000) : AppIndex.All; selected = sel == null ? -1 : items.IndexOf(sel); hot = -1;
                Fill(); stage.Draw(page);
            });
        }
        void Turn(int p) { p = Math.Max(0, Math.Min(Pages - 1, p)); stage.Draw(p); page = p; if (selected >= 0 && selected / stage.L.PerPage != page) Leave(); stage.Turn(p, true); stage.Dots(Pages, p); lastTurn = Environment.TickCount; }
        void Select(int i)
        {
            if (items.Count == 0) return; selected = Math.Max(0, Math.Min(items.Count - 1, i)); Mark();
            if (selected / stage.L.PerPage != page) Turn(selected / stage.L.PerPage);
        }

        // ---------------------------------------------------------------- animation
        void Run(Phase p) { now = p; fadeFrom = fade; clock.Restart(); stage.Appear(p == Phase.Opening, p == Phase.Opening ? OpenMs : CloseMs); Render(true); }
        // The blur and the thumbnail are not compositor animations of ours: a thread waits for each frame and lets the UI thread set them.
        void Render(bool on)
        {
            if (on == rendering) return; rendering = on; if (!on) return;
            var ui = Dispatcher.CurrentDispatcher; int run = ++runs;
            var t = new Thread(delegate ()
            {
                try
                {
                    while (rendering && run == runs)
                    {
                        if (MissionNative.DwmFlush() != 0) Thread.Sleep(8);
                        ui.Invoke(DispatcherPriority.Send, new Action(delegate { if (rendering && run == runs) Guard(Step); }));
                    }
                }
                catch (Exception e) { if (!ui.HasShutdownStarted) Log.Error("launchpad", e); }
            });
            t.IsBackground = true; t.Name = "Launchpad"; t.Start();
        }
        void Step()
        {
            double k = Math.Min(1, clock.Elapsed.TotalMilliseconds / (now == Phase.Opening ? OpenMs : CloseMs)), to = now == Phase.Opening ? 1 : 0;
            fade = fadeFrom + (to - fadeFrom) * Theme.EaseOut(k); stage.SetFade(fade); if (k >= 1) Finish();
        }
        void Finish() { Render(false); if (now == Phase.Opening) { now = Phase.Open; fade = 1; stage.SetFade(1); } else Kill(); }

        // ---------------------------------------------------------------- close
        void Close(bool giveBack)
        {
            if (now != Phase.Opening && now != Phase.Open) return;
            if (giveBack && Native.GetForegroundWindow() == stage.Handle) GiveBack(); else if (!giveBack) launched = true; // the focus is somebody else's now
            down = dragging = false; Run(Phase.Closing);
        }
        void GiveBack() { if (before != IntPtr.Zero && before != stage.Handle && Native.IsWindow(before) && Native.IsWindowVisible(before) && !Native.IsIconic(before)) Native.SetForegroundWindow(before); }
        void Launch(int i) { if (i < 0 || i >= items.Count) return; var a = items[i]; AppIndex.Launch(a); Close(false); }
        // Takes everything off the screen now. Safe at any time.
        void Kill()
        {
            if (now == Phase.Closed) return; now = Phase.Closed; guards++;
            try { Render(false); watch.Stop(); clock.Stop(); } catch (Exception e) { Log.Error("launchpad", e); }
            try { if (!launched && Native.GetForegroundWindow() == stage.Handle) GiveBack(); } catch (Exception e) { Log.Error("launchpad", e); }
            try { stage.Hide(); } catch (Exception e) { Log.Error("launchpad", e); try { stage.Dispose(); } catch { } stage = null; }
            items = new List<AppEntry>(); cool.Stop(); cool.Start();
        }

        // ---------------------------------------------------------------- safety net, only while the grid is up
        // Everything else that can close it runs on the UI thread. If that thread hangs, this one makes the windows invisible.
        void Sentry()
        {
            var all = stage.Handles; int run = ++guards; stalled = false; beat = Environment.TickCount;
            var t = new Thread(delegate ()
            {
                while (run == guards)
                {
                    Thread.Sleep(250);
                    if (run != guards || unchecked(Environment.TickCount - beat) < 2500) continue;
                    stalled = true; foreach (var h in all) MissionStage.Cloak(h, true);
                    Log.Write("launchpad: the program did not respond, grid hidden"); return;
                }
            });
            t.IsBackground = true; t.Name = "Launchpad sentry"; t.Start();
        }
        void Watch()
        {
            beat = Environment.TickCount; if (stalled) { stalled = false; Kill(); return; }
            double ms = clock.Elapsed.TotalMilliseconds;
            if (now == Phase.Closing) { if (ms > CloseMs + 300) Kill(); return; }
            if (now == Phase.Opening && ms > OpenMs + 300) Finish();
            if (MissionModule.IsOpen) { Kill(); return; }
            if (++ticks % 7 == 0) { caret = !caret; stage.Caret(caret); }
            if (refresh && !down) OnApps();
            if (now == Phase.Open && !dragging) stage.DrawNext(page);
            stage.Above();
            IntPtr f = Native.GetForegroundWindow(); if (f == stage.Handle) { focused = true; away = 0; return; }
            if (!focused && (f == before || f == IntPtr.Zero)) { if (unchecked(Environment.TickCount - focusAt) >= 1500) Close(false); away = 0; return; }
            if (++away >= (f == IntPtr.Zero ? 12 : 2)) Close(false);
        }
        void OnFullscreen() { if (now != Phase.Closed && Shell.IsFullscreen(stage.L.Monitor)) Kill(); }

        // ---------------------------------------------------------------- mouse and keyboard
        bool Message(int msg, IntPtr w, IntPtr l)
        {
            bool used = false; Guard(delegate { used = Handle(msg, w.ToInt64(), l.ToInt64()); }); return used;
        }
        bool Handle(int msg, long w, long l)
        {
            if (msg == 0x7E || msg == 0x2E0) { Dispatcher.CurrentDispatcher.BeginInvoke(new Action(Kill)); return true; } // WM_DISPLAYCHANGE, WM_DPICHANGED
            if (msg == 0x10) { Close(true); return true; }          // WM_CLOSE, also Alt+F4
            if (now != Phase.Opening && now != Phase.Open) return false;
            var p = new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF));
            switch (msg)
            {
                case 0x201: case 0x203: Down(p); return true;       // WM_LBUTTONDOWN; the second click of a double click comes as another message
                case 0x200: if (down) Drag(p); return true;
                case 0x202: if (down) Up(p); return true;
                case 0x215: if (down) { down = false; hot = -1; Mark(); if (dragging) { dragging = false; Turn(page); } } return true; // WM_CAPTURECHANGED
                case 0x20A: Wheel(-(short)((w >> 16) & 0xFFFF)); return true;
                case 0x20E: Wheel((short)((w >> 16) & 0xFFFF)); return true; // sideways
                case 0x100: return Key((int)w);
                case 0x102: if (w >= 32 && w != 127) { if (query.Length > 0 || w != 32) SetQuery(query + (char)w); return true; } return w != 9; // WM_CHAR
            }
            return false;
        }
        void Down(Point p)
        {
            int d = stage.DotAt(p, Pages); if (d >= 0) { Turn(d); return; }
            down = true; dragging = false; pressAt = p; hot = stage.Hit(p, page, items.Count); dragFrom = stage.Position; trail.Clear(); PadNative.SetCapture(stage.Handle); Mark();
        }
        void Drag(Point p)
        {
            double k = stage.L.K, dx = p.X - pressAt.X;
            if (!dragging) { if (Math.Abs(dx) < 8 * k || Pages < 2) return; dragging = true; hot = -1; Mark(); dragFrom = stage.Position; foreach (int i in new[] { page, page - 1, page + 1 }) if (i >= 0 && i < Pages) stage.Draw(i); }
            double x = dragFrom - dx, max = (Pages - 1) * (double)stage.L.Width; if (x < 0) x *= 0.35; else if (x > max) x = max + (x - max) * 0.35; // nothing there: it resists
            stage.MoveTo(x); trail.Enqueue(new KeyValuePair<int, double>(Environment.TickCount, p.X)); while (trail.Count > 1 && unchecked(Environment.TickCount - trail.Peek().Key) > 100) trail.Dequeue();
        }
        void Up(Point p)
        {
            down = false; bool was = dragging; dragging = false; PadNative.ReleaseCapture();
            if (was)
            {
                double dx = p.X - pressAt.X, speed = trail.Count < 2 ? 0 : (p.X - trail.Peek().Value) / Math.Max(1, unchecked(Environment.TickCount - trail.Peek().Key)); int go = 0; // pixels per ms
                if (Math.Abs(speed) > 0.4 * stage.L.K) go = speed < 0 ? 1 : -1; else if (Math.Abs(dx) > stage.L.Width * 0.3) go = dx < 0 ? 1 : -1;
                Turn(page + go); return;
            }
            int h = hot; hot = -1; Mark(); if (h >= 0) { if (stage.Hit(p, page, items.Count) == h) Launch(h); return; }
            if (!stage.InSearch(p) && stage.Hit(p, page, items.Count) < 0) Close(true);
        }
        // One notch of a wheel is one page. A touchpad sends many small steps and goes on after the finger has left.
        void Wheel(int d)
        {
            if (dragging) return; if (unchecked(Environment.TickCount - lastTurn) < 180) { wheel = 0; return; }
            if (Math.Sign(d) != Math.Sign(wheel)) wheel = 0; wheel += d; if (Math.Abs(wheel) < 120) return;
            int go = Math.Sign(wheel); wheel = 0; if (page + go >= 0 && page + go < Pages) Turn(page + go);
        }
        bool Key(int vk)
        {
            bool ctrl = PadNative.GetKeyState(0x11) < 0; int per = stage.L.PerPage, cols = stage.L.Cols;
            switch (vk)
            {
                case 0x1B: Close(true); return true;
                case 0x0D: Launch(selected); return true;
                case 0x08: if (query.Length > 0) SetQuery(ctrl ? "" : query.Substring(0, query.Length - 1)); return true;
                case 0x2E: SetQuery(""); return true;
                case 0x56: if (!ctrl) return false; string s = null; try { s = System.Windows.Forms.Clipboard.GetText(); } catch { } if (!string.IsNullOrEmpty(s)) SetQuery(query + s.Split('\r', '\n')[0]); return true;
                case 0x21: Turn(page - 1); Leave(); return true;
                case 0x22: Turn(page + 1); Leave(); return true;
                case 0x24: Turn(0); Leave(); return true;
                case 0x23: Turn(Pages - 1); Leave(); return true;
                // Without a chosen program the side arrows turn the pages, the down arrow starts choosing.
                case 0x25: if (selected < 0) Turn(page - 1); else if (selected > 0) Select(selected - 1); return true;
                case 0x27: if (selected < 0) Turn(page + 1); else Select(selected + 1); return true;
                case 0x26: if (selected >= 0) { if (selected % per >= cols) Select(selected - cols); else if (query.Length == 0) { selected = -1; Mark(); } } return true;
                case 0x28: if (selected < 0) Select(page * per); else if (selected % per + cols < per && selected / cols < (items.Count - 1) / cols) Select(selected + cols); return true;
                case 0x09: Select(selected < 0 ? page * per : (selected + 1) % items.Count); return true;
            }
            return false;
        }
        void Leave() { if (selected >= 0) { selected = query.Length > 0 && items.Count > 0 ? page * stage.L.PerPage : -1; Mark(); } }
    }

    // ==================================================================== sizes
    // Physical pixels from the corner of the monitor.
    class PadLayout
    {
        public readonly MonitorInfo Monitor; public readonly double K; public readonly int Width, Height, Icon, Cols, Rows, CellW, CellH; public readonly Int32Rect Grid, Search; public readonly double DotsY;
        public int PerPage { get { return Cols * Rows; } }

        public static int IconFor(MonitorInfo m) { return (int)Math.Round(Math.Max(44 * m.Scale, Math.Min(128 * m.Scale, Math.Min(m.Bounds.Height * 0.086, m.Bounds.Width * 0.075)))); }
        // top, bottom: the free part, on the screen.
        public PadLayout(MonitorInfo m, int top, int bottom)
        {
            Monitor = m; K = m.Scale; Width = m.Bounds.Width; Height = m.Bounds.Height; Icon = IconFor(m); top -= m.Bounds.Top; bottom -= m.Bounds.Top;
            int sw = (int)(260 * K), sh = (int)(34 * K), sy = top + (int)((bottom - top) * 0.035 + 6 * K); Search = new Int32Rect((Width - sw) / 2, sy, sw, sh);
            DotsY = bottom - Math.Round((bottom - top) * 0.02 + 12 * K);
            int y0 = sy + sh + (int)((bottom - top) * 0.025 + 4 * K), h = (int)(DotsY - 18 * K) - y0, label = (int)(44 * K), least = Icon + label + (int)(14 * K);
            Cols = Math.Max(2, Math.Min(7, (int)(Width * 0.80 / Math.Max(Icon * 1.35, 118 * K)))); Rows = Math.Max(1, Math.Min(Height > Width ? 7 : 5, h / least)); // names need their room, too
            CellW = (int)Math.Min(Width * 0.80 / Cols, Icon * 2.35); CellH = (int)Math.Min(h / (double)Rows, Icon * 1.95 + 10 * K);
            Grid = new Int32Rect((Width - CellW * Cols) / 2, y0 + (h - CellH * Rows) / 2, CellW * Cols, CellH * Rows);
        }
        // Inside the grid.
        public Rect IconAt(int slot) { double x = slot % Cols * CellW + (CellW - Icon) / 2, y = slot / Cols * CellH + Math.Round((CellH - Icon - 30 * K) / 2); return new Rect(x, y, Icon, Icon); }
        public Rect CellAt(int slot) { var r = IconAt(slot); double side = Math.Min(CellW - 8 * K, Icon + 44 * K); return new Rect(r.X + (r.Width - side) / 2, r.Y - 10 * K, side, r.Height + 57 * K); }
    }

    // ==================================================================== drawing, also used by the tests
    static class PadArt
    {
        static readonly Brush Shade = Theme.Frozen(0xA6, 0, 0, 0), Field = Theme.Frozen(0x80, 0x1C, 0x1C, 0x20), Empty = Theme.Hover.Dark, Dim = Theme.Frozen(0x66, 0xFF, 0xFF, 0xFF);
        static readonly Pen Edge = MakePen();
        static Pen MakePen() { var p = new Pen(Theme.Rim.Dark, 1); p.Freeze(); return p; }
        public static MacLine Text(string s, double size, Brush b, FontWeight weight, double max, double k)
        {
            return new MacLine(s.Replace('\n', ' '), Theme.Font, size, weight, b, max, scale: k);
        }
        static void Label(DrawingContext dc, string s, double size, Brush b, double cx, double y, double max, double k)
        {
            var dark = Text(s, size, Shade, FontWeights.Medium, max, k); var t = Text(s, size, b, FontWeights.Medium, max, k); double x = Math.Round(cx - t.Width / 2);
            dark.Draw(dc, new Point(x, y + k)); t.Draw(dc, new Point(x, y));
        }
        public static void Page(DrawingContext dc, PadLayout l, List<AppEntry> items, int page, string note)
        {
            double k = l.K;
            if (items.Count == 0) { var t = Text(note, 22 * k, Theme.Text.Dark, FontWeights.Medium, 0, k); t.Draw(dc, new Point(Math.Round((l.Grid.Width - t.Width) / 2), Math.Round(l.Grid.Height * 0.4))); return; }
            for (int s = 0; s < l.PerPage && page * l.PerPage + s < items.Count; s++)
            {
                var a = items[page * l.PerPage + s]; var r = l.IconAt(s); var b = a.Big;
                if (b != null) dc.DrawImage(b, r); else { var e = r; e.Inflate(-r.Width * 0.035, -r.Width * 0.035); dc.DrawRoundedRectangle(Empty, null, e, r.Width * 0.21, r.Width * 0.21); }
                double cx = r.X + r.Width / 2, y = Math.Round(r.Bottom + 7 * k), max = l.CellW - 28 * k;
                Label(dc, a.Name, 13.5 * k, Theme.Text.Dark, cx, y, max, k); if (a.Note != null) Label(dc, a.Note, 11.5 * k, Theme.Text.Dark, cx, y + Math.Round(18 * k), max, k);
            }
        }
        // Returns where the caret goes.
        public static double Search(DrawingContext dc, PadLayout l, string query)
        {
            double k = l.K, w = l.Search.Width, h = l.Search.Height, pad = 12 * k; dc.DrawRoundedRectangle(Field, Edge, new Rect(0.5, 0.5, w - 1, h - 1), Theme.CardRadius * k, Theme.CardRadius * k);
            var g = new FormattedText("\uE721", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Theme.Icons, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 13 * k, Theme.SubText.Dark, 1);
            if (query.Length == 0)
            {
                var t = Text("Поиск", 14 * k, Theme.SubText.Dark, FontWeights.Normal, 0, k); double all = g.Width + 7 * k + t.Width, x = Math.Round((w - all) / 2);
                dc.DrawText(g, new Point(x, Math.Round((h - g.Height) / 2))); t.Draw(dc, new Point(Math.Round(x + g.Width + 7 * k), Math.Round((h - t.Height) / 2))); return -1;
            }
            dc.DrawText(g, new Point(pad, Math.Round((h - g.Height) / 2))); double left = Math.Round(pad + g.Width + 8 * k), room = w - left - pad;
            var q = Text(query, 14 * k, Theme.Text.Dark, FontWeights.Normal, 0, k); double full = q.WidthIncludingTrailingWhitespace, shift = Math.Max(0, full - room);
            dc.PushClip(new RectangleGeometry(new Rect(left, 0, room, h))); q.Draw(dc, new Point(left - shift, Math.Round((h - q.Height) / 2))); dc.Pop();
            return left + full - shift + k;
        }
        public static void Dots(DrawingContext dc, PadLayout l, double width, double height, int count, int page) { for (int i = 0; i < count; i++) dc.DrawEllipse(i == page ? Theme.Text.Dark : Dim, null, new Point(DotX(l, width, count, i), height / 2), 3.6 * l.K, 3.6 * l.K); }
        public static double DotX(PadLayout l, double width, int count, int i) { return Math.Round(width / 2 + (i - (count - 1) / 2.0) * Step(l, width, count)); }
        static double Step(PadLayout l, double width, int count) { return Math.Min(18 * l.K, width / Math.Max(1, count)); }
        // What lies over an icon while the mouse button is down.
        public static void Press(DrawingContext dc, BitmapSource icon, int size) { if (icon == null) return; var b = new ImageBrush(icon); dc.PushOpacityMask(b); dc.DrawRectangle(Theme.Frozen(0x66, 0, 0, 0), null, new Rect(0, 0, size, size)); dc.Pop(); }
    }

    // ==================================================================== the three windows and what the compositor shows in them
    class PadStage : IDisposable
    {
        class Page { public dynamic Box, Sprite; public PadSurface Pic; public bool Drawn; }
        readonly MissionPlate back; readonly PadWindow front; MissionGlass blur; IntPtr desktop; bool shown;
        readonly object target; readonly dynamic root, dim, body, strip, top, search, caretBox, dots, sel, press; PadSurface searchPic, dotsPic, pressPic;
        static PadGpu gpu; // one for all starts, like the compositor: the driver leaves 7-9 MB behind for every device that is closed
        readonly List<Page> pages = new List<Page>(); List<AppEntry> items = new List<AppEntry>(); string note = ""; string key; int pressed = -1; bool placing, caretShown;
        double from, to; readonly Stopwatch turning = new Stopwatch(); const double TurnMs = 320;
        public PadLayout L { get; private set; }
        public IntPtr Handle { get { return front.Handle; } }
        public IntPtr[] Handles { get { return blur == null ? new[] { front.Handle, back.Handle } : new[] { front.Handle, blur.Handle, back.Handle }; } }
        public bool Owns(IntPtr h) { return h == front.Handle || h == back.Handle || (blur != null && h == blur.Handle); }

        public PadStage(RECT r, Func<int, IntPtr, IntPtr, bool> message)
        {
            back = new MissionPlate("MacShellPadBase", r, 0x00200000); // no picture of its own: only the thumbnail is seen
            front = new PadWindow(r, delegate (int msg, IntPtr w, IntPtr l)
            {
                if (placing && msg == 0x2E0) return true; // WM_DPICHANGED: Use already laid out the destination monitor
                // WM_WINDOWPOSCHANGING: getting the focus must not lift it over the Dock
                if (msg == 0x46) { if (!placing) { int off = IntPtr.Size * 2 + 16; Marshal.WriteInt32(l, off, Marshal.ReadInt32(l, off) | (int)Native.SWP_NOZORDER); } return false; }
                return message(msg, w, l);
            });
            foreach (var h in new[] { back.Handle, front.Handle })
            {
                int on = 1; Native.DwmSetWindowAttribute(h, 3, ref on, 4); Native.DwmSetWindowAttribute(h, 12, ref on, 4); Native.DwmSetWindowAttribute(h, 33, ref on, 4); // no transitions, not part of "peek at desktop", square
                MissionNative.SetProp(h, "NonRudeHWND", new IntPtr(1)); // not a fullscreen program: Windows keeps its own panels as they are
            }
            target = PadComp.Target(front.Handle); var c = PadComp.C;
            root = c.CreateContainerVisual(); dim = c.CreateSpriteVisual(); body = c.CreateContainerVisual(); strip = c.CreateContainerVisual(); top = c.CreateContainerVisual();
            search = c.CreateSpriteVisual(); caretBox = c.CreateSpriteVisual(); dots = c.CreateSpriteVisual(); sel = c.CreateSpriteVisual(); press = c.CreateSpriteVisual();
            var caret = Theme.AccentText.Dark.Color;
            dim.Brush = PadComp.Colour(255, 0, 0, 0); caretBox.Brush = PadComp.Colour(255, caret.R, caret.G, caret.B); sel.Brush = PadComp.Colour(72, 255, 255, 255);
            foreach (var v in new[] { dim, body, top }) root.Children.InsertAtTop(v); body.Children.InsertAtTop(strip); foreach (var v in new[] { search, caretBox, dots }) top.Children.InsertAtTop(v);
            sel.IsVisible = press.IsVisible = false; ((dynamic)target).Root = root;
        }

        // ---------------------------------------------------------------- content
        public void Use(MonitorInfo m, PadLayout l)
        {
            bool same = L != null && L.Grid.Equals(l.Grid) && L.Width == l.Width && L.Height == l.Height && L.K == l.K && L.Icon == l.Icon && L.PerPage == l.PerPage;
            if (gpu != null && gpu.Lost) { Log.Write("launchpad: the graphics device was restarted"); Cool(); gpu.Dispose(); gpu = null; }
            if (gpu == null) gpu = new PadGpu(); if (L == null) same = false;
            L = l; if (same) return; key = null; foreach (var p in pages) Drop(p); pages.Clear();
            root.Size = PadComp.V2(l.Width, l.Height); dim.Size = PadComp.V2(l.Width, l.Height); body.Size = PadComp.V2(l.Width, l.Height); body.CenterPoint = PadComp.V3(l.Width / 2.0, l.Grid.Y + l.Grid.Height / 2.0);
            if (searchPic != null) searchPic.Dispose(); if (dotsPic != null) dotsPic.Dispose(); if (pressPic != null) pressPic.Dispose();
            searchPic = gpu.Surface(l.Search.Width, l.Search.Height); Put(search, searchPic, l.Search.X, l.Search.Y);
            dotsPic = gpu.Surface(DotsW, DotsH); Put(dots, dotsPic, (l.Width - DotsW) / 2, (int)l.DotsY - DotsH / 2);
            pressPic = gpu.Surface(l.Icon, l.Icon); Put(press, pressPic, 0, 0); pressed = -1;
            caretBox.Size = PadComp.V2(Math.Max(1, Math.Round(1.5 * l.K)), Math.Round(18 * l.K));
            sel.Size = PadComp.V2(l.CellAt(0).Width, l.CellAt(0).Height); sel.Clip = PadComp.Round(l.CellAt(0).Width, l.CellAt(0).Height, 16 * l.K);
        }
        int DotsW { get { return Math.Min(L.Width, (int)(420 * L.K)) & ~1; } } int DotsH { get { return (int)(20 * L.K) & ~1; } }
        static void Put(dynamic v, PadSurface s, double x, double y) { v.Brush = s.Brush; v.Size = PadComp.V2(s.W, s.H); v.Offset = PadComp.V3(x, y); }
        public void SetItems(List<AppEntry> l, string query, bool ready, int version)
        {
            string k = version + "|" + ready + "|" + query; if (k == key) return; key = k; items = l; note = ready ? "Программы не найдены" : "Загрузка программ…"; pressed = -1;
            int n = Math.Max(1, (l.Count + L.PerPage - 1) / L.PerPage);
            while (pages.Count < n) { var p = new Page { Box = PadComp.C.CreateContainerVisual(), Sprite = PadComp.C.CreateSpriteVisual() }; p.Box.Offset = PadComp.V3((double)pages.Count * L.Width, 0); p.Box.Children.InsertAtTop(p.Sprite); strip.Children.InsertAtTop(p.Box); pages.Add(p); }
            for (int i = 0; i < pages.Count; i++) { pages[i].Drawn = false; pages[i].Box.IsVisible = false; }
        }
        // Puts the picture of a page together, 10-20 ms. Pages are drawn when they are needed or one by one while nothing happens.
        public void Draw(int i)
        {
            if (i < 0 || i >= pages.Count || pages[i].Drawn || i > 0 && i * L.PerPage >= items.Count) return; var p = pages[i];
            if (p.Pic == null) { p.Pic = gpu.Surface(L.Grid.Width, L.Grid.Height); Put(p.Sprite, p.Pic, L.Grid.X, L.Grid.Y); }
            gpu.Paint(p.Pic, delegate (DrawingContext dc) { PadArt.Page(dc, L, items, i, note); }); p.Drawn = true; p.Box.IsVisible = true;
        }
        public void DrawNext(int near) { for (int d = 0; d < pages.Count; d++) foreach (int i in new[] { near + d, near - d }) if (i >= 0 && i < pages.Count && !pages[i].Drawn && i * L.PerPage < items.Count) { Draw(i); return; } }
        public void Search(string q, bool caret)
        {
            double x = -1; gpu.Paint(searchPic, delegate (DrawingContext dc) { x = PadArt.Search(dc, L, q); });
            caretShown = x >= 0; caretBox.Offset = PadComp.V3(L.Search.X + Math.Round(x), L.Search.Y + Math.Round((L.Search.Height - 18 * L.K) / 2)); Caret(caret);
        }
        public void Caret(bool on) { caretBox.IsVisible = on && caretShown; }
        public void Dots(int count, int page) { gpu.Paint(dotsPic, delegate (DrawingContext dc) { if (count > 1) PadArt.Dots(dc, L, DotsW, DotsH, count, page); }); }
        public void Select(int chosen, int hot)
        {
            Attach(sel, chosen, chosen < 0 ? new Rect() : L.CellAt(chosen % L.PerPage), false);
            if (hot >= 0 && hot != pressed && hot < items.Count) { gpu.Paint(pressPic, delegate (DrawingContext dc) { PadArt.Press(dc, items[hot].Big, L.Icon); }); pressed = hot; }
            Attach(press, hot, hot < 0 ? new Rect() : L.IconAt(hot % L.PerPage), true);
        }
        void Attach(dynamic v, int i, Rect r, bool above)
        {
            if (v.Parent != null) v.Parent.Children.Remove(v); int p = i < 0 ? -1 : i / L.PerPage; if (p < 0 || p >= pages.Count) { v.IsVisible = false; return; }
            v.Offset = PadComp.V3(L.Grid.X + r.X, L.Grid.Y + r.Y); if (above) pages[p].Box.Children.InsertAtTop(v); else pages[p].Box.Children.InsertAtBottom(v); v.IsVisible = true;
        }

        // ---------------------------------------------------------------- turning pages. Position grows to the right.
        static double Ease(double k) { return 1 - Math.Pow(1 - k, 4); }
        public double Position { get { double k = turning.IsRunning ? Math.Min(1, turning.Elapsed.TotalMilliseconds / TurnMs) : 1; return from + (to - from) * Ease(k); } }
        public void MoveTo(double x) { turning.Reset(); from = to = x; strip.StopAnimation("Offset.X"); strip.Offset = PadComp.V3(-x, 0); }
        public void Turn(int page, bool glide)
        {
            double x = (double)page * L.Width; if (!glide) { MoveTo(x); return; } if (x == to && turning.IsRunning) return;
            from = Position; to = x; turning.Restart(); var a = PadComp.C.CreateScalarKeyFrameAnimation(); a.Duration = TimeSpan.FromMilliseconds(TurnMs);
            // The same curve as Ease, in short straight pieces, so that a drag can take over in the middle without a jump.
            var line = PadComp.C.CreateLinearEasingFunction(); for (int i = 0; i <= 24; i++) a.InsertKeyFrame(i / 24f, (float)-(from + (to - from) * Ease(i / 24.0)), line);
            strip.StartAnimation("Offset.X", a);
        }

        // ---------------------------------------------------------------- appearing
        public void Appear(bool show, double ms)
        {
            var c = PadComp.C; var e = c.CreateCubicBezierEasingFunction(PadComp.V2(0.2, 0.8), PadComp.V2(0.3, 1)); var time = TimeSpan.FromMilliseconds(ms);
            var o = c.CreateScalarKeyFrameAnimation(); o.InsertKeyFrame(1f, show ? 1f : 0f, e); o.Duration = time;
            var z = c.CreateVector3KeyFrameAnimation(); z.InsertKeyFrame(1f, PadComp.V3(show ? 1 : 1.1, show ? 1 : 1.1, 1), e); z.Duration = time;
            var d = c.CreateScalarKeyFrameAnimation(); d.InsertKeyFrame(1f, show ? (blur != null && blur.Blurred ? Theme.DesktopShade : Theme.DesktopShadePlain) : 0f, e); d.Duration = time;
            body.StartAnimation("Opacity", o); top.StartAnimation("Opacity", o); body.StartAnimation("Scale", z); dim.StartAnimation("Opacity", d);
        }
        public void SetFade(double t)
        {
            if (blur != null) blur.SetOpacity(t);
            if (desktop != IntPtr.Zero) { var p = new MissionNative.THUMB { Flags = 4, Opacity = (byte)Math.Round(255 * t) }; MissionNative.DwmUpdateThumbnailProperties(desktop, ref p); }
        }
        // Shows the windows, still empty, right below "after".
        public void Show(IntPtr after)
        {
            var b = L.Monitor.Bounds; blur = MissionGlass.Get(b); Desktop(b); foreach (var v in new[] { body, top, dim }) { v.StopAnimation("Opacity"); v.Opacity = 0f; }
            body.StopAnimation("Scale"); body.Scale = PadComp.V3(1.1, 1.1, 1); foreach (var h in Handles) MissionStage.Cloak(h, false);
            int square = 1, on = 1; Native.DwmSetWindowAttribute(blur.Handle, 33, ref square, 4); Native.DwmSetWindowAttribute(blur.Handle, 3, ref on, 4); MissionNative.SetProp(blur.Handle, "NonRudeHWND", new IntPtr(1));
            placing = true; foreach (var h in Handles) { Native.SetWindowPos(h, after, b.Left, b.Top, b.Width, b.Height, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW); after = h; } placing = false; shown = true;
        }
        // Live picture of the desktop, with its icons and an animated wallpaper.
        void Desktop(RECT b)
        {
            IntPtr p = Native.FindWindow("Progman", null); if (p == IntPtr.Zero || MissionNative.DwmRegisterThumbnail(back.Handle, p, out desktop) != 0) { desktop = IntPtr.Zero; return; }
            RECT w; Native.GetWindowRect(p, out w); var t = new MissionNative.THUMB { Flags = 1 | 2 | 4 | 8, Opacity = 0, Visible = 1 };
            t.Dest.Right = b.Width; t.Dest.Bottom = b.Height; t.Src.Left = b.Left - w.Left; t.Src.Top = b.Top - w.Top; t.Src.Right = t.Src.Left + b.Width; t.Src.Bottom = t.Src.Top + b.Height;
            MissionNative.DwmUpdateThumbnailProperties(desktop, ref t);
        }
        // Without the Dock the Windows taskbar is there, and it lifts itself now and then: stay above it.
        public void Above()
        {
            IntPtr bar = Native.TrayWindow(); if (bar == IntPtr.Zero || !Native.IsWindowVisible(bar) || Taskbar.Peeking) return;
            for (IntPtr h = back.Handle; h != IntPtr.Zero; h = Native.GetWindow(h, 3)) // GW_HWNDPREV: what lies above our lowest window
            {
                string c = h == bar ? "Shell_TrayWnd" : Native.Class(h); if (c != "Shell_TrayWnd" && c != "Shell_SecondaryTrayWnd") continue;
                IntPtr after = Native.GetWindow(front.Handle, 3); uint pid; Native.GetWindowThreadProcessId(after, out pid); if (after == IntPtr.Zero || pid != MissionNative.GetCurrentProcessId()) after = Native.HWND_TOPMOST;
                placing = true; foreach (var x in Handles) { Native.SetWindowPos(x, after, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); after = x; } placing = false; return;
            }
        }
        public void Hide()
        {
            if (!shown) return; shown = false; Native.ShowWindow(front.Handle, Native.SW_HIDE); Native.ShowWindow(back.Handle, Native.SW_HIDE);
            if (desktop != IntPtr.Zero) MissionNative.DwmUnregisterThumbnail(desktop); desktop = IntPtr.Zero;
            if (blur != null) { MissionNative.RemoveProp(blur.Handle, "NonRudeHWND"); blur.Free(); } blur = null;
        }

        // ---------------------------------------------------------------- where the mouse is
        public int Hit(Point p, int page, int count)
        {
            for (int s = 0; s < L.PerPage && page * L.PerPage + s < count; s++) { var r = L.CellAt(s); r.Offset(L.Grid.X, L.Grid.Y); if (r.Contains(p)) return page * L.PerPage + s; }
            return -1;
        }
        public bool InSearch(Point p) { return new Rect(L.Search.X, L.Search.Y, L.Search.Width, L.Search.Height).Contains(p); }
        public int DotAt(Point p, int count)
        {
            if (count < 2 || Math.Abs(p.Y - L.DotsY) > 11 * L.K) return -1; double x = p.X - (L.Width - DotsW) / 2;
            for (int i = 0; i < count; i++) if (Math.Abs(PadArt.DotX(L, DotsW, count, i) - x) <= 9 * L.K) return i; return -1;
        }

        void Drop(Page p) { strip.Children.Remove(p.Box); if (p.Pic != null) p.Pic.Dispose(); p.Sprite.Dispose(); p.Box.Dispose(); }
        // Frees the pictures; the next Use makes them again.
        public void Cool()
        {
            foreach (var v in new[] { sel, press }) { if (v.Parent != null) v.Parent.Children.Remove(v); v.IsVisible = false; }
            foreach (var p in pages) Drop(p); pages.Clear(); key = null; items = new List<AppEntry>();
            foreach (var s in new[] { searchPic, dotsPic, pressPic }) if (s != null) s.Dispose(); searchPic = dotsPic = pressPic = null;
            if (gpu != null) gpu.Rest(); L = null;
        }
        public void Dispose() { Hide(); try { Cool(); ((dynamic)target).Root = null; ((IDisposable)target).Dispose(); } finally { front.DestroyHandle(); back.DestroyHandle(); } }
    }

    // Takes the mouse and the keyboard. Drawn by the compositor only.
    class PadWindow : System.Windows.Forms.NativeWindow
    {
        readonly Func<int, IntPtr, IntPtr, bool> message;
        public PadWindow(RECT r, Func<int, IntPtr, IntPtr, bool> message)
        {
            this.message = message; CreateHandle(new System.Windows.Forms.CreateParams { Caption = "MacShellPad", X = r.Left, Y = r.Top, Width = r.Width, Height = r.Height, Style = unchecked((int)0x80000000), ExStyle = 0x00200000 | 0x80 | 8 }); // no redirection bitmap, tool window, topmost
        }
        protected override void WndProc(ref System.Windows.Forms.Message m)
        {
            if (m.Msg == 0x14) { m.Result = new IntPtr(1); return; }
            if (m.Msg == 0x20) { PadNative.SetCursor(PadNative.LoadCursor(IntPtr.Zero, 32512)); m.Result = new IntPtr(1); return; } // WM_SETCURSOR: the arrow
            if (message != null && message(m.Msg, m.WParam, m.LParam)) { m.Result = IntPtr.Zero; return; }
            base.WndProc(ref m);
        }
    }

    // ==================================================================== compositor and pictures
    // Windows.UI.Composition, reached like in DockGlass: its vector types have no counterpart in the references of this program.
    static class PadComp
    {
        static dynamic comp; static Type v2, v3;
        public static dynamic C
        {
            get
            {
                if (comp != null) return comp;
                IntPtr queue; DockNative.CreateDispatcherQueueController(new DockNative.QUEUEOPTIONS { Size = 12, ThreadType = 2 }, out queue); // fails harmlessly if the thread has one
                comp = Activator.CreateInstance(Type.GetType("Windows.UI.Composition.Compositor, Windows.UI, Version=255.255.255.255, Culture=neutral, PublicKeyToken=null, ContentType=WindowsRuntime", true)); // one for all starts
                object s = comp.CreateSpriteVisual(); v2 = s.GetType().GetProperty("Size").PropertyType; v3 = s.GetType().GetProperty("Offset").PropertyType; ((IDisposable)s).Dispose(); return comp;
            }
        }
        public static object Target(IntPtr h) { object t; Marshal.ThrowExceptionForHR(((DockNative.ICompositorDesktopInterop)(object)C).CreateDesktopWindowTarget(h, true, out t)); return t; }
        public static dynamic V2(double x, double y) { return Activator.CreateInstance(v2, (float)x, (float)y); }
        public static dynamic V3(double x, double y, double z = 0) { return Activator.CreateInstance(v3, (float)x, (float)y, (float)z); }
        public static dynamic Colour(byte a, byte r, byte g, byte b) { return C.CreateColorBrush(global::Windows.UI.Color.FromArgb(a, r, g, b)); }
        public static dynamic Round(double w, double h, double r)
        {
            var c = C.CreateRectangleClip(); var v = V2(r, r); c.Right = (float)w; c.Bottom = (float)h; c.TopLeftRadius = v; c.TopRightRadius = v; c.BottomLeftRadius = v; c.BottomRightRadius = v; return c;
        }
    }

    class PadSurface : IDisposable
    {
        public int W, H; public object Pic; public dynamic Brush;
        public void Dispose() { try { Brush.Dispose(); ((IDisposable)Pic).Dispose(); } catch (Exception e) { Log.Error("launchpad picture", e); } }
    }

    // A small Direct3D device, only to carry WPF pictures over to the compositor.
    class PadGpu : IDisposable
    {
        IntPtr device, context, bridge; readonly object graphics; readonly PadNative.GetDeviceRemovedReason reason; readonly PadNative.CreateTexture2D create; readonly PadNative.Map map; readonly PadNative.Unmap unmap; readonly PadNative.CopySubresourceRegion copy; RenderTargetBitmap canvas; int bridgeW, bridgeH;
        public bool Lost { get { return reason(device) != 0; } }
        public PadGpu()
        {
            // BGRA support; no extra threads of the driver. The software device is the way out when the real one refuses.
            int level, hr = PadNative.D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20 | 8, IntPtr.Zero, 0, 7, out device, out level, out context);
            if (hr != 0) Marshal.ThrowExceptionForHR(PadNative.D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out device, out level, out context));
            map = Method<PadNative.Map>(context, 14); unmap = Method<PadNative.Unmap>(context, 15); copy = Method<PadNative.CopySubresourceRegion>(context, 46); create = Method<PadNative.CreateTexture2D>(device, 5); reason = Method<PadNative.GetDeviceRemovedReason>(device, 39);
            Marshal.ThrowExceptionForHR(((PadNative.ICompositorInterop)(object)PadComp.C).CreateGraphicsDevice(device, out graphics));
        }
        static T Method<T>(IntPtr o, int n) { return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), n * IntPtr.Size)); }
        public PadSurface Surface(int w, int h)
        {
            object s = ((dynamic)graphics).CreateDrawingSurface(new global::Windows.Foundation.Size(w, h), global::Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, global::Windows.Graphics.DirectX.DirectXAlphaMode.Premultiplied);
            return new PadSurface { W = w, H = h, Pic = s, Brush = PadComp.C.CreateSurfaceBrush((dynamic)s) };
        }
        public void Paint(PadSurface s, Action<DrawingContext> draw)
        {
            var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); using (var dc = v.RenderOpen()) draw(dc);
            // The big picture is kept while the grid is in use: a new one for every page and opening adds up faster than it is collected.
            var t = canvas != null && canvas.PixelWidth == s.W && canvas.PixelHeight == s.H ? canvas : new RenderTargetBitmap(s.W, s.H, 96, 96, PixelFormats.Pbgra32); if (t == canvas) t.Clear(); else if (s.W > 800) canvas = t;
            t.Render(v); if (s.W > bridgeW || s.H > bridgeH) Bridge(Math.Max(s.W, bridgeW), Math.Max(s.H, bridgeH));
            PadNative.MAPPED p; Marshal.ThrowExceptionForHR(map(context, bridge, 0, 2, 0, out p)); try { t.CopyPixels(new Int32Rect(0, 0, s.W, s.H), p.Data, (int)p.Row * s.H, (int)p.Row); } finally { unmap(context, bridge, 0); }
            var i = (PadNative.ICompositionDrawingSurfaceInterop)s.Pic; Guid iid = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); IntPtr tex; POINT at; Marshal.ThrowExceptionForHR(i.BeginDraw(IntPtr.Zero, ref iid, out tex, out at));
            try { var box = new PadNative.BOX { Right = s.W, Bottom = s.H, Back = 1 }; copy(context, tex, 0, (uint)at.X, (uint)at.Y, 0, bridge, 0, ref box); }
            finally { Marshal.Release(tex); Marshal.ThrowExceptionForHR(i.EndDraw()); }
        }
        // One texture that both sides can reach. Handing the pixels over directly makes the driver keep copies of the pictures.
        void Bridge(int w, int h)
        {
            if (bridge != IntPtr.Zero) Marshal.Release(bridge); bridge = IntPtr.Zero; bridgeW = bridgeH = 0;
            var d = new PadNative.TEXTURE { Width = w, Height = h, Mips = 1, Array = 1, Format = 87, Samples = 1, Usage = 3, Access = 0x10000 }; Marshal.ThrowExceptionForHR(create(device, ref d, IntPtr.Zero, out bridge)); bridgeW = w; bridgeH = h; // BGRA, staging, written by the processor
        }
        public void Rest() { canvas = null; if (bridge != IntPtr.Zero) Marshal.Release(bridge); bridge = IntPtr.Zero; bridgeW = bridgeH = 0; }
        public void Dispose() { Rest(); try { ((IDisposable)graphics).Dispose(); } catch (Exception e) { Log.Error("launchpad device", e); } Marshal.Release(context); Marshal.Release(device); }
    }

    static class PadNative
    {
        [StructLayout(LayoutKind.Sequential)] public struct BOX { public int Left, Top, Front, Right, Bottom, Back; }
        [StructLayout(LayoutKind.Sequential)] public struct TEXTURE { public int Width, Height, Mips, Array, Format, Samples, Quality, Usage, Bind, Access, Misc; }
        [StructLayout(LayoutKind.Sequential)] public struct MAPPED { public IntPtr Data; public uint Row, Depth; }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int CreateTexture2D(IntPtr device, ref TEXTURE d, IntPtr data, out IntPtr texture);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int Map(IntPtr context, IntPtr resource, uint sub, int type, uint flags, out MAPPED m);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void Unmap(IntPtr context, IntPtr resource, uint sub);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void CopySubresourceRegion(IntPtr context, IntPtr to, uint sub, uint x, uint y, uint z, IntPtr from, uint fromSub, ref BOX box);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int GetDeviceRemovedReason(IntPtr device);
        [DllImport("d3d11.dll")] public static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr software, uint flags, IntPtr levels, uint n, uint sdk, out IntPtr device, out int level, out IntPtr context);
        [DllImport("user32.dll")] public static extern IntPtr SetCapture(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SetCursor(IntPtr c);
        [DllImport("user32.dll", EntryPoint = "LoadCursorW")] public static extern IntPtr LoadCursor(IntPtr inst, int id);
        [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
        [ComImport, Guid("25297D5C-3AD4-4C9C-B5CF-E36A38512330"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface ICompositorInterop { void _ForHandle(); void _ForSwapChain(); [PreserveSig] int CreateGraphicsDevice(IntPtr device, [MarshalAs(UnmanagedType.IInspectable)] out object graphics); }
        [ComImport, Guid("FD04E6E3-FE0C-4C3C-AB19-A07601A576EE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface ICompositionDrawingSurfaceInterop { [PreserveSig] int BeginDraw(IntPtr rect, ref Guid iid, out IntPtr o, out POINT offset); [PreserveSig] int EndDraw(); }
    }
}
