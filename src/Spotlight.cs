// The search field, like Spotlight: programs, files, Windows settings, a calculator and, as the last line, the web.
// Nothing that is typed leaves this PC or gets into the log; only choosing the last line opens the browser.
// Two windows: SpotGlass (blur, clicks go through it) and above it a WPF window with everything else. Both are kept, hidden.
using System;
using System.Collections.Generic;
using System.Data.OleDb;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacShell
{
    public class SpotlightModule : IModule
    {
        static SpotlightModule current;
        SpotWindow window; DispatcherTimer prewarm; bool stopped;

        // ---------------------------------------------------------------- for the other modules, UI thread only
        public static bool IsOpen { get { return current != null && current.window != null && current.window.IsOpen; } }
        public static void Toggle() { var m = current; if (m != null) m.Guard(m.ToggleNow); }
        public static void Dismiss() { var m = current; if (m != null && m.window != null) m.Guard(delegate { m.window.Close(false); }); }

        public void Start()
        {
            current = this; AppIndex.Acquire(); AppIndex.Changed += OnApps; Shell.DisplaysChanged += Hide; Shell.FullscreenChanged += OnFullscreen; Features.Changed += OnFeatures;
            // Making the windows takes longer than the field may need to appear.
            prewarm = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(2) }; prewarm.Tick += delegate { prewarm.Stop(); Guard(Make); }; prewarm.Start();
        }
        public void Stop()
        {
            if (stopped) return; stopped = true; if (current == this) current = null;
            prewarm.Stop(); Features.Changed -= OnFeatures; AppIndex.Changed -= OnApps; Shell.DisplaysChanged -= Hide; Shell.FullscreenChanged -= OnFullscreen;
            if (window != null) try { window.Dispose(); } catch (Exception e) { Log.Error("search stop", e); } window = null;
            AppIndex.Release();
        }
        void Guard(Action a) { try { a(); } catch (Exception e) { Log.Error("search", e); try { if (window != null) window.Dispose(); } catch { } window = null; } }
        void Make() { if (window == null) window = new SpotWindow(); }
        void OnFeatures() { if (window == null || window.Light == Theme.Light) return; Guard(delegate { var w = window; window = null; w.Dispose(); }); if (!prewarm.IsEnabled) prewarm.Start(); }
        void ToggleNow()
        {
            Make(); if (window.IsOpen) { window.Close(true); return; } if (window.JustClosed) return; // this very click has closed it
            if (MissionModule.IsOpen) MissionModule.Toggle(); LaunchpadModule.Dismiss(); NotesModule.Dismiss(); window.Open(); AppIndex.Refresh();
        }
        void OnApps() { if (IsOpen) Guard(window.Again); }
        void Hide() { if (IsOpen) Guard(delegate { window.Close(false); }); }
        void OnFullscreen() { if (IsOpen && Shell.IsFullscreen(window.Monitor)) Hide(); }
    }

    // One line of the results.
    class SpotHit
    {
        public string Group, Key, Title, Detail, File; public Action Run; public ImageSource Icon; public string Glyph; public Color Colour; public bool Auto = true; // Auto: may be chosen without the user pointing at it
        public Border Row; public MacText Name, More; public Border Place;
    }

    class SpotWindow : IDisposable
    {
        const double Wide = 680, Field = 58, Radius = Theme.PanelRadius, Pad = 44, ListMax = 470; // Pad: room for the shadow
        readonly Window win; readonly IntPtr hwnd; readonly SpotPlate plate; readonly DockGlass glass; readonly ScaleTransform zoom = new ScaleTransform(1, 1);
        readonly TextBox box; readonly MacText hint; readonly StackPanel list = new StackPanel { Margin = new Thickness(8, 2, 8, 8) }; readonly ScrollViewer scroll; readonly Border panel, line; readonly SpotShadow shadow;
        readonly DispatcherTimer watch; readonly SpotFiles files = new SpotFiles();
        List<SpotHit> hits = new List<SpotHit>(), found = new List<SpotHit>(); int selected = -1, serial, shownAt, away, frames; bool moved, focused, hidden = true, disposed, searching, noIndex; IntPtr before; bool held, suppress; int released; double height;
        public bool IsOpen { get; private set; } public MonitorInfo Monitor { get; private set; }
        public bool JustClosed { get { return suppress && (held || unchecked(Environment.TickCount - released) < 250); } }
        internal static double LastOpen; readonly Stopwatch opening = new Stopwatch(); // for the tests
        internal readonly bool Light = Theme.Light;                 // what it was made for

        public SpotWindow()
        {
            plate = new SpotPlate(); glass = DockGlass.Create(plate.Handle);
            box = new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Theme.Text, CaretBrush = Theme.Accent, SelectionBrush = Theme.Accent, FontFamily = Theme.Font, FontSize = 23, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 200, ContextMenu = null, Padding = new Thickness(0), FocusVisualStyle = null, IsUndoEnabled = true };
            System.Windows.Automation.AutomationProperties.SetName(box, "Поиск");
            hint = new MacText { Text = "Поиск программ, файлов и параметров", FontFamily = Theme.Font, FontSize = 23, Foreground = Theme.SubText, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0), IsHitTestVisible = false };
            var row = new Grid { Height = Field, Margin = new Thickness(18, 0, 18, 0) }; row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) }); row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new MacText { Text = "\uE721", FontFamily = Theme.Icons, FontSize = 21, Foreground = Theme.SubText, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(hint, 1); Grid.SetColumn(box, 1); row.Children.Add(hint); row.Children.Add(box);
            line = new Border { Height = 1, Background = Theme.Rule, Visibility = Visibility.Collapsed };
            scroll = new ScrollViewer { Content = list, MaxHeight = ListMax, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
            var all = new StackPanel(); all.Children.Add(row); all.Children.Add(line); all.Children.Add(scroll);
            // Over the blur a tint is enough; without it the panel must be readable by itself.
            panel = new Border { Child = all, Width = Wide, CornerRadius = new CornerRadius(Radius), Background = glass != null ? Theme.Glass : Theme.Solid, BorderBrush = Theme.Rim, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top };
            shadow = new SpotShadow(Radius) { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
            var root = new Grid { Margin = new Thickness(Pad), LayoutTransform = null, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; root.Children.Add(shadow); root.Children.Add(panel);
            var outer = new Grid { LayoutTransform = zoom }; outer.Children.Add(root);
            win = new Window { Title = "Поиск MacShell", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Content = outer, UseLayoutRounding = true, Width = 10, Height = 10, Left = -32000, Top = -32000 };
            TextOptions.SetTextRenderingMode(win, TextRenderingMode.Grayscale); hwnd = new WindowInteropHelper(win).EnsureHandle();
            Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64() | Native.WS_EX_TOOLWINDOW)); int on = 1; foreach (var h in new[] { hwnd, plate.Handle }) Native.DwmSetWindowAttribute(h, 3, ref on, 4); // no transitions
            HwndSource.FromHwnd(hwnd).AddHook(Proc);
            box.TextChanged += delegate { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; if (IsOpen) { moved = false; Find(); } };
            win.PreviewKeyDown += OnKey; panel.SizeChanged += delegate { Fit(); };
            win.Deactivated += delegate { if (IsOpen && focused && unchecked(Environment.TickCount - shownAt) > 300) Close(false); };
            watch = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) }; watch.Tick += delegate { Watch(); };
            files.Warm();
        }
        IntPtr Proc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) { if (msg == 0x10 && !disposed) { handled = true; Close(true); } return IntPtr.Zero; } // WM_CLOSE, also Alt+F4: the window is used again

        // ---------------------------------------------------------------- open and close
        public void Open()
        {
            opening.Restart(); var all = MonitorInfo.All().Where(m => !Shell.IsFullscreen(m)).ToList(); POINT p; Native.GetCursorPos(out p);
            var mon = all.FirstOrDefault(m => p.X >= m.Bounds.Left && p.X < m.Bounds.Right && p.Y >= m.Bounds.Top && p.Y < m.Bounds.Bottom) ?? all.FirstOrDefault(m => m.Primary) ?? all.FirstOrDefault(); if (mon == null) return;
            Monitor = mon; before = Native.GetForegroundWindow(); IsOpen = true; focused = moved = false; away = 0; shownAt = Environment.TickCount; suppress = false;
            MissionStage.Cloak(hwnd, true); MissionStage.Cloak(plate.Handle, true); // it would show the picture from the last time
            box.Text = ""; found.Clear(); noIndex = false; Show(new List<SpotHit>());
            var b = mon.Bounds; double k = mon.Scale; int w = (int)Math.Ceiling((Wide + 2 * Pad) * k), h = (int)Math.Ceiling((Field + ListMax + 14 + 2 * Pad) * k), x = b.Left + (int)Math.Round((b.Width - Wide * k) / 2), y = b.Top + (int)Math.Round(b.Height * 0.2);
            if (y + h - Pad * k > b.Bottom) y = Math.Max(b.Top, b.Bottom - h + (int)(Pad * k)); origin = new POINT { X = x, Y = y };
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x - (int)Math.Round(Pad * k), y - (int)Math.Round(Pad * k), w, h, Native.SWP_NOACTIVATE);
            double unit = k / HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice.M11; zoom.ScaleX = zoom.ScaleY = unit; // WPF may already count in the pixels of that monitor
            win.Show(); win.UpdateLayout(); height = 0; Fit();
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); Native.SetWindowPos(plate.Handle, hwnd, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            Native.SetForegroundWindow(hwnd); box.Focus(); foreach (int key in Buttons) DockNative.GetAsyncKeyState(key); // forget earlier presses
            hidden = true; frames = 0; CompositionTarget.Rendering -= Drawn; CompositionTarget.Rendering += Drawn; watch.Start(); files.Warm();
        }
        POINT origin, rest; static readonly int[] Buttons = { 1, 2, 4 };
        void Drawn(object s, EventArgs e) { if (++frames >= 2) Reveal(); }
        void Reveal()
        {
            CompositionTarget.Rendering -= Drawn; if (!hidden || !IsOpen) return; hidden = false;
            MissionStage.Cloak(plate.Handle, false); MissionStage.Cloak(hwnd, false); LastOpen = opening.Elapsed.TotalMilliseconds; Keyboard.Focus(box);
        }
        public void Close(bool giveBack)
        {
            if (!IsOpen) return; IsOpen = false; serial++; CompositionTarget.Rendering -= Drawn;
            if (giveBack && Native.GetForegroundWindow() == hwnd && Native.IsWindow(before) && Native.IsWindowVisible(before) && !Native.IsIconic(before)) Native.SetForegroundWindow(before);
            win.Hide(); Native.ShowWindow(plate.Handle, Native.SW_HIDE); box.Text = ""; found.Clear(); Show(new List<SpotHit>()); files.Rest(); if (!held) watch.Stop();
        }
        void Watch()
        {
            if (hidden && IsOpen && unchecked(Environment.TickCount - shownAt) > 120) Reveal();
            bool now = Buttons.Any(k => (DockNative.GetAsyncKeyState(k) & 0x8000) != 0);
            if (held && !now) { held = false; released = Environment.TickCount; if (!IsOpen) watch.Stop(); return; }
            if (!IsOpen) return;
            if (now && !held)
            {
                held = true; POINT p; Native.GetCursorPos(out p); double k = Monitor.Scale;
                if (p.X < origin.X || p.Y < origin.Y || p.X >= origin.X + Wide * k || p.Y >= origin.Y + height) { suppress = true; Close(false); return; } // the bar and the Dock never take the focus, so this is the only sign
            }
            if (MissionModule.IsOpen || LaunchpadModule.IsOpen) { Close(false); return; }
            IntPtr f = Native.GetForegroundWindow(); if (f == hwnd) { focused = true; away = 0; return; }
            if (!focused && (f == before || f == IntPtr.Zero)) { if (unchecked(Environment.TickCount - shownAt) >= 1500) Close(false); away = 0; return; }
            if (++away >= (f == IntPtr.Zero ? 24 : 4)) Close(false);
        }
        // The blur follows the size of the panel.
        void Fit()
        {
            if (!IsOpen) return; double k = Monitor.Scale, h = Math.Round(panel.ActualHeight * k), w = Math.Round(Wide * k); shadow.Fit(Wide, panel.ActualHeight); if (h == height || h < 1) return; height = h;
            Native.SetWindowPos(plate.Handle, IntPtr.Zero, origin.X, origin.Y, (int)w, (int)h, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER); if (glass != null) glass.Shape(0, w, h, Radius * k);
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true; try { Close(false); } catch (Exception e) { Log.Error("search", e); }
            watch.Stop(); CompositionTarget.Rendering -= Drawn; files.Stop(); if (glass != null) glass.Dispose(); plate.DestroyHandle(); win.Close();
        }

        // ---------------------------------------------------------------- results
        public void Again() { if (IsOpen && box.Text.Trim().Length > 0) Find(); }
        void Find()
        {
            string q = box.Text.Trim(); int n = ++serial; if (q.Length == 0) { found.Clear(); Show(new List<SpotHit>()); return; }
            searching = AsksFiles(q); if (!searching) found.Clear(); Collect(q);
            if (searching) files.Find(q, delegate (List<SpotHit> l, bool failed)
            {
                if (n != serial || !IsOpen) return; searching = false; noIndex = failed; found = l; Collect(q);
                files.Icons(l, (int)Math.Round(28 * Monitor.Scale), delegate { if (n == serial && IsOpen) foreach (var h in l) if (h.Place != null && h.Icon != null) h.Place.Child = Picture(h); });
            });
        }
        // Programs first, unless a setting or a file is clearly nearer: the order of the groups stays the same, so nothing jumps.
        void Collect(string q) { Show(Gather(q, found, searching, noIndex)); }
        // Also for the menu of the Windows key. found: the files so far; searching: more are coming; noIndex: Windows did not answer.
        internal static List<SpotHit> Gather(string q, List<SpotHit> found, bool searching, bool noIndex)
        {
            var l = new List<SpotHit>(); double value;
            if (SpotCalc.Try(q, out value))
            {
                string s = SpotCalc.Show(value);
                l.Add(new SpotHit { Group = "Калькулятор", Key = "=", Title = s, Detail = "Enter — скопировать результат", Glyph = "\uE8EF", Colour = Color.FromRgb(0xFF, 0x9F, 0x0A), Run = delegate { try { System.Windows.Forms.Clipboard.SetDataObject(s.Replace("\u00A0", ""), true, 5, 40); } catch (ExternalException e) { Log.Write("search: the clipboard is busy " + e.ErrorCode); } } });
            }
            foreach (var a in AppIndex.Find(q, 6)) { var x = a; l.Add(new SpotHit { Group = "Программы", Key = "a:" + a.Id, Title = a.Name, Detail = a.Note, Icon = a.Small, Glyph = "\uE71D", Colour = Color.FromRgb(0x63, 0x63, 0x66), File = a.IsFile ? a.Target : null, Run = delegate { AppIndex.Launch(x); } }); }
            l.AddRange(SpotSettings.Find(q, 4)); if (q.Length >= 2) { foreach (var h in found) h.Auto = !searching; l.AddRange(found); } // until the answer comes these are the files of the previous text: Enter must not open them
            // Files that are not in the index cannot be found here; say where to change that.
            if (q.Length >= 2 && !searching && found.Count == 0 && l.All(h => h.Key != "=")) l.Add(new SpotHit { Group = "Файлы и папки", Key = "index", Title = noIndex ? "Индекс Windows не отвечает" : "В индексе Windows ничего не найдено", Detail = "Настроить индекс", Glyph = "\uE8B7", Colour = Color.FromRgb(0x63, 0x63, 0x66), Auto = false, Run = delegate { AppIndex.Do("Параметры индексирования", delegate { Native.Open("control.exe", "/name Microsoft.IndexingOptions", null); }); } });
            bool ya = Features.Config.Engine == "yandex"; string url = (ya ? "https://yandex.ru/search/?text=" : "https://www.google.com/search?q=") + Uri.EscapeDataString(q);
            l.Add(new SpotHit { Group = "Интернет", Key = "web", Title = "Искать «" + q + "» в " + (ya ? "Яндексе" : "Google"), Glyph = "\uE774", Colour = Color.FromRgb(0x0A, 0x84, 0xFF), Auto = false, Run = delegate { AppIndex.Do("поиск в интернете", delegate { Native.Open(url, null, null); }); } });
            return l;
        }
        // A sum is not a file name, but 2024-05 can be one.
        internal static bool AsksFiles(string q) { double sum; return q.Length >= 2 && (!SpotCalc.Try(q, out sum) || Regex.IsMatch(q, @"^\d{1,4}([-.:/]\d{1,2}){1,2}$")); }
        void Show(List<SpotHit> l)
        {
            string was = moved && selected >= 0 && selected < hits.Count ? hits[selected].Key : null; hits = l; list.Children.Clear(); string group = null; Native.GetCursorPos(out rest);
            for (int i = 0; i < l.Count; i++)
            {
                var h = l[i]; int n = i; if (h.Group != group) { list.Children.Add(Head(h.Group, group == null)); group = h.Group; }
                list.Children.Add(Line(h, Run));
                h.Row.MouseMove += delegate { POINT p; Native.GetCursorPos(out p); if (p.X == rest.X && p.Y == rest.Y) return; rest = p; moved = true; Select(n, false); }; // a row can also appear under a resting mouse
            }
            line.Visibility = scroll.Visibility = l.Count > 0 ? Visibility.Visible : Visibility.Collapsed; int at = was == null ? -1 : l.FindIndex(h => h.Key == was); if (at < 0) moved = false;
            selected = -1; Select(at >= 0 ? at : l.FindIndex(h => h.Auto), at >= 0); if (at < 0) scroll.ScrollToTop();
        }
        internal static MacText Head(string text, bool first) { return new MacText { Text = text, FontFamily = Theme.Font, FontSize = Theme.CaptionSize, FontWeight = FontWeights.SemiBold, Foreground = Theme.SubText, Margin = new Thickness(10, first ? 6 : 10, 0, 4) }; }
        internal static Border Line(SpotHit h, Action<SpotHit, bool> run)
        {
                var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MaxWidth = 470 }); g.ColumnDefinitions.Add(new ColumnDefinition());
                h.Place = new Border { Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = Picture(h) }; g.Children.Add(h.Place);
                h.Name = new MacText { Text = h.Title, FontFamily = Theme.Font, FontSize = h.Key == "=" ? 19 : 14, FontWeight = h.Key == "=" ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Theme.Text, VerticalAlignment = VerticalAlignment.Center, TipWhenTrimmed = true, TextTrimming = TextTrimming.CharacterEllipsis }; Grid.SetColumn(h.Name, 1); g.Children.Add(h.Name);
                h.More = new MacText { Text = h.Detail ?? "", FontFamily = Theme.Font, FontSize = Theme.CaptionSize, Foreground = Theme.SubText, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, TipWhenTrimmed = true, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(16, 1, 0, 0) }; Grid.SetColumn(h.More, 2); g.Children.Add(h.More);
                // The breadcrumb can already be shortened before WPF measures it.
                if (h.File != null && h.More.Text.Contains(" › … › ")) { h.More.TipWhenTrimmed = false; h.More.ToolTip = h.File; }
                h.Row = new Border { Child = g, Height = h.Key == "=" ? 46 : 38, CornerRadius = new CornerRadius(Theme.ControlRadius), Padding = new Thickness(9, 0, 12, 0), Background = Brushes.Transparent };
                // Each refresh makes new rows. Only the row pressed for this query may accept the release.
                var row = h.Row; var icon = h.Place; row.MouseLeftButtonDown += delegate { if (row.CaptureMouse()) icon.Opacity = Theme.PressOpacity; }; row.LostMouseCapture += delegate { icon.Opacity = 1; };
                row.MouseLeftButtonUp += delegate { if (!row.IsMouseCaptured) return; row.ReleaseMouseCapture(); if (row.IsVisible && row.Parent != null && new Rect(row.RenderSize).Contains(Mouse.GetPosition(row)) && row == h.Row) run(h, (Keyboard.Modifiers & ModifierKeys.Control) != 0); };
                return row;
        }
        internal static void Paint(SpotHit h, bool on) { h.Row.Background = on ? (Brush)Theme.Selection : Brushes.Transparent; h.Name.Foreground = on ? Theme.OnAccent : (SolidColorBrush)Theme.Text; h.More.Foreground = on ? Theme.OnAccent : (SolidColorBrush)Theme.SubText; }
        internal static FrameworkElement Picture(SpotHit h)
        {
            if (h.Icon != null) { var i = new Image { Source = h.Icon, Width = 28, Height = 28 }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); return i; }
            if (h.Glyph == null) return null; var c = h.Colour; var up = Color.FromRgb((byte)Math.Min(255, c.R + 26), (byte)Math.Min(255, c.G + 26), (byte)Math.Min(255, c.B + 26));
            return new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(6.5), Background = new LinearGradientBrush(up, c, 90), Child = new MacText { Text = h.Glyph, FontFamily = Theme.Icons, FontSize = 14, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        }
        void Select(int i, bool show)
        {
            if (i == selected) return; if (selected >= 0 && selected < hits.Count) Paint(hits[selected], false);
            selected = i; if (i < 0) return; var h = hits[i]; Paint(h, true); if (show) { if (i == 0) scroll.ScrollToTop(); else h.Row.BringIntoView(); }
        }
        void OnKey(object s, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0; Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape) { e.Handled = true; Close(true); }
            else if (key == Key.Down || (key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None)) { e.Handled = true; if (hits.Count > 0) { moved = true; Select(Math.Min(hits.Count - 1, selected + 1), true); } }
            else if (key == Key.Up || key == Key.Tab) { e.Handled = true; if (selected > 0) { moved = true; Select(selected - 1, true); } }
            else if (key == Key.Enter) { e.Handled = true; if (selected >= 0 && selected < hits.Count) Run(hits[selected], ctrl); }
        }
        void Run(SpotHit h, bool reveal)
        {
            if (reveal) { if (h.File == null) { System.Media.SystemSounds.Beep.Play(); return; } AppIndex.Reveal(h.File); Close(false); return; }
            h.Run(); Close(h.Key == "="); // after the calculator the user goes on where he was
        }

        // ---------------------------------------------------------------- for the tests
        internal FrameworkElement Face { get { return (FrameworkElement)win.Content; } }
        internal void Type(string s) { box.Text = s; } internal IntPtr Handle { get { return hwnd; } } internal List<SpotHit> Hits { get { return hits; } } internal bool Busy { get { return searching; } } internal IntPtr Plate { get { return plate.Handle; } }
        internal void Pretend(string q, List<SpotHit> f) { found = f; searching = false; box.Text = q; Collect(q); }
    }

    // The window under the panel: nothing but blur, clicks go through.
    class SpotPlate : System.Windows.Forms.NativeWindow
    {
        public SpotPlate()
        {
            // no-activate, no redirection bitmap, layered + transparent (click-through), tool window, topmost
            CreateHandle(new System.Windows.Forms.CreateParams { Caption = "MacShellSearchBack", Width = 10, Height = 10, Style = unchecked((int)0x80000000), ExStyle = 0x08000000 | 0x00200000 | 0x00080000 | 0x20 | 0x80 | 8 });
            DockNative.SetLayeredWindowAttributes(Handle, 0, 255, 2);
        }
    }

    // A soft shadow around the panel only: an ordinary one would also darken the glass inside it.
    class SpotShadow : FrameworkElement
    {
        readonly double radius; double w, h; public SpotShadow(double r) { radius = r; IsHitTestVisible = false; Width = Height = 0; }
        public void Fit(double width, double height) { if (w == width && h == height) return; w = width; h = height; InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            if (w < 1 || h < 1) return; var hole = new RectangleGeometry(new Rect(0.5, 0.5, w - 1, h - 1), radius, radius);
            dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-60, -60, w + 120, h + 120)), hole));
            // A light panel already separates from the desktop. Keep the same falloff with less black.
            double strength = Theme.Pick(1.0, 0.70);
            for (int i = 0; i < 15; i++) { double d = i * 2.4; dc.DrawRoundedRectangle(Theme.Frozen((byte)Math.Round((9 - i * 0.55) * strength), 0, 0, 0), null, new Rect(-d, -d + 7, w + 2 * d, h + 2 * d), radius + d, radius + d); }
            dc.Pop();
        }
    }

    // ==================================================================== files, from the index of Windows
    // The index holds what the user has let it hold. It is asked on its own thread, so a slow answer never holds up typing.
    class SpotFiles
    {
        readonly DockWorker worker = new DockWorker(); readonly Dispatcher ui = Dispatcher.CurrentDispatcher; OleDbConnection db; volatile int last; DateTime failed; readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        internal static double LastMs;
        public void Warm() { worker.Post(delegate { try { Db(); } catch (Exception e) { Fail(e); } }); }
        public void Rest() { last++; worker.Post(Drop); }
        public void Stop() { last++; worker.Post(Drop); worker.Stop(); }
        void Drop() { if (db != null) try { db.Dispose(); } catch { } db = null; icons.Clear(); }
        OleDbConnection Db() { if (db == null) { var c = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';OLE DB Services=-4"); try { c.Open(); } catch { c.Dispose(); throw; } db = c; } return db; }
        void Fail(Exception e) { Drop(); if ((DateTime.UtcNow - failed).TotalMinutes > 10) Log.Write("search: the Windows index does not answer: " + e.GetType().Name + " " + e.HResult.ToString("X8")); failed = DateTime.UtcNow; } // never the text: it holds the query

        public void Find(string q, Action<List<SpotHit>, bool> done)
        {
            int n = ++last;
            worker.Post(delegate
            {
                if (n != last) return; var l = new List<SpotHit>(); bool bad = false; var w = Stopwatch.StartNew();
                try { l = Ask(q, 6); } catch (Exception e) { Fail(e); try { l = Ask(q, 6); } catch (Exception x) { Fail(x); bad = true; } } // the service may have been restarted
                LastMs = w.Elapsed.TotalMilliseconds; if (n == last) ui.BeginInvoke(new Action(delegate { done(l, bad); }));
            });
        }
        // Every word must begin a word of the name. Both keyboard layouts.
        internal static string Where(string q)
        {
            Func<string, string> all = s => { var w = Regex.Matches(s, @"[\p{L}\p{N}]+").Cast<Match>().Select(m => m.Value).Take(8).ToArray(); return w.Length == 0 ? null : "(" + string.Join(" AND ", w.Select(x => "\"" + x + "*\"")) + ")"; };
            string a = all(q), b = q.Trim().Length >= 3 ? all(AppText.Swap(q)) : null; if (a == null) return null; return b == null || b == a ? a : a + " OR " + b;
        }
        List<SpotHit> Ask(string q, int max)
        {
            var l = new List<SpotHit>(); string where = Where(q); if (where == null) return l; var rows = new List<Tuple<string, DateTime, bool>>();
            string sql = "SELECT TOP 400 System.ItemUrl, System.DateModified, System.ItemType FROM SystemIndex WHERE SCOPE='file:' AND CONTAINS(System.ItemNameDisplay, '" + where + "') ORDER BY System.DateModified DESC";
            using (var c = new OleDbCommand(sql, Db()) { CommandTimeout = 5 }) using (var r = c.ExecuteReader())
                while (r.Read()) { string u = r[0] as string; if (u == null || !u.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) continue; rows.Add(Tuple.Create(u.Substring(5).TrimStart('/').Replace('/', '\\'), r[1] is DateTime ? (DateTime)r[1] : DateTime.MinValue, (r[2] as string) == "Directory")); }
            string norm = AppText.Norm(q), swap = AppText.Norm(AppText.Swap(q));
            Func<string, int> score = f => { string s = AppText.Norm(Path.GetFileNameWithoutExtension(f)); return s == norm || s == swap ? 0 : s.StartsWith(norm, StringComparison.Ordinal) ? 1 : s.StartsWith(swap, StringComparison.Ordinal) ? 2 : 3; };
            foreach (var x in rows.Where(t => !Hidden(t.Item1)).OrderBy(t => score(t.Item1)).ThenByDescending(t => t.Item2))
            {
                string f = x.Item1; bool dir = x.Item3; if (!(dir ? Directory.Exists(f) : File.Exists(f))) continue; // the index can be behind
                l.Add(new SpotHit { Group = "Файлы и папки", Key = "f:" + f, Title = Path.GetFileName(f), Detail = Short(Path.GetDirectoryName(f)), File = f, Glyph = dir ? "\uE8B7" : "\uE8A5", Colour = Color.FromRgb(0x63, 0x63, 0x66), Run = delegate { AppIndex.Do("файл", delegate { Native.Open(f, null, Path.GetDirectoryName(f)); }); } });
                if (l.Count == max) break;
            }
            return l;
        }
        // Shortcuts of the Start menu are programs and already in their group; the rest are files that programs keep for themselves.
        static bool Hidden(string f) { return f.IndexOf("\\AppData\\", StringComparison.OrdinalIgnoreCase) >= 0 || f.IndexOf("\\Start Menu\\", StringComparison.OrdinalIgnoreCase) >= 0 || f.IndexOf("\\$Recycle.Bin\\", StringComparison.OrdinalIgnoreCase) >= 0 || f.IndexOf("\\node_modules\\", StringComparison.OrdinalIgnoreCase) >= 0 || f.IndexOf("\\.git\\", StringComparison.OrdinalIgnoreCase) >= 0; }
        static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        static string Short(string dir)
        {
            if (dir == null) return ""; if (dir.StartsWith(Home + "\\", StringComparison.OrdinalIgnoreCase)) dir = dir.Substring(Home.Length + 1); var p = dir.TrimEnd('\\').Split('\\');
            return p.Length <= 3 ? string.Join(" › ", p) : p[0] + " › … › " + p[p.Length - 2] + " › " + p[p.Length - 1];
        }
        // Programs get the common shape; documents keep their own look, as on a Mac.
        public void Icons(List<SpotHit> l, int px, Action done)
        {
            int n = last;
            worker.Post(delegate
            {
                foreach (var h in l)
                {
                    if (n != last) return; ImageSource i; string ext = Path.GetExtension(h.File);
                    if (!icons.TryGetValue(h.File, out i)) { bool app = ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) || ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase); i = app ? DockIcons.App(new List<string> { h.File }, IntPtr.Zero, px, px)[0] : MacShell.Icons.Load(h.File, px, 4); if (i != null) icons[h.File] = i; }
                    h.Icon = i;
                }
                ui.BeginInvoke(done);
            });
        }
    }

    // ==================================================================== calculator
    static class SpotCalc
    {
        // Numbers with a comma or a point, + - * / ^, brackets, percent (200+10% = 220), sqrt, pi. False when it is not a sum.
        public static bool Try(string s, out double v)
        {
            v = 0; s = s.Trim().TrimEnd('=').Trim().ToLowerInvariant().Replace('×', '*').Replace('·', '*').Replace('÷', '/').Replace(':', '/').Replace('−', '-').Replace('–', '-').Replace("**", "^").Replace("корень", "sqrt").Replace("√", "sqrt").Replace("пи", "pi").Replace("π", "pi");
            s = Regex.Replace(s, @"(?<=\d)[ \u00A0](?=\d{3}(\D|$))", ""); if (!Regex.IsMatch(s, @"\d|pi") || !Regex.IsMatch(s, @"\d\s*%|[\d)i%]\s*[-+*/^]\s*\S|sqrt")) return false;
            var p = new Parser { S = s.Replace(" ", "").Replace("\u00A0", "") }; bool percent; if (!p.Sum(out v, out percent) || p.I != p.S.Length) return false; return !double.IsNaN(v) && !double.IsInfinity(v);
        }
        class Parser
        {
            public string S; public int I; int deep; char C { get { return I < S.Length ? S[I] : '\0'; } }
            public bool Sum(out double v, out bool percent)
            {
                if (!Product(out v, out percent)) return false;
                while (C == '+' || C == '-') { char o = C; I++; double b; bool pc; if (!Product(out b, out pc)) return false; if (pc) b *= v; v = o == '+' ? v + b : v - b; percent = false; }
                return true;
            }
            bool Product(out double v, out bool percent)
            {
                if (!Power(out v, out percent)) return false;
                while (C == '*' || C == '/') { char o = C; I++; double b; bool pc; if (!Power(out b, out pc)) return false; v = o == '*' ? v * b : v / b; percent = false; }
                return true;
            }
            bool Power(out double v, out bool percent)
            {
                percent = false; v = 0; if (C == '-') { I++; if (!Power(out v, out percent)) return false; v = -v; return true; } if (C == '+') { I++; return Power(out v, out percent); }
                if (!Atom(out v)) return false; if (C == '%') { I++; v /= 100; percent = true; }
                if (C == '^') { I++; double b; bool pc; if (!Power(out b, out pc)) return false; v = Math.Pow(v, b); percent = false; }
                return true;
            }
            bool Atom(out double v)
            {
                v = 0; bool pc; if (++deep > 200) return false; // a long row of brackets must not exhaust the stack
                try
                {
                    if (string.CompareOrdinal(S, I, "sqrt", 0, 4) == 0) { I += 4; if (!Atom(out v)) return false; v = Math.Sqrt(v); return true; }
                    if (string.CompareOrdinal(S, I, "pi", 0, 2) == 0) { I += 2; v = Math.PI; return true; }
                    if (C == '(') { I++; if (!Sum(out v, out pc)) return false; if (C == ')') { I++; return true; } return I == S.Length; } // the last bracket may still be missing
                    int a = I; while (char.IsDigit(C) || C == ',' || C == '.') I++; return I > a && double.TryParse(S.Substring(a, I - a).Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v);
                }
                finally { deep--; }
            }
        }
        public static string Show(double v)
        {
            if (v == 0) v = 0; double r = double.Parse(v.ToString("G14", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture); // 0.1 + 0.2 is 0.3
            var c = (CultureInfo)CultureInfo.GetCultureInfo("ru-RU").Clone(); c.NumberFormat.NumberGroupSeparator = "\u00A0"; c.NumberFormat.NumberDecimalSeparator = ",";
            if (r == 0) return "0"; if (Math.Abs(r) >= 1e15 || Math.Abs(r) < 1e-6) return r.ToString("0.#########E+0", c); return r.ToString("#,0.##########", c);
        }
    }

    // ==================================================================== pages of the Windows settings
    // Every address is one that this build of Windows knows (build 26300; checked against its SystemSettings.dll).
    static class SpotSettings
    {
        class Page { public string Title, Address, Glyph, Norm, Sound; public string[] Words, Extra; public Color Colour; }
        static readonly List<Page> pages = Make();
        internal static IEnumerable<string> Addresses { get { return pages.Select(p => p.Address); } }
        internal static int Count { get { return pages.Count; } }

        public static List<SpotHit> Find(string query, int max)
        {
            var q = new AppText.Query(query); if (query.Trim().Length < 2) return new List<SpotHit>();
            return pages.Select(p => new { p, s = q.Score(p.Norm, p.Words, p.Sound, null, p.Extra) }).Where(x => x.s < 100).OrderBy(x => x.s).ThenBy(x => x.p.Title.Length).Take(max).Select(x =>
                new SpotHit { Group = "Параметры Windows", Key = "s:" + x.p.Address, Title = x.p.Title, Glyph = x.p.Glyph, Colour = x.p.Colour, Run = delegate { AppIndex.Do(x.p.Title, delegate { Native.Open(x.p.Address.Contains(":") ? x.p.Address : x.p.Address.Split(' ')[0], x.p.Address.Contains(":") ? null : string.Join(" ", x.p.Address.Split(' ').Skip(1)), null); }); } }).ToList();
        }
        static List<Page> Make()
        {
            var l = new List<Page>(); int colour = 0; string glyph = null;
            foreach (string s in Table.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = s.Trim(); if (t.Length == 0) continue; var f = t.Split('|');
                if (f.Length == 2) { colour = int.Parse(f[0], NumberStyles.HexNumber); glyph = ((char)int.Parse(f[1], NumberStyles.HexNumber)).ToString(); continue; } // a new kind: colour and sign
                var p = new Page { Address = f[0].IndexOf('.') >= 0 || f[0].StartsWith("control") ? f[0] : "ms-settings:" + f[0], Title = f[1], Glyph = f.Length > 3 ? ((char)int.Parse(f[3], NumberStyles.HexNumber)).ToString() : glyph, Colour = Color.FromRgb((byte)(colour >> 16), (byte)(colour >> 8), (byte)colour) };
                p.Norm = AppText.Norm(p.Title); p.Sound = AppText.Sound(p.Norm); p.Words = p.Norm.Split(new[] { ' ', '-', ',', '(', ')' }, StringSplitOptions.RemoveEmptyEntries); p.Extra = AppText.Norm(f[2]).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); l.Add(p);
            }
            return l;
        }
        // address | title | more words to find it by | own sign
        const string Table = @"
0A84FF|E7F4
display|Дисплей|экран монитор разрешение масштаб яркость частота screen display resolution scale brightness
nightlight|Ночной свет|синий теплый экран night light|F08C
display-hdr|HDR|экран видео яркость цвет hdr
display-advanced|Дополнительные параметры дисплея|частота обновления герц монитор refresh rate hz advanced
display-advancedgraphics|Графика|видеокарта производительность gpu graphics|E7F4
sound|Звук|громкость динамики наушники микрофон вывод ввод sound volume audio speakers|E767
apps-volume|Громкость программ|микшер звук приложений mixer volume|E767
sound-devices|Звуковые устройства|динамики наушники микрофон устройства audio devices|E7F5
notifications|Уведомления|оповещения баннеры не беспокоить notifications do not disturb|EA8F
quiethours|Не беспокоить|фокусировка тишина уведомления focus assist do not disturb|E708
powersleep|Питание и сон|электропитание спящий режим экран power sleep energy|E7E8
storagesense|Память|диск место очистка накопитель storage disk space cleanup|EDA2
storagepolicies|Контроль памяти|очистка временные файлы storage sense|EDA2
storagerecommendations|Рекомендации по очистке|место диск временные файлы cleanup|EDA2
disksandvolumes|Диски и тома|разделы форматирование буква диска partition volume disk|EDA2
savelocations|Где сохраняются новые файлы|место сохранения диск save locations|EDA2
multitasking|Многозадачность|окна прикрепление snap рабочие столы alt tab multitasking windows|E7C4
project|Проецирование на этот компьютер|беспроводной экран miracast project|EBC6
remotedesktop|Удалённый рабочий стол|rdp подключение remote desktop|E8AF
clipboard|Буфер обмена|журнал копирование вставка clipboard history|E77F
about|О системе|имя компьютера характеристики память процессор версия windows about pc name specs|E946
activation|Активация|ключ лицензия windows activation license key|E8D7
troubleshoot|Устранение неполадок|средства проблемы troubleshoot fix|E90F
recovery|Восстановление|сброс компьютера возврат безопасный режим recovery reset|E81C
developers|Для разработчиков|режим разработчика developer mode|EC7A
5E5CE6|E702
bluetooth|Bluetooth и другие устройства|блютуз наушники мышь подключить bluetooth devices
printers|Принтеры и сканеры|печать сканер printer scanner|E749
mousetouchpad|Мышь|указатель скорость колесо прокрутка кнопки mouse pointer speed scroll|E962
devices-touchpad|Сенсорная панель|тачпад жесты touchpad gestures|EFA5
typing|Ввод|клавиатура исправление подсказки набор текста typing autocorrect|E765
pen|Перо и Windows Ink|стилус рисование pen stylus|EDC6
autoplay|Автозапуск|флешка диск autoplay usb|E8E5
usb|USB|флешка подключение usb|E88E
camera|Камеры|вебкамера camera webcam|E722
mobile-devices|Мобильные устройства|телефон связь с телефоном android iphone phone link|E8EA
30B0C7|E774
network-status|Сеть и Интернет|состояние подключение интернет сеть network internet status
network-wifi|Wi-Fi|вайфай беспроводная сеть пароль wifi wireless|E701
network-ethernet|Ethernet|кабель проводная сеть ip dns адрес lan ethernet|E839
network-vpn|VPN|впн подключение vpn|E705
network-proxy|Прокси|прокси сервер proxy|E774
network-mobilehotspot|Мобильный хот-спот|раздать интернет точка доступа hotspot|E88A
network-airplanemode|Режим «в самолёте»|авиарежим airplane mode|E709
network-dialup|Набор номера|модем dial up|E717
network-advancedsettings|Дополнительные сетевые параметры|адаптер сброс сети ip dns advanced network adapter
BF5AF2|E771
personalization|Персонализация|оформление внешний вид темы personalization appearance
personalization-background|Фон рабочего стола|обои картинка заставка wallpaper background|E91B
personalization-colors|Цвета|темная светлая тема акцент прозрачность dark light mode accent colors|E790
themes|Темы|оформление звуки значки рабочего стола themes|E771
lockscreen|Экран блокировки|заставка картинка lock screen screensaver|E72E
personalization-start|Пуск|меню пуск закрепленные start menu|E80F
taskbar|Панель задач|значки трей таскбар taskbar tray|E90E
fonts|Шрифты|шрифт установить fonts|E8D2
FF9F0A|E71D
appsfeatures|Установленные приложения|удалить программу программы удаление приложения uninstall apps features programs
defaultapps|Приложения по умолчанию|браузер по умолчанию открывать default apps browser
startupapps|Автозагрузка|запуск при входе программы startup apps autostart|E7B5
optionalfeatures|Дополнительные компоненты|компоненты windows optional features|E710
appsforwebsites|Приложения для веб-сайтов|ссылки сайты apps for websites
videoplayback|Воспроизведение видео|видео качество video playback|E714
64748B|E77B
yourinfo|Ваши данные|учетная запись фото аккаунт account your info
signinoptions|Варианты входа|пароль пин отпечаток windows hello pin password sign in|E8D7
emailandaccounts|Почта и учётные записи|email аккаунты учетные записи mail accounts|E715
otherusers|Другие пользователи|учетная запись добавить пользователя семья users family add|E716
backup|Архивация Windows|резервная копия onedrive синхронизация backup sync|E753
workplace|Доступ к учётной записи места работы или учёбы|домен организация работа work school|E821
8E8E93|E775
dateandtime|Дата и время|часы часовой пояс время date time zone clock|EC92
regionlanguage|Язык и регион|раскладка клавиатуры добавить язык формат language region keyboard layout|F2B7
keyboard-advanced|Дополнительные параметры клавиатуры|языковая панель раскладка метод ввода keyboard input|E765
speech|Речь|голос микрофон speech voice|E720
30D158|E7FC
gaming-gamebar|Xbox Game Bar|игры панель запись game bar gaming
gaming-gamedvr|Записи экрана в играх|запись видео игры captures record clip|E7C8
gaming-gamemode|Игровой режим|игры производительность game mode gaming
1D9BF0|E776
easeofaccess-display|Размер текста|крупный шрифт специальные возможности text size accessibility|E8E9
easeofaccess-visualeffects|Визуальные эффекты|анимация прозрачность полосы прокрутки animation transparency effects|E771
easeofaccess-mousepointer|Указатель мыши и касание|курсор размер цвет cursor pointer size|E962
easeofaccess-cursor|Курсор ввода|текстовый курсор толщина text cursor|E8AC
easeofaccess-magnifier|Экранная лупа|увеличение масштаб magnifier zoom|E8A3
easeofaccess-colorfilter|Цветные фильтры|дальтонизм оттенки серого color filters|E790
easeofaccess-highcontrast|Контрастные темы|высокая контрастность high contrast|E7A1
easeofaccess-narrator|Экранный диктор|озвучивание narrator screen reader|ED1E
easeofaccess-audio|Звук: специальные возможности|моно звук mono audio|E767
easeofaccess-closedcaptioning|Субтитры|титры captions subtitles|E7F0
easeofaccess-speechrecognition|Голосовой доступ|распознавание речи диктовка voice access speech|E720
easeofaccess-keyboard|Клавиатура: специальные возможности|залипание клавиш экранная клавиатура print screen sticky keys on-screen keyboard|E765
FF453A|EA18
privacy|Конфиденциальность и защита|приватность безопасность privacy security
windowsdefender|Безопасность Windows|антивирус защитник брандмауэр defender antivirus firewall
privacy-location|Расположение|геолокация местоположение location gps|E819
privacy-webcam|Доступ к камере|разрешения камера camera permission|E722
privacy-microphone|Доступ к микрофону|разрешения микрофон microphone permission|E720
privacy-general|Общие: рекомендации и реклама|реклама предложения advertising id general
privacy-feedback|Диагностика и отзывы|телеметрия данные diagnostics feedback telemetry|E9D9
privacy-activityhistory|Журнал действий|история activity history|E81C
search-permissions|Разрешения поиска|история поиска безопасный поиск search permissions|E721
cortana-windowssearch|Поиск в Windows|индекс индексирование папки indexing search|E721
findmydevice|Поиск устройства|найти компьютер find my device|E819
deviceencryption|Шифрование устройства|bitlocker шифрование encryption|E72E
0A84FF|E777
windowsupdate|Центр обновления Windows|обновления обновить windows update
windowsupdate-history|Журнал обновлений|история обновлений удалить обновление update history
windowsupdate-options|Дополнительные параметры обновления|пауза драйверы период активности update options
windowsupdate-activehours|Период активности|перезагрузка обновления active hours|E823
delivery-optimization|Оптимизация доставки|загрузка обновлений скорость delivery optimization
windowsinsider|Программа предварительной оценки|инсайдер insider preview
636366|E756
control.exe|Панель управления|старая control panel|E713
control.exe /name Microsoft.IndexingOptions|Параметры индексирования|индекс поиск файлов indexing options|E721
control.exe /name Microsoft.PowerOptions|Схемы питания|электропитание план высокая производительность power plan|E945
control.exe /name Microsoft.NetworkAndSharingCenter|Центр управления сетями|общий доступ сеть sharing center|E774
control.exe /name Microsoft.DevicesAndPrinters|Устройства и принтеры|принтер devices printers|E749
ncpa.cpl|Сетевые подключения|адаптер ip dns network connections|E839
mmsys.cpl|Звук: устройства записи и воспроизведения|микрофон динамики классическая панель sound recording playback|E767
main.cpl|Свойства мыши|указатели курсор двойной щелчок mouse properties|E962
appwiz.cpl|Программы и компоненты|удалить программу uninstall programs|E71D
sysdm.cpl|Свойства системы|переменные среды имя компьютера быстродействие environment variables system properties|E7F8
timedate.cpl|Дата и время: классическое окно|часы сервер времени date time|EC92
firewall.cpl|Брандмауэр Защитника Windows|фаервол firewall|E83D
devmgmt.msc|Диспетчер устройств|драйверы оборудование device manager drivers|E772
diskmgmt.msc|Управление дисками|разделы том буква disk management partition|EDA2
services.msc|Службы|сервисы services|E90F
eventvwr.msc|Просмотр событий|журнал ошибки event viewer log|E9F9
taskschd.msc|Планировщик заданий|расписание task scheduler|E823
";
    }
}
