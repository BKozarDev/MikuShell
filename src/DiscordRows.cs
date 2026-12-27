using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MacShell
{
    partial class DiscordWindow
    {
        // Retain channel controls across filter changes, voice updates and text navigation.
        // A participant change replaces only the affected roster, without resetting scroll.
        sealed class ChannelView
        {
            public DiscordChannel Channel;
            public Border Button;
            public StackPanel Roster;
            public bool Here, Selected, Joining;
        }
        readonly Dictionary<string, ChannelView> views = new Dictionary<string, ChannelView>();
        readonly List<FrameworkElement> ordered = new List<FrameworkElement>();
        FrameworkElement voiceHead, textHead;
        DispatcherOperation filter;

        void Filter()
        {
            if (filter != null) return;
            filter = win.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
            {
                filter = null; if (!disposed) { Rows(); scroll.ScrollToTop(); AfterScroll(); }
            }));
        }
        static FrameworkElement Top(FrameworkElement e) { e.Margin = new Thickness(12, 88, 12, 0); return e; }
        static FrameworkElement Heading(string caption)
        {
            return new ChatLabel(caption, 12, FontWeights.SemiBold, Theme.SubText)
            { Height = 18, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 11, 0, 5) };
        }
        void Rows()
        {
            ordered.Clear();
            if (now.Stage != DiscordStage.Ready)
                ordered.Add(Top(now.Stage == DiscordStage.Joining ? Notice("Подключение к Discord…") : Notice("Нет связи с Discord", "Открыть Discord", app)));
            else if (failed != null) ordered.Add(Top(Notice(failed, "Повторить", Ask)));
            else if (channels == null) ordered.Add(Top(Notice(servers != null && servers.Count == 0 ? "Серверов пока нет" : "Загрузка каналов…")));
            else
            {
                string f = find.Text.Trim();
                var matches = channels.Where(c => f.Length == 0 || c.Name.IndexOf(f, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
                if (matches.Count == 0) ordered.Add(Top(Notice(f.Length == 0 ? "Здесь нет каналов" : "Ничего не найдено")));
                if (voiceHead == null) { voiceHead = Heading("Голосовые"); textHead = Heading("Текстовые"); }
                Part(voiceHead, matches.Where(c => c.Voice).OrderBy(c => c.Position));
                Part(textHead, matches.Where(c => c.Text));
            }
            // Leave the common prefix in place. Replacing a single highlighted button
            // does not have to unload every avatar on the server.
            var keep = new HashSet<FrameworkElement>(ordered);
            for (int i = rows.Children.Count - 1; i >= 0; --i)
                if (!keep.Contains((FrameworkElement)rows.Children[i])) rows.Children.RemoveAt(i);
            for (int i = 0; i < ordered.Count; i++)
            {
                var next = ordered[i];
                if (i < rows.Children.Count && rows.Children[i] == next) continue;
                if (i < rows.Children.Count && rows.Children.Contains(next)) rows.Children.Remove(next);
                rows.Children.Insert(i, next);
            }
            Realize(scroll, rows);
        }

        static double HeightOf(DiscordChannel c)
        {
            return 33 + (c.Voice && c.People != null && c.People.Count > 0 ? 7 + c.People.Count * 30 : 0);
        }
        // Keep exact scroll extents using cheap empty slots. Build buttons, text, avatars
        // and emoji only near the viewport. A wider release margin avoids churn on reversal.
        void Realize(ScrollViewer view, StackPanel content)
        {
            double offset = view.VerticalOffset, viewport = view.ViewportHeight > 0 ? view.ViewportHeight : 640;
            double top = content.Margin.Top, end = offset + viewport;
            foreach (FrameworkElement child in content.Children)
            {
                double bottom = top + (double.IsNaN(child.Height) ? child.ActualHeight : child.Height) + child.Margin.Top + child.Margin.Bottom;
                var host = child as Border;
                if (host != null && (host.Tag is ChannelView || host.Tag is DiscordServer))
                {
                    var v = host.Tag as ChannelView;
                    if (host.Child == null && bottom >= offset - 160 && top <= end + 160)
                        host.Child = v == null ? Server((DiscordServer)host.Tag) : Row(v);
                    else if (host.Child != null && (bottom < offset - 2 * viewport || top > end + 2 * viewport))
                    {
                        host.Child = null;
                        if (v != null) v.Roster = null;
                    }
                }
                top = bottom;
            }
        }
        void Part(FrameworkElement heading, IEnumerable<DiscordChannel> list)
        {
            bool first = true;
            foreach (var c in list)
            {
                if (first) { ordered.Add(heading); first = false; }
                bool here = c.Voice && c.Id == now.ChannelId, on = here || c.Id == text, joining = c.Id == busy;
                ChannelView v;
                if (!views.TryGetValue(c.Id, out v) || v.Channel != c || v.Here != here || v.Selected != on || v.Joining != joining)
                {
                    v = new ChannelView { Channel = c, Here = here, Selected = on, Joining = joining };
                    v.Button = new Border { Height = HeightOf(c), Tag = v }; views[c.Id] = v;
                }
                ordered.Add(v.Button);
            }
        }
        FrameworkElement Row(ChannelView v)
        {
            var c = v.Channel; bool here = v.Here, on = v.Selected;
            var sign = c.Voice ? MenuBarModule.Glyph("\uE767", 14) : MenuBarModule.Label("#", 17, FontWeights.Medium);
            sign.Foreground = here ? Theme.AccentText : Theme.SubText; sign.Width = 23; DockPanel.SetDock(sign, Dock.Left);
            var caption = new ChatLabel(c.Name, 14, on ? FontWeights.SemiBold : FontWeights.Normal) { ToolTip = c.Name };
            var line = new DockPanel { Height = 33 };
            if (here)
            {
                var x = MenuBarModule.Glyph("\uE778", 13); x.Foreground = Theme.ErrorText; x.HorizontalAlignment = HorizontalAlignment.Center;
                var off = new MenuBarModule.FlatButton(x, new Thickness(0), 13) { Width = 26, Height = 26, ToolTip = "Отключиться" };
                AutomationProperties.SetName(off, "Отключиться от канала");
                off.Click += delegate (object s, RoutedEventArgs e) { e.Handled = true; Join(null); };
                DockPanel.SetDock(off, Dock.Right); line.Children.Add(off);
            }
            else if (v.Joining)
            {
                var w = MenuBarModule.Label("Вход…", Theme.CaptionSize); w.Foreground = Theme.SubText;
                w.Margin = new Thickness(6, 0, 4, 0); DockPanel.SetDock(w, Dock.Right); line.Children.Add(w);
            }
            line.Children.Add(sign); line.Children.Add(caption);
            var content = new StackPanel { Children = { line } };
            if (c.Voice)
            {
                v.Roster = new StackPanel { Margin = new Thickness(23, 0, 3, 7) };
                ShowPeople(v.Roster, c.People);
                content.Children.Add(v.Roster);
            }
            var b = new MenuBarModule.FlatButton(content, new Thickness(8, 0, 6, 0), Theme.ControlRadius) { HorizontalContentAlignment = HorizontalAlignment.Stretch };
            if (on) b.NormalBrush = Theme.Pressed;
            AutomationProperties.SetName(b, (c.Voice ? "Голосовой канал " : "Текстовый канал ") + c.Name + (here ? ", вы здесь" : ""));
            b.Click += delegate { if (!c.Voice) Read(c); else if (!here) Join(c); };
            return b;
        }
        internal static void ShowPeople(StackPanel panel, List<DiscordMember> people)
        {
            int count = people == null ? 0 : people.Count;
            if (panel.Children.Count > count) panel.Children.RemoveRange(count, panel.Children.Count - count);
            panel.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
            for (int i = 0; i < count; ++i)
            {
                var person = people[i];
                if (i < panel.Children.Count)
                {
                    if (person.Equals(((DockPanel)panel.Children[i]).Tag)) continue;
                    panel.Children.RemoveAt(i);
                }
                var row = new DockPanel { Height = 30, ToolTip = person.Name, Tag = person };
                var pic = DiscordFaces.Tile(person.Name, person.Icon, 23, 11.5); pic.Margin = new Thickness(0, 0, 8, 0);
                DockPanel.SetDock(pic, Dock.Left); row.Children.Add(pic);
                if (person.Mute || person.Deaf)
                {
                    var symbol = MenuBarModule.Glyph(person.Deaf ? "\uE74F" : "\uEC54", 13);
                    symbol.Foreground = Theme.SubText; symbol.Margin = new Thickness(6, 0, 0, 0);
                    symbol.ToolTip = person.Deaf ? "Звук выключен" : "Микрофон выключен";
                    DockPanel.SetDock(symbol, Dock.Right); row.Children.Add(symbol);
                }
                row.Children.Add(new ChatLabel(person.Name, 13, FontWeights.Normal, Theme.SubText));
                AutomationProperties.SetName(row, person.Name);
                panel.Children.Insert(i, row);
            }
        }
        void UpdatePeople(DiscordChannel c, List<DiscordMember> members)
        {
            if (members == null || c.People == members || (c.People != null && c.People.SequenceEqual(members))) return;
            c.People = members;
            ChannelView v;
            if (views.TryGetValue(c.Id, out v) && v.Channel == c)
            {
                v.Button.Height = HeightOf(c);
                if (v.Roster != null) ShowPeople(v.Roster, members);
            }
        }

        // Poll a bounded slice of the server. The selected and visible channels come first,
        // then rotate through the remainder instead of starving a long list past item 60.
        const int Batch = 24, Concurrent = 4;
        int cursor, batch, active, started, extra;
        bool reordered, pendingScroll;
        readonly DispatcherTimer settled = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(180) };
        Queue<DiscordChannel> queue;
        bool InView(DiscordChannel c)
        {
            ChannelView v;
            if (!views.TryGetValue(c.Id, out v) || v.Button.Child == null || v.Button.Parent != rows || !v.Button.IsArrangeValid) return false;
            double y = v.Button.TranslatePoint(new Point(), scroll).Y;
            return y < scroll.ViewportHeight && y + v.Button.ActualHeight > 0;
        }
        // A deep scroll or a filter can reveal a channel outside the last batch.
        // Fetch only unknown rosters after motion stops, limited to eight per interval.
        void AfterScroll()
        {
            if (!IsOpen || !lists.IsVisible || channels == null || extra == 0) return;
            settled.Stop(); settled.Start();
        }
        void VisiblePeople()
        {
            settled.Stop();
            if (!IsOpen || !lists.IsVisible || channels == null || now.Stage != DiscordStage.Ready || extra == 0) return;
            if (active != 0) { pendingScroll = true; return; }
            var list = channels.Where(c => c.Voice && c.People == null && InView(c)).Take(extra).ToList();
            if (list.Count == 0) return;
            extra -= list.Count; reordered = false;
            queue = new Queue<DiscordChannel>(list); Next();
        }
        void People()
        {
            if (!IsOpen || channels == null || now.Stage != DiscordStage.Ready || !(lists.IsVisible || !Chat)) return;
            if (active > 0 && unchecked(Environment.TickCount - started) < 10000) return;
            var voice = channels.Where(c => c.Voice).ToList(); if (voice.Count == 0) return;
            active = 0; started = Environment.TickCount; reordered = false; batch++; extra = voice.Count > Batch ? 8 : 0;
            var first = voice.Where(c => c.Id == now.ChannelId).Concat(voice.Where(InView)).Distinct().Take(Batch / 2).ToList();
            int start = cursor % voice.Count;
            var slice = voice.Skip(start).Concat(voice.Take(start)).Except(first).Take(Batch - first.Count).ToList();
            cursor = (start + Math.Max(1, slice.Count)) % voice.Count;
            queue = new Queue<DiscordChannel>(first.Concat(slice));
            Next();
        }
        void Next()
        {
            int mine = batch, version = run;
            while (active < Concurrent && queue.Count > 0)
            {
                var c = queue.Dequeue(); active++;
                link.People(c.Id, (position, list) => Say(delegate
                {
                    if (mine != batch || version != run || !IsOpen) return;
                    --active;
                    if (position >= 0 && c.Position != position) { c.Position = position; reordered = true; }
                    UpdatePeople(c, list);
                    if (queue.Count > 0) Next();
                    else if (active == 0)
                    {
                        if (reordered) Rows();
                        if (pendingScroll) { pendingScroll = false; AfterScroll(); }
                    }
                }));
            }
        }
        void CancelBatch() { settled.Stop(); pendingScroll = false; batch++; active = extra = 0; queue = null; }
    }
}
