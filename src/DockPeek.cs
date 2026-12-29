// The windows of a program above its icon in the Dock, as live pictures: rest the mouse on the icon, choose one. As the taskbar of Windows does it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacShell
{
    partial class DockModule
    {
        const int PeekAfter = 400, PeekNext = 160, PeekLeave = 300; // ms: to open, to go on to another icon while open, to close
        DockPeek tiles; Item tilesOf, tilesOff, restOn; int restAt, tilesIn; DispatcherTimer tilesTimer; // tilesOff: this icon has been clicked, nothing opens until the mouse leaves it
        bool Tiled { get { return tiles != null && tiles.IsOpen; } }

        void WatchTiles() { if (tilesTimer == null) tilesTimer = Timer(50, TickTiles); if (!tilesTimer.IsEnabled && Features.Active("peek")) { restOn = null; tilesTimer.Start(); } }
        void TickTiles()
        {
            int now = Environment.TickCount;
            if (stopped || !visible || !Features.Active("peek")) { CloseTiles(); tilesTimer.Stop(); return; }
            if (Carrying) return; // DockExtras.cs opens and closes them now
            if (!over && !Tiled) { restOn = tilesOff = null; tilesTimer.Stop(); return; }
            if (dragging || sizing || menu != null || notice != null || dropOn != null || pressed != null) { if (pressed == null || dragging) CloseTiles(); restOn = null; return; }
            POINT p; Native.GetCursorPos(out p); bool inside = Tiled && tiles.Holds(p); if (Tiled) tiles.Look(inside ? p : new POINT { X = int.MinValue });
            Item at = over && !inside && hovered != null && hovered.Kind == Kind.App && hovered.Wins.Count > 0 ? hovered : null;
            if (at != restOn) { restOn = at; restAt = now; if (at != tilesOff) tilesOff = null; }
            bool down = DockPeek.Pressed();
            if (!Tiled) { if (at != null && at != tilesOff && !down && unchecked(now - restAt) >= PeekAfter) ShowTiles(at); return; }
            if (inside || at == tilesOf) tilesIn = now;
            else if (at != null && at != tilesOff && unchecked(now - restAt) >= PeekNext) ShowTiles(at);
            else if (unchecked(now - tilesIn) > PeekLeave || (down && !over)) CloseTiles();
        }
        bool tilesClicked;
        void ShowTiles(Item i, bool click = false)
        {
            tilesClicked = click;
            i.Wins.RemoveAll(w => !Native.IsWindow(w.Handle)); if (i.Wins.Count == 0) { CloseTiles(); return; }
            try
            {
                if (tiles != null && tiles.Light != Theme.Light) { tiles.Dispose(); tiles = null; }
                if (tiles == null) tiles = new DockPeek(ChooseTile);
                // Above the icon at its largest, so that the way up is short.
                RECT r; Native.GetWindowRect(hwnd, out r); tilesOf = i; tilesOff = null; tilesIn = Environment.TickCount;
                tiles.Open(i.Wins, i.Rest, mon, r.Left + (int)((winW / 2 + (i.L + i.R) / 2) * unitPx), r.Bottom - (int)((Margin + PanelH - PadTop - Icon + Icon * Peak + 8) * unitPx));
                WatchTiles(); Kick();
            }
            catch (Exception e) { Log.Error("dock pictures", e); CloseTiles(); tilesOff = i; }
        }
        void ChooseTile(IntPtr h, bool close)
        {
            if (close) { Shell.Close(h); return; } // the scan that follows takes its picture away
            var i = hovered; CloseTiles(); tilesOff = i; Raise(h);
        }
        void CloseTiles() { if (tiles != null) tiles.Close(); if (tilesOf != null) { tilesOf = null; Kick(); } }
        // The windows have changed.
        void RefreshTiles()
        {
            if (!Tiled) return; if (tilesOf == null || tilesOf.Wins.Count == 0 || !apps.Contains(tilesOf)) { CloseTiles(); return; }
            try { tiles.Update(tilesOf.Wins, tilesOf.Rest); } catch (Exception e) { Log.Error("dock pictures", e); CloseTiles(); }
        }

        // Every profile of Chrome, Edge and their relatives is a program of its own for Windows: "Chrome" is the first, "Chrome.UserData.Profile2" another.
        internal static bool Profile(string aumid) { return aumid != null && aumid.IndexOf(".UserData.", StringComparison.OrdinalIgnoreCase) > 0; }
        static DockPin PinOf(Item i) { return i.Pin ?? new DockPin { Name = i.Name, Target = i.Exe, Aumid = i.Aumid, Args = i.Args, Icon = i.Icon }; }
    }

    // As in "All windows": a WPF surface without a layer, which can carry live pictures, and the blur below it. Both are kept, hidden. Never takes the focus.
    class DockPeek : IDisposable
    {
        const double High = 118, Least = 132, Most = 212, Pad = 8, Inner = 7, Head = 26, Gap = 2, Radius = 14; // units; High, Least, Most: the picture
        class Tile { public DockWin W; public IntPtr Thumb; public Rect At; public Border View; public MacText Name; }
        readonly Action<IntPtr, bool> choose; readonly SpotPlate plate; readonly DockGlass glass; readonly HwndSource source; readonly Border panel; readonly Canvas canvas = new Canvas(); readonly ScaleTransform zoom = new ScaleTransform(1, 1);
        List<Tile> tiles = new List<Tile>(); MonitorInfo mon; int cx, bottom, frames; RECT at; bool disposed; BitmapSource icon; string shape;
        public bool IsOpen { get; private set; } public readonly bool Light = Theme.Light;
        internal int Count { get { return tiles.Count; } } internal int Live { get { return tiles.Count(t => t.Thumb != IntPtr.Zero); } } internal FrameworkElement View { get { return panel; } } internal IntPtr Surface { get { return source.Handle; } }

        public DockPeek(Action<IntPtr, bool> choose)
        {
            this.choose = choose; plate = new SpotPlate();
            try
            {
                glass = DockGlass.Create(plate.Handle);
                source = new HwndSource(new HwndSourceParameters("MacShellDockWindows") { PositionX = -30000, PositionY = -30000, Width = 10, Height = 10, WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = (int)(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE) | 8 });
                source.AddHook(Proc); source.CompositionTarget.BackgroundColor = Colors.Transparent;
                var all = new MissionNative.MARGINS { L = -1, R = -1, T = -1, B = -1 }; MissionNative.DwmExtendFrameIntoClientArea(source.Handle, ref all); // per-pixel alpha
                foreach (var h in new[] { source.Handle, plate.Handle }) { int on = 1, square = 1; Native.DwmSetWindowAttribute(h, 3, ref on, 4); Native.DwmSetWindowAttribute(h, 12, ref on, 4); Native.DwmSetWindowAttribute(h, 33, ref square, 4); }
                panel = new Border { Child = canvas, CornerRadius = new CornerRadius(Radius), Background = glass != null ? Theme.Glass : Theme.Solid, BorderBrush = Theme.Rim, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, LayoutTransform = zoom, UseLayoutRounding = true };
                TextOptions.SetTextRenderingMode(panel, TextRenderingMode.Grayscale); source.RootVisual = panel;
            }
            catch { Dispose(); throw; }
        }
        static IntPtr Proc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) { if (msg == 0x21) { handled = true; return new IntPtr(3); } return IntPtr.Zero; } // WM_MOUSEACTIVATE: MA_NOACTIVATE

        internal static bool Pressed() { bool now = false; foreach (int b in new[] { 1, 2, 4 }) now |= (DockNative.GetAsyncKeyState(b) & 0x8000) != 0; return now; }
        // The window whose picture is under the mouse is shown at its place on the monitor.
        readonly WindowPeek peek = new WindowPeek(); internal WindowPeek Peek { get { return peek; } }
        public void Look(POINT p)
        {
            peek.Look(At(p));
        }
        // The window whose picture is at this point, or zero.
        public IntPtr At(POINT p)
        {
            double k = mon.Scale, x = (p.X - (double)at.Left) / k - 1, y = (p.Y - (double)at.Top) / k - 1;
            var t = tiles.FirstOrDefault(i => { double l = Canvas.GetLeft(i.View), o = Canvas.GetTop(i.View); return x >= l && x < l + i.View.Width && y >= o && y < o + i.View.Height; }); return t == null ? IntPtr.Zero : t.W.Handle;
        }
        // The gap down to the icon belongs to it, so the mouse can cross it.
        public bool Holds(POINT p) { return IsOpen && p.X >= at.Left && p.X < at.Right && p.Y >= at.Top && p.Y < at.Bottom + (int)(9 * mon.Scale); }

        public void Open(List<DockWin> list, BitmapSource icon, MonitorInfo mon, int cx, int bottom)
        {
            this.mon = mon; this.cx = cx; this.bottom = bottom; shape = null; bool first = !IsOpen; if (first) Cloak(true);
            IsOpen = true; Update(list, icon);
            if (first) { frames = 0; CompositionTarget.Rendering -= Drawn; CompositionTarget.Rendering += Drawn; } // an empty panel would flash otherwise
        }
        void Drawn(object s, EventArgs e) { if (++frames < 2) return; CompositionTarget.Rendering -= Drawn; if (IsOpen) Cloak(false); }
        void Cloak(bool on) { MissionStage.Cloak(plate.Handle, on); MissionStage.Cloak(source.Handle, on); }

        public void Update(List<DockWin> list, BitmapSource icon)
        {
            if (!IsOpen) return; list = list.Where(w => Native.IsWindow(w.Handle)).ToList();
            // Only what the arrangement depends on; a title that counts something must not rebuild everything.
            var next = new List<Tile>(); foreach (var w in list) { var t = tiles.FirstOrDefault(x => x.W.Handle == w.Handle) ?? new Tile(); t.W = w; next.Add(t); }
            foreach (var t in tiles.Except(next)) Free(t); tiles = next; this.icon = icon;
            foreach (var t in tiles) if (t.Thumb == IntPtr.Zero && MissionNative.DwmRegisterThumbnail(source.Handle, t.W.Handle, out t.Thumb) != 0) t.Thumb = IntPtr.Zero;
            var sizes = tiles.Select(Ratio).ToList(); string now = string.Join(" ", tiles.Select((t, n) => t.W.Handle + ":" + sizes[n].ToString("0.00"))) + (icon == null ? "" : "i");
            if (now != shape) { shape = now; Lay(sizes); }
            foreach (var t in tiles) { string s = Native.Text(t.W.Handle); if (s.Length == 0) s = t.W.Title; if (t.Name.Text != s) { t.Name.Text = s; AutomationProperties.SetName(t.View, s); } }
        }
        static double Ratio(Tile t) { SIZE z; return t.Thumb == IntPtr.Zero || MissionNative.DwmQueryThumbnailSourceSize(t.Thumb, out z) != 0 || z.W < 8 || z.H < 8 ? 1.6 : z.W / (double)z.H; }

        // Rows of tiles, as many in a row as the monitor holds.
        void Lay(List<double> ratios)
        {
            double k = mon.Scale, max = mon.Bounds.Width / k - 24 - 2 * Pad, shrink = 1; var rows = new List<List<int>>(); double tall = 0, wide = 0; double[] w = null;
            for (; ; shrink -= 0.1)
            {
                w = ratios.Select(r => Math.Round(Math.Max(Least, Math.Min(Most, r * High)) * shrink) + 2 * Inner).ToArray(); rows.Clear(); double x = 0;
                for (int n = 0; n < w.Length; n++) { if (rows.Count == 0 || x + w[n] > max) { rows.Add(new List<int>()); x = 0; } rows[rows.Count - 1].Add(n); x += w[n] + Gap; }
                tall = Math.Round(High * shrink) + Head + 2 * Inner; if (shrink < 0.55 || rows.Count * (tall + Gap) + 2 * Pad < (bottom - mon.Bounds.Top) / k - 40) break;
            }
            foreach (var r in rows) { double sum = (r.Count - 1) * Gap; foreach (int n in r) sum += w[n]; wide = Math.Max(wide, sum); } canvas.Children.Clear();
            for (int j = 0; j < rows.Count; j++)
            {
                double x = Pad + Math.Round((wide - rows[j].Sum(n => w[n]) - (rows[j].Count - 1) * Gap) / 2), y = Pad + j * (tall + Gap);
                foreach (int n in rows[j])
                {
                    var t = tiles[n]; double pw = w[n] - 2 * Inner, ph = tall - Head - 2 * Inner; Build(t, w[n], tall, pw, ph); Canvas.SetLeft(t.View, x); Canvas.SetTop(t.View, y); canvas.Children.Add(t.View);
                    double fit = Math.Min(pw / ratios[n], ph) * ratios[n], fh = fit / ratios[n]; t.At = new Rect(x + Inner + (pw - fit) / 2 + 1, y + Inner + Head + (ph - fh) / 2 + 1, fit, fh); x += w[n] + Gap; // 1: the outline
                }
            }
            panel.Width = wide + 2 * Pad + 2; panel.Height = rows.Count * (tall + Gap) - Gap + 2 * Pad + 2;
            double unit = k / source.CompositionTarget.TransformToDevice.M11; zoom.ScaleX = zoom.ScaleY = unit;
            int pxW = (int)Math.Round(panel.Width * k), pxH = (int)Math.Round(panel.Height * k), edge = (int)(8 * k);
            at.Left = Math.Max(mon.Bounds.Left + edge, Math.Min(mon.Bounds.Right - edge - pxW, cx - pxW / 2)); at.Top = bottom - pxH; at.Right = at.Left + pxW; at.Bottom = bottom;
            Native.SetWindowPos(source.Handle, Native.HWND_TOPMOST, at.Left, at.Top, pxW, pxH, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW); panel.UpdateLayout();
            if (glass != null) glass.Shape(0, pxW, pxH, Radius * k); Native.SetWindowPos(plate.Handle, source.Handle, at.Left, at.Top, pxW, pxH, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            foreach (var t in tiles) if (t.Thumb != IntPtr.Zero)
            {
                var p = new MissionNative.THUMB { Flags = 1 | 4 | 8, Opacity = 255, Visible = 1 }; p.Dest.Left = (int)Math.Round(t.At.Left * k); p.Dest.Top = (int)Math.Round(t.At.Top * k); p.Dest.Right = (int)Math.Round(t.At.Right * k); p.Dest.Bottom = (int)Math.Round(t.At.Bottom * k);
                if (MissionNative.DwmUpdateThumbnailProperties(t.Thumb, ref p) != 0) { MissionNative.DwmUnregisterThumbnail(t.Thumb); t.Thumb = IntPtr.Zero; }
            }
        }
        void Build(Tile t, double w, double h, double pw, double ph)
        {
            IntPtr me = t.W.Handle; string name = t.Name == null ? "" : t.Name.Text;
            t.Name = new MacText { Text = name, FontFamily = Theme.Font, FontSize = 12.5, Foreground = Theme.Text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(23, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            var small = new Image { Source = icon, Width = 17, Height = 17, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center }; RenderOptions.SetBitmapScalingMode(small, BitmapScalingMode.HighQuality);
            var cross = MenuBarModule.Glyph("\uE8BB", 9); cross.HorizontalAlignment = HorizontalAlignment.Center;
            var shut = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Theme.Hover, Child = cross, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden }; AutomationProperties.SetName(shut, "Закрыть окно");
            var head = new Grid { Height = Head - 5, VerticalAlignment = VerticalAlignment.Top }; head.Children.Add(small); head.Children.Add(t.Name); head.Children.Add(shut);
            // The icon is only seen where Windows has no picture; the live one lies over it.
            var none = new Image { Source = icon, Width = 44, Height = 44 }; RenderOptions.SetBitmapScalingMode(none, BitmapScalingMode.HighQuality);
            var bed = new Border { Width = pw, Height = ph, VerticalAlignment = VerticalAlignment.Bottom, Background = t.Thumb == IntPtr.Zero ? (Brush)Theme.Card : Brushes.Transparent, CornerRadius = new CornerRadius(5), Child = t.Thumb == IntPtr.Zero ? none : null };
            var g = new Grid(); g.Children.Add(head); g.Children.Add(bed);
            var v = t.View = new Border { Width = w, Height = h, Padding = new Thickness(Inner), CornerRadius = new CornerRadius(9), Background = Brushes.Transparent, Child = g }; AutomationProperties.SetName(v, name);
            var text = t.Name; v.MouseEnter += delegate { v.Background = Theme.Hover; shut.Visibility = Visibility.Visible; text.Margin = new Thickness(23, 0, 24, 0); }; v.MouseLeave += delegate { v.Background = Brushes.Transparent; shut.Visibility = Visibility.Hidden; text.Margin = new Thickness(23, 0, 0, 0); };
            shut.MouseEnter += delegate { shut.Background = Theme.Pressed; }; shut.MouseLeave += delegate { shut.Background = Theme.Hover; };
            shut.MouseLeftButtonUp += delegate (object s, MouseButtonEventArgs e) { e.Handled = true; choose(me, true); };
            v.MouseLeftButtonUp += delegate { choose(me, false); }; v.MouseDown += delegate { v.Background = Theme.Pressed; };
            v.MouseUp += delegate (object s, MouseButtonEventArgs e) { v.Background = Theme.Hover; if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; choose(me, true); } }; // as in Windows
        }
        static void Free(Tile t) { if (t.Thumb != IntPtr.Zero) MissionNative.DwmUnregisterThumbnail(t.Thumb); t.Thumb = IntPtr.Zero; }
        public void Close()
        {
            if (!IsOpen) return; IsOpen = false; peek.Hide(); CompositionTarget.Rendering -= Drawn; foreach (var t in tiles) Free(t); tiles.Clear(); canvas.Children.Clear();
            Native.ShowWindow(source.Handle, Native.SW_HIDE); Native.ShowWindow(plate.Handle, Native.SW_HIDE);
        }
        public void Dispose() { if (disposed) return; disposed = true; try { Close(); } catch (Exception e) { Log.Error("dock pictures", e); } peek.Dispose(); if (glass != null) glass.Dispose(); plate.DestroyHandle(); if (source != null) source.Dispose(); }
    }
}
