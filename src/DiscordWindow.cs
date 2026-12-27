// The servers and channels of Discord over its island. A voice channel is joined in the running Discord, through its own local interface
// (DiscordLink.cs). That interface cannot read or write messages, so a text channel opens as Discord's own web page beside the list; the
// user signs in there once. Of that page only the part right of its own lists is shown; the page itself is not changed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacShell
{
    // A part of our window for the web page, which is larger than it: what lies outside is cut off.
    class Pane : System.Windows.Forms.NativeWindow
    {
        public Pane(IntPtr parent) { CreateHandle(new System.Windows.Forms.CreateParams { Caption = "", Width = 10, Height = 10, Style = 0x40000000 | 0x02000000 | 0x04000000, ExStyle = 0x10000, Parent = parent }); } // child, clipped; a control parent
    }

    partial class DiscordWindow : IslandWindow
    {
        const double Rail = 64, List = 312, Side = 780; const string Site = "https://discord.com"; // Side: from this width on the list and the chat stand beside each other
        readonly DiscordLink link; readonly Action app; readonly DispatcherTimer rest, look; DiscordState now; readonly Grid body = new Grid(); readonly Grid lists = new Grid { HorizontalAlignment = HorizontalAlignment.Left }; readonly StackPanel rail = new StackPanel { Margin = new Thickness(0, 10, 0, 10) }, rows = new StackPanel { Margin = new Thickness(8, 4, 8, 10) };
        readonly TextBox find; readonly MacText hint; readonly Border area = new Border(); readonly MenuBarModule.FlatButton back, full; readonly ScrollViewer scroll, left;
        List<DiscordServer> servers; string server; List<DiscordChannel> channels; string failed, busy; readonly List<string> recent = new List<string>(); int run;
        Pane pane; WebView web; bool ready; string text, title; int cut; bool sign, loaded; // loaded: the page is there and listens; sign: the page asks to sign in, and has the whole window; text: the channel whose chat is open; cut: how much of the page's left side stays hidden, in pixels of the page
        protected override string Folder { get { return Place("Discord"); } }
        bool Chat { get { return text != null; } } bool Beside { get { return !(Chat && sign) && win.ActualWidth / Zoom >= Side; } } double Zoom { get { return scale / System.Windows.Interop.HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice.M11; } }

        public DiscordWindow(DiscordLink link, DiscordState now, Action app) : this(link, now, app, new Action[2], null) { }
        DiscordWindow(DiscordLink link, DiscordState now, Action app, Action[] go, object x) : this(link, now, app, go, Button("\uE72B", "К списку каналов", delegate { go[0](); }), Button("\uE8A7", "Открыть в приложении Discord", delegate { go[1](); })) { }
        DiscordWindow(DiscordLink link, DiscordState now, Action app, Action[] go, MenuBarModule.FlatButton back, MenuBarModule.FlatButton full) : base("Каналы Discord", "Discord", "discord", 400, 640, 320, 400, true, back, full)
        {
            this.link = link; this.now = now; this.app = app; this.back = back; this.full = full; go[0] = Back; go[1] = delegate { string t = text; Close(); if (!string.IsNullOrEmpty(t)) link.Show(t); app(); };
            find = new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Theme.Text, CaretBrush = Theme.Accent, SelectionBrush = Theme.Accent, FontFamily = ChatLabel.Family, FontSize = 14, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 100, ContextMenu = null, Padding = new Thickness(0), FocusVisualStyle = null }; AutomationProperties.SetName(find, "Найти канал");
            hint = MenuBarModule.Label("Найти канал", 13); hint.Foreground = Theme.SubText; hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0); var glass = MenuBarModule.Glyph("\uE721", 12); glass.Foreground = Theme.SubText; glass.Margin = new Thickness(0, 0, 7, 0); DockPanel.SetDock(glass, Dock.Left);
            var field = new Border { Height = 30, CornerRadius = new CornerRadius(Theme.ControlRadius), Background = Theme.Hover, Padding = new Thickness(10, 0, 8, 0), Margin = new Thickness(12, 10, 12, 4), Child = new DockPanel { Children = { glass, new Grid { Children = { hint, find } } } } }; DockPanel.SetDock(field, Dock.Top);
            find.TextChanged += delegate { hint.Visibility = find.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; Filter(); }; find.PreviewKeyDown += delegate (object s, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; if (find.Text.Length > 0) find.Text = ""; else Close(); } };
            left = new ScrollViewer { Content = rail, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false }; scroll = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            settled.Tick += delegate { VisiblePeople(); };
            scroll.ScrollChanged += (s, e) => { Realize(scroll, rows); if (e.VerticalChange != 0) AfterScroll(); };
            left.ScrollChanged += delegate { Realize(left, rail); };
            lists.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Rail) }); lists.ColumnDefinitions.Add(new ColumnDefinition()); var edge = new Border { Background = Theme.Hover, Child = left }; lists.Children.Add(edge); var main = new DockPanel { Children = { field, scroll } }; Grid.SetColumn(main, 1); lists.Children.Add(main);
            body.Children.Add(area); body.Children.Add(lists); room.Child = body; ReadRecent();
            rest = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(10) }; rest.Tick += delegate { rest.Stop(); if (!IsOpen) EndWeb(); };
            look = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(6) }; look.Tick += delegate { if (IsOpen && lists.IsVisible) People(); }; Arrange();
        }

        // ---------------------------------------------------------------- the window
        protected override void Opening()
        {
            rest.Stop(); look.Start(); busy = null;
            string at = now.GuildId ?? server ?? recent.FirstOrDefault();
            if (!Chat && at != null && at != server) { ResetChannels(); server = at; Servers(); }
            if (channels != null)
            {
                SyncSelected(); Rows();
                if (unchecked(Environment.TickCount - fetched) < 30000) { People(); Arrange(); return; }
            }
            Ask(); Arrange();
        }
        protected override void Opened() { if (Chat && sign) Stretch(900, 640); if (ready && Chat) web.Show(true); }
        protected override void Closed() { look.Stop(); CancelBatch(); try { if (ready) web.Show(false); } catch (Exception e) { Log.Error("discord", e); EndWeb(); } finally { rest.Start(); } }
        protected override void Moved() { if (web != null) web.Moved(); }
        protected override void Focus() { if (find.IsKeyboardFocusWithin || (Chat && lists.IsMouseOver)) return; if (ready && Chat) web.Focus(); else if (lists.IsVisible) find.Focus(); }
        protected override void Fit() { Arrange(); Lay(); }
        protected override void Ended() { rest.Stop(); look.Stop(); CancelBatch(); EndWeb(); if (pane != null) pane.DestroyHandle(); }
        void Arrange()
        {
            bool side = Beside; lists.Visibility = !Chat || side ? Visibility.Visible : Visibility.Collapsed; area.Visibility = Chat ? Visibility.Visible : Visibility.Collapsed; lists.Width = Chat && side ? List : double.NaN; lists.HorizontalAlignment = Chat && side ? HorizontalAlignment.Left : HorizontalAlignment.Stretch; area.Margin = new Thickness(side ? List : 0, 0, 0, 0);
            back.Visibility = Chat ? Visibility.Visible : Visibility.Collapsed; var s = servers == null ? null : servers.FirstOrDefault(i => i.Id == server); name.SetCaption(Chat && sign ? "Вход в Discord" : Chat && !side ? title == null ? "Discord" : "# " + title : s != null ? s.Name : "Discord");
        }
        // The place of the page: the free part of the window, and in it the page moved to the left by its own lists.
        void Lay()
        {
            if (pane == null) return; RECT r; MissionNative.GetClientRect(hwnd, out r); int x = Chat && Beside ? (int)Math.Round(List * scale) : 0, y = (int)Math.Round(Head * scale), w = Math.Max(1, r.Right - x), h = Math.Max(1, r.Bottom - y);
            Native.SetWindowPos(pane.Handle, IntPtr.Zero, x, y, w, h, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER | (Chat && ready ? Native.SWP_SHOWWINDOW : 0x80)); if (web != null) web.Place(new RECT { Left = -cut, Top = 0, Right = Math.Max(w, (int)Math.Round((loaded || sign ? 500 : 900) * scale) - cut), Bottom = h }); // on a narrow page Discord offers no sign-in and says nothing: until it has answered it gets a wide one
        }

        // ---------------------------------------------------------------- the lists
        int fetched, request;
        void ResetChannels()
        {
            CancelBatch(); run++; channels = null; views.Clear(); cursor = 0; failed = busy = null;
        }
        void SyncSelected()
        {
            if (now.ChannelId == null || now.Members == null || channels == null) return;
            var c = channels.FirstOrDefault(x => x.Id == now.ChannelId);
            if (c != null) UpdatePeople(c, now.Members);
        }
        public void State(DiscordState s)
        {
            var old = now; now = s;
            if (s.Stage != DiscordStage.Ready)
            {
                if (old.Stage == DiscordStage.Ready)
                {
                    request++; ResetChannels(); servers = null; rail.Children.Clear(); rows.Children.Clear(); ordered.Clear();
                    if (Chat) Back();
                }
                if (IsOpen) { Rows(); Arrange(); }
                return;
            }
            if (old.Stage != DiscordStage.Ready) { if (IsOpen) Ask(); return; }
            if (!IsOpen) return;
            if (old.ChannelId != s.ChannelId) { busy = null; CancelBatch(); Rows(); People(); }
            if (old.Members != s.Members) SyncSelected();
        }
        void Say(Action a) { win.Dispatcher.BeginInvoke(new Action(delegate { if (!disposed) try { a(); } catch (Exception e) { Log.Error("discord window", e); } })); }
        void Ask()
        {
            if (now.Stage != DiscordStage.Ready) { Rows(); return; }
            int mine = ++request;
            link.Servers(l => Say(delegate
            {
                if (mine != request || now.Stage != DiscordStage.Ready) return;
                if (l == null) { failed = "Discord не показал список серверов"; Rows(); return; }
                failed = null;
                bool same = servers != null && servers.Select(i => i.Id + i.Name + i.Icon).SequenceEqual(l.Select(i => i.Id + i.Name + i.Icon));
                servers = l;
                if (!l.Any(i => i.Id == server))
                {
                    ResetChannels(); same = false;
                    server = l.Any(i => i.Id == recent.FirstOrDefault()) ? recent[0] : l.Select(i => i.Id).FirstOrDefault();
                }
                if (!same || rail.Children.Count == 0) Servers();
                Arrange(); Load();
            }));
            if (channels == null) Rows();
        }
        void Load()
        {
            string of = server; int mine = ++run; CancelBatch();
            if (of == null) { Rows(); return; }
            link.Channels(of, l => Say(delegate
            {
                if (mine != run || of != server) return;
                if (l == null) { ResetChannels(); failed = "Discord не показал каналы"; Rows(); return; }
                var old = (channels ?? new List<DiscordChannel>()).ToDictionary(c => c.Id);
                channels = new List<DiscordChannel>(l.Count);
                var seen = new HashSet<string>();
                foreach (var c in l)
                {
                    if (!seen.Add(c.Id)) continue;
                    DiscordChannel cached;
                    if (old.TryGetValue(c.Id, out cached) && cached.Type == c.Type && cached.Name == c.Name)
                    { if (c.Position >= 0) cached.Position = c.Position; channels.Add(cached); continue; }
                    views.Remove(c.Id); channels.Add(c);
                }
                foreach (var id in old.Keys) if (!seen.Contains(id)) views.Remove(id);
                failed = null; fetched = Environment.TickCount;
                SyncSelected(); Rows(); People();
            }));
        }
        void Pick(string id, bool click)
        {
            if (id == server && channels != null && failed == null) { scroll.ScrollToTop(); return; }
            request++; ResetChannels(); server = id;
            if (find.Text.Length > 0) find.Text = "";
            scroll.ScrollToTop(); if (click) Used(id); Servers(); Arrange(); Rows(); Load();
        }
        void Servers()
        {
            rail.Children.Clear(); if (servers == null) return; var first = servers.Count > 8 ? recent.Select(r => servers.FirstOrDefault(s => s.Id == r)).Where(s => s != null).Take(4).ToList() : new List<DiscordServer>();
            foreach (var s in first) rail.Children.Add(new Border { Height = 52, Tag = s });
            if (first.Count > 0) rail.Children.Add(new Border { Height = 1, Background = Theme.Rule, Margin = new Thickness(16, 5, 16, 5) });
            foreach (var s in servers.Except(first)) rail.Children.Add(new Border { Height = 52, Tag = s });
            Realize(left, rail);
        }
        FrameworkElement Server(DiscordServer s)
        {
            var g = new Grid { Height = 52 }; bool on = s.Id == server; if (on) g.Children.Add(new Border { Width = 4, Height = 30, CornerRadius = new CornerRadius(0, 2, 2, 0), Background = Theme.Text, HorizontalAlignment = HorizontalAlignment.Left });
            var b = new MenuBarModule.FlatButton(DiscordFaces.Tile(s.Name, s.Icon, 44, 14), new Thickness(0), 14) { Width = 44, Height = 44, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ToolTip = s.Name, HoverBrush = Brushes.Transparent }; AutomationProperties.SetName(b, s.Name + (on ? ", выбран" : "")); ToolTipService.SetPlacement(b, System.Windows.Controls.Primitives.PlacementMode.Right); ToolTipService.SetInitialShowDelay(b, 250);
            b.Click += delegate { Pick(s.Id, true); }; g.Children.Add(b); return g;
        }
        // A click on a voice channel; null: leave the one we are in.
        void Join(DiscordChannel c)
        {
            if (busy != null) return; string id = c == null ? null : c.Id; busy = id ?? ""; if (c != null) Used(server); Rows();
            link.Join(id, ok => Say(delegate { if (busy != (id ?? "")) return; busy = null; Rows(); if (!ok) { var t = Notice("Discord не пустил в этот канал"); t.Margin = new Thickness(12, 10, 12, 6); rows.Children.Insert(0, t); } }));
            var late = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) }; late.Tick += delegate { late.Stop(); if (!disposed && busy == (id ?? "")) { busy = null; Rows(); } }; late.Start();
        }
        // The last servers used stand on top; their numbers are kept in a small file.
        string RecentFile { get { return Path.Combine(Folder, "recent"); } }
        void ReadRecent() { try { if (File.Exists(RecentFile)) recent.AddRange(File.ReadAllText(RecentFile).Split(' ').Where(DiscordLink.Number).Take(8)); } catch (Exception e) { Log.Error("discord", e); } }
        void Used(string id) { if (id == null || recent.FirstOrDefault() == id) return; recent.Remove(id); recent.Insert(0, id); if (recent.Count > 8) recent.RemoveRange(8, recent.Count - 8); try { Directory.CreateDirectory(Folder); File.WriteAllText(RecentFile, string.Join(" ", recent)); } catch (Exception e) { Log.Error("discord", e); } }

        // ---------------------------------------------------------------- a text channel
        void Read(DiscordChannel c)
        {
            text = c.Id; title = c.Name; path = "/channels/" + server + "/" + c.Id; Used(server); Rows(); Arrange(); if (web == null) BeginWeb(); else if (ready) { if (sign) { Stretch(900, 640); Go(); } else if (!loaded) Go(); else web.Post(path); Lay(); web.Show(true); web.Focus(); } else Lay();
        }
        // A stranger who asks for a channel is shown a card "open in the app" and never the sign-in, so whoever is not known to be signed in
        // goes by way of the sign-in page; for somebody who is signed in after all Discord leaves it by itself.
        string path; bool knock; void Go(bool again = false) { loaded = false; knock = !again && !File.Exists(KnownFile); web.Navigate(Site + (knock ? "/login" : path)); }
        string KnownFile { get { return Path.Combine(Folder, "signed-in"); } }
        void Known(bool on) { try { if (on == File.Exists(KnownFile)) return; if (on) File.WriteAllText(KnownFile, ""); else File.Delete(KnownFile); } catch (Exception e) { Log.Error("discord", e); } }
        void Back() { text = null; Stretch(0, 0); try { if (ready) web.Show(false); } catch (Exception e) { Log.Error("discord", e); EndWeb(); } Rows(); Arrange(); Lay(); if (InFront) find.Focus(); }
        static bool Ours(Uri u) { return u.Scheme == "https" && u.Host == "discord.com" && u.IsDefaultPort && u.UserInfo.Length == 0 || u.AbsoluteUri == "about:blank"; }
        void BeginWeb()
        {
            area.Child = Notice("Загрузка чата…"); if (pane == null) pane = new Pane(hwnd); cut = 0; WebView w = null; // shown from the start: hidden, the page would not finish loading
            w = web = new WebView(pane.Handle, Folder, Ours, TelegramWindow.Outside, delegate (string error)
            {
                if (w != web) return; if (error != null) { Failed(w, error); return; } ready = true; w.Colours(Light, Light ? 0xFFFFFFu : 0x1A1A1Eu); Lay(); w.Show(IsOpen && Chat); if (path != null) Go(); if (IsOpen && Chat && InFront) w.Focus();
            });
            w.Frames = u => u.Scheme == "https" || u.Scheme == "about" || u.Scheme == "blob" || u.Scheme == "data"; // the page itself says which sites may stand in it: players, the check for robots
            w.Failed += delegate { Failed(w, "Не удалось загрузить Discord"); }; w.Script = Script; w.Message += Hear; w.Begin();
        }
        void Failed(WebView w, string error) { win.Dispatcher.BeginInvoke(new Action(delegate { if (w != web || disposed) return; EndWeb(); area.Child = Notice(error, "Повторить", delegate { EndWeb(); BeginWeb(); }); Lay(); })); }
        void EndWeb() { ready = loaded = false; cut = 0; if (sign) { sign = false; if (!disposed) { Stretch(0, 0); Arrange(); } } var w = web; web = null; if (w != null) w.Dispose(); if (pane != null) Native.ShowWindow(pane.Handle, Native.SW_HIDE); if (!disposed && !IsOpen) { text = null; } }

        // Only two things are heard from the page: its address and where its chat begins.
        static readonly Regex Told = new Regex(@"\A([0-9]{1,5}) ([0-9.]{1,6}) (login|chat|other|lost) ?([0-9]{0,22}) ?([0-9]{0,22})\z");
        void Hear(string s)
        {
            var m = Told.Match(s); if (!m.Success) return; double ratio; if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out ratio)) return; int left = (int)Math.Round(int.Parse(m.Groups[1].Value) * ratio); bool login = m.Groups[3].Value == "login";
            if (m.Groups[3].Value == "lost") { Known(false); if (!loaded && !knock && path != null) Go(); return; }
            bool other = m.Groups[3].Value == "other"; if (m.Groups[3].Value == "chat") Known(true); else if (login) Known(false); if ((sign || knock) && other && path != null) { sign = false; Stretch(0, 0); Arrange(); Lay(); Go(true); return; } // signed in: now to the channel that was asked for
            if (login != sign) { sign = login; if (Chat) { if (login) Stretch(900, 640); else Stretch(0, 0); } Arrange(); } cut = login || other || left > 700 * scale ? 0 : left; loaded = !login; Lay();
            string to = m.Groups[5].Value; if (login || !Chat || to == text) return; if (other) { title = null; text = ""; Rows(); Arrange(); return; } // a link in the chat has led somewhere else: never name a channel that is not the one on show
            var c = channels == null ? null : channels.FirstOrDefault(i => i.Id == to); text = to; title = c == null ? null : c.Name; path = "/channels/" + m.Groups[4].Value + "/" + to; Rows(); Arrange();
        }
        // Tells the place of the chat, and goes to another channel without loading everything again; if that does not work, by loading.
        const string Script = @"(function () {
  if (window.top !== window || location.host !== 'discord.com' || !window.chrome || !chrome.webview) return;
  var last = '', run = 0, since = Date.now(), lost = false;
  function look() {
    var m = location.pathname.match(/^\/channels\/(\d+)\/(\d+)/), e = m && document.querySelector('main'), x = 0, ask = /^\/(login|register)/.test(location.pathname) || !e && !!document.querySelector('input[name=""password""]');
    if (m && !e && !ask) {
      if (!lost && Date.now() - since > 8000 && document.querySelector('[class*=""authBox""], [class*=""characterBackground""]')) { lost = true; chrome.webview.postMessage('0 1 lost'); }
      return;
    }
    if (e) { var c = e.closest('[class*=""chat_""]') || e; x = Math.max(0, Math.round(c.getBoundingClientRect().left)); }
    var s = x + ' ' + String(devicePixelRatio).slice(0, 6) + ' ' + (ask ? 'login' : m ? 'chat ' + m[1] + ' ' + m[2] : 'other');
    if (s !== last) { last = s; chrome.webview.postMessage(s); }
  }
  chrome.webview.addEventListener('message', function (e) {
    var to = String(e.data), m = to.match(/^\/channels\/\d+\/(\d+)$/); if (!m || location.pathname === to) return; var mine = ++run;
    history.pushState({}, '', to); dispatchEvent(new PopStateEvent('popstate', { state: {} }));
    setTimeout(function () { if (mine === run && location.pathname === to && !document.querySelector('main [class*=""emptyChannel""], main [class*=""forum""], main [class*=""grid""]') && !document.querySelector('[id^=""chat-messages-' + m[1] + '""]')) location.assign(to); }, 2500);
  });
  function schedule() {
    if (document.hidden) return;
    look();
    pending = setTimeout(schedule, last ? 850 : 240);
  }
  var pending = 0;
  function refresh() { clearTimeout(pending); schedule(); }
  addEventListener('resize', refresh); addEventListener('popstate', refresh);
  document.addEventListener('visibilitychange', refresh); schedule();
})();";
    }
}
