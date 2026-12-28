// Islands beside the Dock, each switched on by itself: the music players on the right, Discord on the left.
//   Island         the plate: same glass, height and corners as the Dock; goes where the Dock goes (DockModule.Moved). Never takes the focus.
//   PlayerModule   what one player plays, from the media sessions of Windows: SpotifyModule with its library, YandexModule without.
//   DiscordModule  the voice channel, microphone and sound, through DiscordLink.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;

namespace MacShell
{
    abstract class Island : IModule
    {
        protected const double High = 72, Gap = 10, Radius = Theme.PanelRadius, Pic = 52;
        static readonly List<Island> all = new List<Island>();
        // For the Dock: the mouse is on an island, or its menu is open.
        public static bool Under(POINT p) { return all.Any(i => i.shown && p.X >= i.at.Left - (i.OnLeft ? 0 : i.gapPx) && p.X < i.at.Right + (i.OnLeft ? i.gapPx : 0) && p.Y >= i.at.Top); }
        public static bool Busy { get { return all.Any(i => i.menu != null); } }
        // Over a full-screen game the Dock stays while the user is in a window that belongs to an island, and goes with it when the game is in front again.
        // A press counts too: the menu of the Windows key goes at the press already, and the island has to be there for the release.
        public static bool Used { get { return all.Any(i => i.Using || unchecked(Environment.TickCount - i.pressed) < 700); } }
        int pressed = Environment.TickCount - 100000;
        protected virtual bool Using { get { return false; } }

        protected readonly Dispatcher ui = Dispatcher.CurrentDispatcher; protected bool stopped, small; protected Border panel;
        Window win; IntPtr hwnd; SpotPlate plate; DockGlass glass; readonly ScaleTransform zoom = new ScaleTransform(1, 1); bool shown, light; RECT at; int gapPx; DockMenu menu; double wide;

        protected abstract string Id { get; }
        protected abstract string Title { get; }
        protected virtual string Whom { get { return Title; } }     // "Открыть …", "Запустить …"
        protected virtual string Closed { get { return "Не запущен"; } }
        protected abstract bool OnLeft { get; }
        protected abstract double Wide(bool small);
        protected virtual bool Off { get { return false; } }        // the program is closed: only its icon stays, the others get the room
        protected double Span(bool small) { return Off ? High : Wide(small); }
        protected abstract FrameworkElement Build();                // the content for the present state
        protected abstract void Begin();
        protected abstract void End();
        protected abstract void OpenApp();
        protected virtual void More(List<DockMenu.Entry> l) { }
        protected virtual int Rank { get { return 0; } }            // the next one on the same side stands further out
        protected virtual void Seen(bool on) { }                    // it has come or gone
        protected virtual void Wheel(double notches) { }
        protected virtual void Entered() { }
        protected IslandSpot Spot { get { return new IslandSpot { At = at, Monitor = DockModule.Now.Monitor }; } }
        // The right-hand row may contain both players and Telegram. Reserve
        // the minimum widths of neighbours that fit before expanding a player.
        // Round each panel separately, just as SetWindowPos does at mixed DPI.
        internal int WidthFor(List<Island> row, int pixels, double u)
        {
            int min = (int)Math.Round(Span(true) * u), full = (int)Math.Round(Span(false) * u);
            if (pixels < min) return 0;
            if (full == min || pixels < full) return min;
            int gap = (int)Math.Round(Gap * u);
            foreach (var next in row)
            {
                if (next.OnLeft != OnLeft || next.Rank <= Rank) continue;
                int need = gap + (int)Math.Round(next.Span(true) * u);
                if (pixels - need >= min) pixels -= need;
            }
            return pixels >= full ? full : min;
        }

        bool observing;
        protected virtual void Clients(ClientPresence apps) { }
        void Observe(bool on)
        {
            if (observing == on) return;
            observing = on;
            if (on) WidgetClients.Changed += Clients;
            else WidgetClients.Changed -= Clients;
        }
        static bool placing, repeat;
        protected static void Reflow()
        {
            if (placing) { repeat = true; return; }
            placing = true;
            try
            {
                do
                {
                    repeat = false;
                    int left = 0, right = 0; var d = DockModule.Now;
                    foreach (var i in all)
                    {
                        if (i.OnLeft) left += i.Place(d, left);
                        else right += i.Place(d, right);
                    }
                } while (repeat);
            }
            finally { placing = false; }
        }

        public void Start()
        {
            plate = new SpotPlate(); glass = DockGlass.Create(plate.Handle); light = Theme.Light;
            panel = new Border { Height = High, CornerRadius = new CornerRadius(Radius), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left }; Dress();
            var outer = new Grid { LayoutTransform = zoom }; outer.Children.Add(panel);
            win = new Window { Title = "MacShell " + Title, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Focusable = false, Content = outer, UseLayoutRounding = true, SnapsToDevicePixels = true, Width = 10, Height = 10, Left = -32000, Top = -32000 };
            TextOptions.SetTextRenderingMode(win, TextRenderingMode.Grayscale); hwnd = new WindowInteropHelper(win).EnsureHandle(); Native.MakeOverlay(hwnd, false);
            int on = 1; foreach (var h in new[] { hwnd, plate.Handle }) { Native.DwmSetWindowAttribute(h, 3, ref on, 4); Native.DwmSetWindowAttribute(h, 12, ref on, 4); }
            HwndSource.FromHwnd(hwnd).AddHook(delegate (IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) { if (msg == 0x21) { handled = true; return new IntPtr(3); } if (msg == 0x10 && !stopped) handled = true; return IntPtr.Zero; }); // never active; not closed from outside
            panel.PreviewMouseLeftButtonDown += delegate { pressed = Environment.TickCount; }; panel.MouseRightButtonUp += delegate { Menu(); }; panel.MouseWheel += (s, e) => { e.Handled = true; Wheel(e.Delta / 120.0); }; panel.MouseEnter += delegate { Entered(); };
            all.Add(this); all.Sort((a, b) => a.Rank.CompareTo(b.Rank));
            if (all.Count == 1) DockModule.Moved += Reflow;
            Begin(); Fill(); Features.Changed += OnFeatures; Reflow();
        }
        public void Stop()
        {
            if (stopped) return; stopped = true; Observe(false); all.Remove(this);
            if (all.Count == 0) DockModule.Moved -= Reflow;
            Features.Changed -= OnFeatures; if (menu != null) menu.Dismiss();
            try { End(); } catch (Exception e) { Log.Error("island " + Id, e); }
            if (glass != null) glass.Dispose(); if (plate != null) plate.DestroyHandle(); if (win != null) win.Close(); Reflow();
        }
        void Dress()
        {
            panel.Background = glass != null ? Theme.DockTint : Theme.DockSolid; panel.BorderBrush = Theme.DockStroke;
        }
        void OnFeatures() { if (stopped) return; if (light != Theme.Light) { light = Theme.Light; Dress(); Fill(); } Changed(); }
        protected virtual void Changed() { }
        protected void Fill() { if (!stopped) panel.Child = Build(); }
        protected void ClientChanged()
        {
            Fill(); Reflow(); // a closed program takes less room
            if (shown && !stopped && panel.IsVisible) Motion.Card.Play(panel.Child);
        }

        int Place(DockModule.Place_ d, int before)
        {
            // A temporarily crowded row must still learn when a program exits.
            Observe(d.Visible);
            if (!d.Visible) { Hide(); return 0; }
            double u = d.Unit;
            int g = (int)Math.Round(Gap * u);
            int room = (int)Math.Floor(OnLeft ? d.RestLeft - d.Monitor.Bounds.Left : d.Monitor.Bounds.Right - d.RestRight) - 2 * g - before;
            int pw = WidthFor(all, room, u);
            if (pw == 0) { Hide(); return 0; }
            bool less = pw < (int)Math.Round(Span(false) * u);
            if (less != small) { small = less; wide = 0; Fill(); }
            double w = Span(small); int ph = (int)Math.Round(High * u), x = OnLeft ? (int)Math.Round(d.Left) - g - pw - before : (int)Math.Round(d.Right) + g + before, y = d.Bottom - (int)Math.Round((High + 8) * u) + (int)Math.Round(d.Down);
            gapPx = g; bool size = !shown || at.Right - at.Left != pw || at.Bottom - at.Top != ph || w != wide;
            if (shown && !size && at.Left == x && at.Top == y) return pw + g; wide = w; at = new RECT { Left = x, Top = y, Right = x + pw, Bottom = y + ph };
            Native.SetWindowPos(plate.Handle, IntPtr.Zero, x, y, pw, ph, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER); Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, pw, ph, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
            if (size)
            {
                panel.Width = w; double k = u / HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice.M11; zoom.ScaleX = zoom.ScaleY = k; if (glass != null) glass.Shape(0, pw, ph, Radius * u);
            }
            if (shown) return pw + g; shown = true; win.Show();
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x, y, pw, ph, Native.SWP_NOACTIVATE); Native.SetWindowPos(plate.Handle, hwnd, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW); Seen(true); return pw + g;
        }
        void Hide() { if (!shown) return; shown = false; if (menu != null) menu.Dismiss(); win.Hide(); Native.ShowWindow(plate.Handle, Native.SW_HIDE); Seen(false); }

        void Menu()
        {
            if (menu != null) { menu.Dismiss(); return; } var l = new List<DockMenu.Entry> { new DockMenu.Entry("Открыть " + Whom, OpenApp) }; More(l); l.Add(null);
            l.Add(new DockMenu.Entry("Убрать виджет", delegate { ui.BeginInvoke(new Action(delegate { Features.Change(c => c.Set(Id, false)); })); }));
            menu = new DockMenu(l, hwnd, (at.Left + at.Right) / 2, at.Top - (int)(8 * DockModule.Now.Unit), DockModule.Now.Monitor, delegate { menu = null; });
        }

        // ---------------------------------------------------------------- parts
        protected static MenuBarModule.FlatButton Round(string name, UIElement face, double size, Action click)
        {
            var b = new MenuBarModule.FlatButton(face, new Thickness(0), size / 2) { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(b, name); b.ToolTip = name; b.Click += delegate { click(); }; return b;
        }
        protected static MacText Sign(string glyph, double size, Brush ink = null) { var t = MenuBarModule.Glyph(glyph, size); t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; if (ink != null) t.Foreground = ink; return t; }
        protected static StackPanel Lines(string first, string second)
        {
            var a = MenuBarModule.Label(first, 13, FontWeights.SemiBold); a.TextTrimming = TextTrimming.CharacterEllipsis; a.TipWhenTrimmed = true; a.HorizontalAlignment = HorizontalAlignment.Left; var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { a } };
            if (!string.IsNullOrEmpty(second)) { var b = MenuBarModule.Label(second, Theme.CaptionSize); b.Foreground = Theme.DockDetail; b.TextTrimming = TextTrimming.CharacterEllipsis; b.TipWhenTrimmed = true; b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 2, 0, 0); p.Children.Add(b); } return p;
        }
        protected static MenuBarModule.FlatButton Plain(string name, UIElement face, double width, Action click)
        {
            var b = new MenuBarModule.FlatButton(face, new Thickness(0), 10) { Width = width, Height = Pic, HoverBrush = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch }; AutomationProperties.SetName(b, name); b.Click += delegate { click(); }; return b;
        }
        // The icon alone, with an arrow: it starts the program.
        protected FrameworkElement ClosedClient(FrameworkElement icon)
        {
            var b = ClientStatus(icon, Closed, "Запустить", delegate { OpenApp(); WidgetClients.ProgramsChanged(); });
            AutomationProperties.SetName(b, Title + " " + Closed.ToLowerInvariant() + ". Запустить " + Whom);
            b.ToolTip = "Запустить " + Whom;
            return b;
        }
        protected MenuBarModule.FlatButton ClientStatus(FrameworkElement icon, string state, string action, Action click)
        {
            bool tiny = Span(small) < 100, narrow = Span(small) < 260;
            var row = new DockPanel { Margin = new Thickness(9, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
            if (tiny)
            {
                var go = Sign("\uE72A", 11, Brushes.White);
                row.Children.Add(new Grid { Children = { icon, new Border { Width = 22, Height = 22, Background = Theme.Selection,
                    BorderBrush = Theme.DockSolid, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(11),
                    VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 0, -4, -4), Child = go } } });
            }
            else
            {
                row.Children.Add(icon);
                if (action != null)
                {
                    var key = new Border { Background = Theme.Hover, CornerRadius = new CornerRadius(14),
                        Padding = new Thickness(narrow ? 6 : 12, 6, narrow ? 6 : 12, 6), VerticalAlignment = VerticalAlignment.Center,
                        Child = narrow ? Sign("\uE72A", 13) : MenuBarModule.Label(action, 12, FontWeights.SemiBold) };
                    DockPanel.SetDock(key, Dock.Right); row.Children.Add(key);
                }
                var words = Lines(Title, state); words.Margin = new Thickness(small ? 8 : 12, 0, 2, 0); row.Children.Add(words);
            }
            var button = new MenuBarModule.FlatButton(row, new Thickness(0), Radius - 1)
            {
                HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = Title + " · " + state + (action == null ? "" : " · " + action)
            };
            AutomationProperties.SetName(button, (string)button.ToolTip);
            button.Click += delegate { click(); };
            return button;
        }
        // The program's window comes to the front; without one the program is started.
        protected static void Bring(string exe, Action start)
        {
            var w = Shell.Windows(true).FirstOrDefault(x => string.Equals(Path.GetFileNameWithoutExtension(x.ExePath ?? ""), exe, StringComparison.OrdinalIgnoreCase)); if (w != null) Shell.Activate(w.Handle); else start();
        }
        protected static void StartApp(string name, string address)
        {
            var a = AppIndex.All.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)); if (a != null) AppIndex.Launch(a); else MenuBarModule.Launch(address);
        }
    }

    struct IslandSpot { public RECT At; public MonitorInfo Monitor; }

    // ==================================================================== music players
    // One desktop player: its media session, the volume of its program and the buttons. What the cover opens is up to the player.
    abstract class PlayerModule : Island
    {
        protected override bool OnLeft { get { return false; } }
        protected override double Wide(bool small) { return small ? 196 : 336; }
        protected override bool Off { get { return there == false; } }
        protected abstract string Program { get; }                  // its EXE, for the mixer and the window
        protected abstract string Address { get; }                  // starts it when it is not among the programs
        protected abstract string Cover { get; }                    // what a click on the cover does, for screen readers
        protected virtual string Whose { get { return Title; } }    // "Громкость …", "Включить звук …"
        protected abstract bool Owns(string app);                   // a media session, by its app id
        protected abstract bool Runs(ClientPresence apps);
        protected abstract FrameworkElement Logo(double size);
        protected abstract void Choose();                           // a click on the cover or the title, or on play when there is no song
        protected virtual void Song(CcMusic m) { }                  // another song, or none
        protected virtual void Gone() { }                           // the program was closed

        protected readonly DockWorker worker = new DockWorker(); GlobalSystemMediaTransportControlsSessionManager manager; GlobalSystemMediaTransportControlsSession session; DispatcherTimer again; protected CcMusic music; volatile bool asked; protected bool? there; int tries;
        internal static Func<CcMusic> Fake;                         // for the tests

        protected override void Begin()
        {
            hear = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) }; hear.Tick += delegate { hear.Stop(); Hear(); };
            AppIndex.Acquire(); again = new DispatcherTimer(); again.Tick += delegate { again.Stop(); Ask(); }; worker.Post(Connect);
        }
        protected override void End()
        {
            again.Stop(); hear.Stop(); AppIndex.Release();
            worker.Post(delegate { if (manager != null) manager.SessionsChanged -= OnSessions; Drop(); manager = null; }); worker.Stop();
        }
        protected override void Clients(ClientPresence apps)
        {
            bool runs = Runs(apps);
            if (stopped || there == runs || Fake != null) return;
            bool restart = there == false && runs;
            there = runs;
            if (!runs)
            {
                Gone(); music = null; heard = late = false; turn++; hear.Stop();
            }
            ClientChanged();
            if (restart) worker.Post(delegate { try { Find(); } catch (Exception e) { Lost(e); } });
        }
        // On the worker from here on.
        void Connect()
        {
            try { manager = CcSystem.Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()); manager.SessionsChanged += OnSessions; Find(); }
            catch (Exception e) { if (tries++ == 0) Log.Error(Id, e); Post(delegate { if (tries < 20) { again.Interval = TimeSpan.FromSeconds(5); again.Start(); } }); }
        }
        void Post(Action a) { ui.BeginInvoke(new Action(delegate { if (!stopped) a(); })); }
        void OnSessions(GlobalSystemMediaTransportControlsSessionManager m, SessionsChangedEventArgs e) { worker.Post(delegate { try { Find(); } catch (Exception x) { Lost(x); } }); }
        void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) { Ask(); }
        void OnSong(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) { Ask(); }
        void Drop() { if (session != null) try { session.PlaybackInfoChanged -= OnPlayback; session.MediaPropertiesChanged -= OnSong; } catch (Exception) { } session = null; }
        void Find()
        {
            if (manager == null) return; Drop(); session = manager.GetSessions().FirstOrDefault(s => Owns(s.SourceAppUserModelId ?? ""));
            if (session != null) { session.PlaybackInfoChanged += OnPlayback; session.MediaPropertiesChanged += OnSong; } Read();
        }
        // Several notices come for one song: one reading is enough.
        void Ask() { if (asked) return; asked = true; worker.Post(delegate { asked = false; if (manager == null) { Connect(); return; } try { Read(); } catch (Exception e) { Lost(e); } }); }
        CcMusic last;
        void Read()
        {
            CcMusic m = Fake != null ? Fake() : session == null ? null : CcSystem.Of(session, last); last = m;
            Post(delegate
            {
                if (m != null && m.Pixels != null) { var b = BitmapSource.Create(m.Width, m.Height, 96, 96, PixelFormats.Bgr32, null, m.Pixels, m.Width * 4); b.Freeze(); var i = new ImageBrush(b) { Stretch = Stretch.UniformToFill }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); i.Freeze(); m.Image = i; m.Pixels = null; }
                if ((music != null && m == null) || (there == false && m != null)) WidgetClients.ProgramsChanged();
                music = m; Song(m); if (slider != null && slider.IsMouseCaptured) late = true; else Fill();
                if (there == false) return;
                lates = 0; Hear(); if (m != null && m.Image == null && m.Reads < 3) { again.Interval = TimeSpan.FromMilliseconds(600); again.Start(); }
            });
        }
        void Lost(Exception e) { Log.Write(Id + ": " + e.GetBaseException().GetType().Name); last = null; Drop(); try { if (manager != null) manager.SessionsChanged -= OnSessions; } catch (Exception) { } manager = null; Post(delegate { music = null; Song(null); Fill(); again.Interval = TimeSpan.FromSeconds(2); again.Start(); }); }

        // UI thread. The volume of this program alone, as in the mixer of Windows. Another program may change it too: it is read again with every song, and when the mouse comes.
        MenuBarModule.VolumeSlider slider; MacText loud; MenuBarModule.FlatButton mute; protected DispatcherTimer hear; protected double level = 1; protected bool heard; bool late; volatile bool muted, setting; int lates, turn;
        void Hear()
        {
            int t = turn; worker.Post(delegate
            {
                double l = 1; bool m = false, any = false; try { any = AppVolume.Get(Program, out l, out m); } catch (Exception e) { Log.Write(Id + " volume: " + e.GetType().Name); }
                Post(delegate { if (t != turn) return; heard = any; if (any) { level = l; muted = m; } Paint(); if (!any && music != null && music.Playing && lates++ < 4) { hear.Stop(); hear.Start(); } }); // the session comes a moment after the song
            });
        }
        void Paint()
        {
            if (slider == null) return; slider.IsEnabled = mute.IsEnabled = heard; slider.Show(heard ? level : 0, muted); loud.Text = muted || level < 0.005 ? "\uE74F" : level < 0.34 ? "\uE993" : level < 0.67 ? "\uE994" : "\uE995";
            AutomationProperties.SetName(mute, (muted ? "Включить звук " : "Выключить звук ") + Whose); mute.ToolTip = heard ? muted ? "Включить звук" : "Выключить звук" : null; slider.ToolTip = heard ? "Громкость " + Whose + ": " + Math.Round(level * 100) + " %" : "Громкость появится, когда заиграет музыка";
        }
        void Loud(double to, bool quiet)
        {
            if (!heard) return; level = Math.Max(0, Math.Min(1, to)); muted = quiet; turn++; Paint(); if (setting) return; setting = true; // only the newest value counts
            worker.Post(delegate { double l = 0; bool m = false; try { setting = false; l = level; m = muted; AppVolume.Set(Program, l, m); } catch (Exception e) { Log.Write(Id + " volume: " + e.GetType().Name); } });
        }
        protected override void Wheel(double notches) { if (there != false) Loud(level + notches * 0.05, false); }
        protected override void Entered() { if (slider != null && !slider.IsMouseCaptured) { lates = 4; Hear(); } }
        FrameworkElement Sound()
        {
            loud = Sign("\uE995", 12); mute = Round("Выключить звук " + Whose, loud, 20, delegate { Loud(level, !muted); });
            slider = new MenuBarModule.VolumeSlider { Width = 92, Height = 12, Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Colour = Theme.Duo(0xFFE8E8ED, 0xFF55555B) }; AutomationProperties.SetName(slider, "Громкость " + Whose); slider.Changed += l => Loud(l, false);
            slider.LostMouseCapture += delegate { if (late) { late = false; ui.BeginInvoke(new Action(Fill)); } };
            var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { mute, slider } }; Paint(); return p;
        }
        protected void Step(int n)
        {
            var m = music; if (m == null) { Choose(); return; }
            worker.Post(delegate { try { var s = m.Session as GlobalSystemMediaTransportControlsSession; if (s != null) CcSystem.Wait(n < 0 ? s.TrySkipPreviousAsync() : n > 0 ? s.TrySkipNextAsync() : s.TryTogglePlayPauseAsync()); } catch (Exception e) { Lost(e); } });
        }
        protected override void OpenApp() { Bring(Program, delegate { StartApp(Title, Address); }); }
        protected override FrameworkElement Build()
        {
            if (there == false)
            {
                slider = null; mute = null; loud = null;
                return ClosedClient(Logo(Pic));
            }
            var m = music; var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            FrameworkElement cover = m != null && m.Image != null ? (FrameworkElement)new Border { Width = Pic, Height = Pic, CornerRadius = new CornerRadius(Theme.CardRadius), Background = m.Image } : Logo(Pic);
            var art = Plain(Cover, cover, Pic, Choose); if (small && m != null) art.ToolTip = string.IsNullOrEmpty(m.Artist) ? m.Title : m.Title + ", " + m.Artist; row.Children.Add(art); // no room for the title there
            if (!small) { var t = Lines(m == null ? there == true ? "Выбрать музыку" : Title : m.Title, m != null ? m.Artist : there == true ? "Ничего не играет" : "Проверка…"); var b = Plain(m == null ? "Выбрать музыку" : m.Title + ", " + m.Artist, t, 128, Choose); b.Margin = new Thickness(11, 0, 6, 0); row.Children.Add(b); } else row.Children.Add(new Border { Width = 8 });
            var keys = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 1) }; var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { keys, Sound() } }; row.Children.Add(right);
            var back = Round("Назад", Sign("\uE892", 15), 36, delegate { Step(-1); }); back.IsEnabled = m != null && m.CanPrevious; keys.Children.Add(back);
            var play = Round(m == null ? "Выбрать музыку" : m.Playing ? "Пауза" : "Воспроизвести", Sign(m != null && m.Playing ? "\uE769" : "\uE768", 20), 36, delegate { Step(0); }); play.Margin = new Thickness(4, 0, 4, 0); play.IsEnabled = m == null || m.CanPlay; keys.Children.Add(play);
            var next = Round("Вперёд", Sign("\uE893", 15), 36, delegate { Step(1); }); next.IsEnabled = m != null && m.CanNext; keys.Children.Add(next); return row;
        }
    }

    // ==================================================================== Spotify
    class SpotifyModule : PlayerModule
    {
        protected override string Id { get { return "spotify"; } }
        protected override string Title { get { return "Spotify"; } }
        protected override string Program { get { return "Spotify"; } }
        protected override string Address { get { return "spotify:"; } }
        protected override string Cover { get { return "Медиатека Spotify"; } }
        protected override bool Owns(string app) { return app.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0; }
        protected override bool Runs(ClientPresence apps) { return apps.Spotify; }
        protected override FrameworkElement Logo(double size) { return WidgetArt.Spotify(size); }
        protected override void Choose() { ToggleLibrary(); }

        SpotifyWindow browser;
        protected override bool Using { get { return browser != null && browser.Using; } }
        protected override void End() { CloseBrowser(); base.End(); }
        protected override void Seen(bool on) { base.Seen(on); if (!on) browser?.Close(); }
        protected override void Song(CcMusic m) { if (browser != null && browser.IsOpen) browser.Music(m); }
        protected override void Gone() { CloseBrowser(); }
        void CloseBrowser() { var w = browser; browser = null; w?.Dispose(); }
        protected override void Changed()
        {
            if (browser == null || browser.Light == Theme.Light) return;
            bool open = browser.IsOpen; CloseBrowser(); if (open) ToggleLibrary();
        }
        internal virtual void ToggleLibrary()
        {
            try
            {
                if (browser == null) browser = new SpotifyWindow(Step);
                if (browser.IsOpen) { browser.Close(); return; }
                Shell.Claim(); browser.Music(music); browser.Open(Spot, true);
            }
            catch (Exception e) { Log.Error("spotify window", e); CloseBrowser(); }
        }
        protected override void More(List<DockMenu.Entry> entries)
        {
            if (there != false) entries.Add(new DockMenu.Entry(browser != null && browser.IsOpen ? "Скрыть медиатеку" : "Показать медиатеку", ToggleLibrary));
        }
    }

    // ==================================================================== Yandex Music
    // Its window tells UI Automation nothing about playlists and songs, so there is no library here: the cover opens the program.
    class YandexModule : PlayerModule
    {
        internal const string Exe = "Яндекс Музыка";
        protected override string Id { get { return "yandex"; } }
        protected override string Title { get { return "Яндекс Музыка"; } }
        protected override string Whom { get { return "Яндекс Музыку"; } }
        protected override string Whose { get { return "Яндекс Музыки"; } }
        protected override string Closed { get { return "Не запущена"; } }
        protected override int Rank { get { return 1; } }           // outside of Spotify
        protected override string Program { get { return Exe; } }
        protected override string Address { get { return "yandexmusic:"; } }
        protected override string Cover { get { return "Открыть Яндекс Музыку"; } }
        protected override bool Owns(string app) { return app.IndexOf("yandex.desktop.music", StringComparison.OrdinalIgnoreCase) >= 0; }
        protected override bool Runs(ClientPresence apps) { return apps.Yandex; }
        protected override FrameworkElement Logo(double size) { return WidgetArt.Yandex(size); }
        protected override void Choose() { OpenApp(); }
    }

    // ==================================================================== Discord
    class DiscordModule : Island
    {
        protected override string Id { get { return "discord"; } }
        protected override string Title { get { return "Discord"; } }
        protected override bool OnLeft { get { return true; } }
        protected override double Wide(bool small) { return small ? 177 : Features.Config.DiscordIcon ? 333 : 275; }
        protected override bool Off { get { return there == false; } }

        DiscordLink link; DiscordState now = new DiscordState(); string id; internal static DiscordState Fake; // for the tests
        bool? there;
        protected override void Begin()
        {
            AppIndex.Acquire(); id = Features.Config.DiscordId;
            link = new DiscordLink(id, s => ui.BeginInvoke(new Action(delegate
            {
                if (stopped) return;
                s = Fake ?? s;
                if (s.Stage == DiscordStage.Ready && Fake == null) there = true;
                if (now.Same(s)) return;
                bool membersOnly = now.SameCard(s);
                now = s;
                if (now.Stage == DiscordStage.Off || there == false) WidgetClients.ProgramsChanged();
                if (window != null) window.State(now);
                if (membersOnly) { RefreshStrip(); return; }
                Fill();
            })));
        }
        protected override void End() { Drop(); link.Stop(); AppIndex.Release(); }
        protected override void Clients(ClientPresence apps)
        {
            if (stopped || there == apps.Discord || Fake != null) return;
            there = apps.Discord;
            if (!apps.Discord)
            {
                wanted = false;
                now = new DiscordState { Stage = id == "" ? DiscordStage.NoId : DiscordStage.Off };
                if (window != null) window.State(now);
            }
            else if (link != null) link.Wake();
            ClientChanged();
        }
        DiscordWindow window; bool wanted, icon = Features.Config.DiscordIcon;
        void Drop() { var w = window; window = null; if (w != null) w.Dispose(); }
        protected override bool Using { get { return window != null && window.Using; } }
        // With the Dock the window goes and comes, but not again by itself after a game has covered it.
        protected override void Seen(bool on)
        {
            if (on) { if (wanted) { wanted = false; List(false); } }
            else
            {
                if (window != null) { wanted = window.IsOpen && !(Spot.Monitor != null && Shell.IsFullscreen(Spot.Monitor)); window.Close(); }
            }
        }
        void List(bool focus)
        {
            try { if (window == null) window = new DiscordWindow(link, now, OpenApp); if (window.IsOpen) window.Close(); else { if (focus) Shell.Claim(); window.Open(Spot, focus); } } catch (Exception e) { Log.Error("discord", e); Drop(); }
        }
        protected override void Changed() { if (window != null && window.Light != Theme.Light) { bool open = window.IsOpen; Drop(); if (open) List(false); } if (icon != Features.Config.DiscordIcon) { icon = !icon; Fill(); Reflow(); } if (Features.Config.DiscordId == id) return; id = Features.Config.DiscordId; link.Use(id); }
        protected override void OpenApp() { Bring("Discord", delegate { StartApp("Discord", "discord:"); }); }
        protected override void More(List<DockMenu.Entry> l) { if (there != false && now.Stage == DiscordStage.Ready) l.Add(new DockMenu.Entry(window != null && window.IsOpen ? "Скрыть каналы" : "Показать каналы", delegate { List(true); })); l.Add(new DockMenu.Entry("Настройка…", delegate { Program.Open("--settings"); })); }

        void Click()
        {
            switch (now.Stage) { case DiscordStage.NoId: Program.Open("--settings"); break; case DiscordStage.NoConsent: case DiscordStage.Refused: link.Consent(); break; case DiscordStage.Ready: List(true); break; default: if (window != null && window.IsOpen) window.Close(); else OpenApp(); break; }
        }
        protected override FrameworkElement Build()
        {
            strip = null; quick = null;
            if (there == false) return ClosedClient(WidgetArt.Discord(Pic));
            var s = now; bool ready = s.Stage == DiscordStage.Ready; string first, second;
            switch (s.Stage)
            {
                case DiscordStage.NoId: first = "Discord"; second = "Укажите Client ID"; break;
                case DiscordStage.Off: first = "Discord"; second = there == true ? "Нет связи с Discord" : "Проверка…"; break;
                case DiscordStage.NoConsent: first = "Discord"; second = "Войти в Discord"; break;
                case DiscordStage.Asking: first = "Discord"; second = "Разрешите доступ"; break;
                case DiscordStage.Refused: first = "Нет доступа"; second = s.Error ?? "Повторить вход"; break;
                case DiscordStage.Joining: first = "Discord"; second = "Подключение…"; break;
                default: first = s.InChannel ? (string.IsNullOrEmpty(s.Channel) ? "Звонок" : s.Channel) : "Не в канале"; second = s.InChannel ? s.Guild ?? "" : "Discord"; break;
            }
            if (!ready)
            {
                string action = s.Stage == DiscordStage.NoId ? "Настроить" :
                    s.Stage == DiscordStage.NoConsent || s.Stage == DiscordStage.Refused ? "Подключить" :
                    s.Stage == DiscordStage.Off && there == true ? "Открыть" : null;
                return ClientStatus(WidgetArt.Discord(Pic), second, action, Click);
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(small ? 9 : 15, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            if (small || Features.Config.DiscordIcon)
            {
                quick = Plain(first + ", " + second, Face(s), Pic, Click);
                quick.Margin = new Thickness(small ? 0 : -6, 0, small ? 8 : 12, 0); row.Children.Add(quick);
            }
            if (!small)
            {
                strip = new DockPanel { Margin = new Thickness(0, 3, 0, 0), Height = 23 };
                var label = new ChatLabel(first, 13.5, FontWeights.SemiBold) { ToolTip = first };
                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { label, strip } };
                var b = Plain(first + ", " + second, info, 144, Click);
                b.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(b);
            }
            RefreshStrip();
            bool off = s.Mute || s.Deaf;
            row.Children.Add(Toggle(off ? "Включить микрофон" : "Выключить микрофон", "\uE720", ready && off, ready, delegate { if (s.Deaf) link.Set(false, false); else link.Set(!s.Mute, null); }));
            var ear = Toggle(s.Deaf ? "Включить звук" : "Выключить звук", "\uE7F6", ready && s.Deaf, ready, delegate { link.Set(null, !s.Deaf); }); ear.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(ear); return row;
        }
        DockPanel strip;
        MenuBarModule.FlatButton quick;
        void RefreshStrip()
        {
            var people = now.InChannel ? now.Members : null;
            string guild = now.InChannel ? now.Guild ?? "" : "Discord";
            if (quick != null) quick.ToolTip = (now.Channel ?? "Discord") + (people != null && people.Count > 0 ?
                Environment.NewLine + string.Join(", ", people.Take(8).Select(p => p.Name)) + (people.Count > 8 ? "…" : "") : "");
            if (strip == null) return;
            strip.Children.Clear();
            if (people != null && people.Count > 0)
            {
                var icons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 6, 0) };
                foreach (var member in people.Take(3))
                {
                    var avatar = DiscordFaces.Tile(member.Name, member.Icon, 19, 9.5);
                    var item = new Border { BorderBrush = Theme.DockSolid, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(11),
                        ToolTip = member.Name, Margin = new Thickness(icons.Children.Count > 0 ? -4 : 0, 0, 0, 0), Child = avatar };
                    AutomationProperties.SetName(item, member.Name);
                    icons.Children.Add(item);
                }
                if (people.Count > 3) icons.Children.Add(new ChatLabel("+" + (people.Count - 3), 11, FontWeights.SemiBold) { Margin = new Thickness(3, 0, 0, 0) });
                DockPanel.SetDock(icons, Dock.Left); strip.Children.Add(icons);
            }
            strip.Children.Add(new ChatLabel(guild, 12, FontWeights.Normal, Theme.DockDetail) { ToolTip = guild });
        }
        FrameworkElement Face(DiscordState s)
        {
            if (s.InChannel && s.GuildId != null && s.Guild != null && Features.Config.DiscordIcon && DiscordFaces.Address(s.Icon) != null)
            {
                var image = DiscordFaces.Tile(s.Guild, s.Icon, Pic, Theme.CardRadius);
                var badge = new Border { Background = Theme.DockSolid, Padding = new Thickness(1.5), CornerRadius = new CornerRadius(6),
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, -3, -3), Child = WidgetArt.Discord(19) };
                return new Grid { Children = { image, badge } };
            }
            return WidgetArt.Discord(Pic);
        }
        // Off is red with a line through it.
        static MenuBarModule.FlatButton Toggle(string name, string glyph, bool off, bool ready, Action click)
        {
            Brush red = Theme.ErrorText; var g = new Grid { Width = 26, Height = 26 }; g.Children.Add(Sign(glyph, 18, off ? red : null));
            if (off) g.Children.Add(new System.Windows.Shapes.Line { X1 = 4, Y1 = 4, X2 = 22, Y2 = 22, Stroke = red, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            var b = Round(name, g, 42, click); b.NormalBrush = off ? Theme.Duo(0x4D350605, 0x66FFF4F3) : Theme.Duo(0x1FFFFFFF, 0x12000000); if (off) b.HoverBrush = MenuBarModule.FlatButton.Deeper(b.NormalBrush); b.IsEnabled = ready; return b;
        }
    }
}
