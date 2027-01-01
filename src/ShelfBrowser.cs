using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ButtonFace = MacShell.MenuBarModule.FlatButton;
using static MacShell.MenuBarModule;

namespace MacShell
{
    sealed partial class ShelfBrowser : Grid
    {
        readonly bool walls;
        readonly DockPanel page = new DockPanel();
        readonly StackPanel order = new StackPanel { Orientation = Orientation.Horizontal };
        readonly StackPanel tools = new StackPanel { Orientation = Orientation.Horizontal };
        readonly Border modal = new Border { Background = Theme.Frozen(120, 0, 0, 0), Visibility = Visibility.Collapsed };
        readonly Border empty = new Border { VerticalAlignment = VerticalAlignment.Center };
        readonly MacText count = Label("", 13, FontWeights.SemiBold), subtitle = Label("", 12);
        readonly DispatcherTimer filter = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
        readonly ScrollViewer scroll;
        readonly Canvas canvas = new Canvas();
        readonly TextBox search = Field();
        public TextBox Search { get { return search; } }
        public ShelfCatalog Catalog { get; private set; }
        public ShelfPrefs Prefs { get; private set; }
        public Action<ShelfEntry, int> Run;
        public Action Refresh, Save;
        public bool Dialog { get; private set; }
        public bool Editing { get { return modal.Visibility == Visibility.Visible; } }
        bool hidden, active, squares, online;
        public Action<bool> ViewChanged;
        public GameCovers Covers;
        public void Appearance(bool icons, bool download)
        {
            if (walls || (icons == squares && online == download)) return;
            squares = icons; online = download;
            if (active && Prefs != null) { Toolbar(); Filter(true); FindPosters(); }
        }
        List<ShelfEntry> filtered = new List<ShelfEntry>();
        static readonly Thickness gap = new Thickness(0, 0, 6, 0);
        public ShelfBrowser(bool wallpapers, ShelfPictures pictures = null)
        {
            walls = wallpapers; Pictures = pictures ?? new ShelfPictures();
            Background = Theme.Duo(0xFF191B21, 0xFFF2F4F8);
            Children.Add(page); Children.Add(modal);
            var bar = new DockPanel { Height = 36, Margin = new Thickness(20, 16, 20, 0) };
            DockPanel.SetDock(bar, Dock.Top); page.Children.Add(bar);
            DockPanel.SetDock(tools, Dock.Right); bar.Children.Add(tools);
            var toggle = new Border { Child = order, Background = Theme.Hover, CornerRadius = new CornerRadius(9), Padding = new Thickness(3), Margin = new Thickness(10, 0, 8, 0) };
            DockPanel.SetDock(toggle, Dock.Right); bar.Children.Add(toggle);
            var field = new DockPanel();
            var icon = Glyph("\uE721", 14); icon.Foreground = Theme.SubText; icon.Margin = new Thickness(0, 0, 6, 0);
            field.Children.Add(icon);
            var hint = Label(walls ? "Поиск обоев" : "Поиск игр", 14); hint.Foreground = Theme.SubText; hint.Margin = new Thickness(2, 0, 0, 0);
            hint.IsHitTestVisible = false; AutomationProperties.SetName(search, hint.Text);
            var clear = Tool("\uE711", "Очистить поиск", delegate { search.Clear(); search.Focus(); });
            clear.Width = 24; clear.Height = 24; clear.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(clear, Dock.Right); field.Children.Add(clear);
            field.Children.Add(new Grid { Children = { hint, search } });
            var input = new Border { Background = Theme.Card, CornerRadius = new CornerRadius(10), BorderBrush = Theme.CardStroke,
                BorderThickness = new Thickness(1), Padding = new Thickness(10, 0, 5, 0), Child = field };
            bar.Children.Add(input);
            input.MouseLeftButtonDown += delegate { search.Focus(); };
            search.GotKeyboardFocus += delegate { input.BorderBrush = Theme.Accent; };
            search.LostKeyboardFocus += delegate { input.BorderBrush = Theme.CardStroke; };
            search.TextChanged += delegate
            {
                bool any = search.Text.Length != 0;
                hint.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
                clear.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
                filter.Stop(); if (active) filter.Start();
            };
            filter.Tick += delegate { Filter(true); };
            var info = new DockPanel { Margin = new Thickness(21, 13, 20, 6), Height = 20 };
            DockPanel.SetDock(info, Dock.Top); page.Children.Add(info);
            count.Margin = new Thickness(0, 0, 14, 0); info.Children.Add(count);
            subtitle.Foreground = Theme.SubText; subtitle.TextTrimming = TextTrimming.CharacterEllipsis;
            subtitle.TipWhenTrimmed = true; subtitle.TextAlignment = TextAlignment.Right; info.Children.Add(subtitle);
            scroll = new ScrollViewer { Content = canvas, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0), CanContentScroll = false };
            scroll.Resources[typeof(ScrollBar)] = SettingsWindow.ScrollStyle(true);
            scroll.ScrollChanged += delegate { ArrangeCards(); };
            scroll.SizeChanged += delegate { ArrangeCards(); };
            page.Children.Add(new Grid { Children = { scroll, empty } });
            modal.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == modal) Dismiss(); };
            if (!walls)
            {
                AllowDrop = true;
                DragOver += (s, e) => { e.Handled = true; e.Effects = !Editing && e.Data.GetDataPresent(DataFormats.FileDrop) ?
                    e.AllowedEffects & DragDropEffects.Copy : DragDropEffects.None; };
                Drop += (s, e) =>
                {
                    e.Effects = DragDropEffects.None; e.Handled = true;
                    if (!Editing && Prefs != null && e.Data.GetData(DataFormats.FileDrop) is string[] files) Add(files);
                };
            }
        }
        static TextBox Field()
        {
            return new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Theme.Text,
                CaretBrush = Theme.Text, SelectionBrush = Theme.Accent, FontFamily = ChatLabel.Family, FontSize = 14,
                VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 140, Padding = new Thickness(0), FocusVisualStyle = null };
        }
        static ButtonFace Control(UIElement child, string name, Action click, bool selected = false, double padding = 11)
        {
            var b = new ButtonFace(child, new Thickness(padding, 0, padding, 0), 7)
            {
                Height = 30, Focusable = true, Cursor = Cursors.Hand, ToolTip = name,
                NormalBrush = selected ? (Brush)Theme.Selection : Brushes.Transparent, HoverBrush = selected ? Theme.Accent : Theme.Hover
            };
            AutomationProperties.SetName(b, name);
            b.Click += delegate { click(); };
            return b;
        }
        static ButtonFace Tool(string glyph, string name, Action click, bool selected = false)
        {
            var icon = Glyph(glyph, 15); icon.HorizontalAlignment = HorizontalAlignment.Center;
            if (selected) icon.Foreground = Brushes.White;
            var b = Control(icon, name, click, selected, 0);
            b.Width = b.Height = 34;
            if (!selected) b.NormalBrush = Theme.Card;
            return b;
        }
        void Toolbar()
        {
            order.Children.Clear(); tools.Children.Clear();
            var labels = new[] { "А–Я", walls ? "Источник" : "Лаунчер", walls ? "Тип" : "Жанр" };
            var names = new[] { "По алфавиту", walls ? "По источнику" : "По лаунчеру", walls ? "По типу" : "По жанру" };
            for (int i = 0; i < labels.Length; i++)
            {
                int mode = i;
                order.Children.Add(Control(Label(labels[i], 13, FontWeights.Medium), names[i], delegate
                { Prefs.Order = mode; Save(); Toolbar(); Filter(true); }, Prefs.Order == i));
            }
            if (walls && Catalog != null && Catalog.Accounts.Count > 1)
            {
                var chosen = Catalog.Accounts.FirstOrDefault(x => x.Key == Prefs.Account);
                var who = Tool("\uE77B", chosen.Key == null ? "Обои всех аккаунтов Steam" : "Обои аккаунта " + chosen.Value, AccountOptions, chosen.Key != null);
                who.Margin = gap; tools.Children.Add(who);
            }
            if (walls)
            {
                var star = Tool(Prefs.StarsOnly ? "\uE735" : "\uE734", "Только избранное", delegate
                { hidden = false; Prefs.StarsOnly = !Prefs.StarsOnly; Save(); Toolbar(); Filter(true); }, Prefs.StarsOnly && !hidden);
                star.Margin = gap; tools.Children.Add(star);
            }
            else
            {
                var view = Tool(squares ? "\uE91B" : "\uECA5", squares ? "Обложки игр" : "Квадратные иконки", delegate
                {
                    if (ViewChanged != null) ViewChanged(!squares); else Appearance(!squares, online);
                });
                view.Margin = gap; tools.Children.Add(view);
                var add = Tool("\uE710", "Добавить игру или папку", AddOptions); add.Margin = gap; tools.Children.Add(add);
            }
            tools.Children.Add(Tool(hidden ? "\uE890" : "\uE712", hidden ? "Вернуться к коллекции" : "Скрытые и настройки", Options, hidden));
        }
        public void Begin()
        {
            active = true; hidden = false; worker = new DockWorker();
            if (Catalog != null && Prefs != null) { Toolbar(); Filter(true); FindPosters(); }
        }
        public void End()
        {
            active = false; filter.Stop(); Dismiss(); search.Clear(); ClearCards();
            CancelPosters(); worker?.Stop(); worker = null;
            if (walls) Pictures.Clear();
            empty.Child = null;
        }
        public void Loading()
        {
            if (Catalog == null) { count.Text = walls ? "Ищу обои…" : "Ищу установленные игры…"; Note("Читаю локальные файлы"); }
        }
        public void Show(ShelfCatalog catalog, ShelfPrefs prefs)
        {
            if (!active) return;
            bool first = Catalog == null;
            Catalog = catalog; Prefs = prefs; Toolbar();
            Filter(first); FindPosters();
        }
        public void Note(string message, bool error = false)
        {
            subtitle.Text = message; subtitle.Foreground = error ? Theme.ErrorText : Theme.SubText;
        }
        void Filter(bool top)
        {
            filter.Stop();
            if (!active || Catalog == null || Prefs == null) return;
            filtered = Prefs.Select(walls && !hidden ? Catalog.Items.Where(x => Catalog.Of(x, Prefs.Account)).ToList() : Catalog.Items, search.Text, hidden, walls);
            var total = Catalog.Items.Count(x => Prefs.Get(x.Id).Hidden == hidden);
            string num = filtered.Count == total ? total.ToString() : filtered.Count + " из " + total;
            count.Text = (hidden ? "Скрытые" : walls && Prefs.StarsOnly ? "Избранное" : walls ? "Обои" : "Игры") + "  ·  " + num;
            if (!string.IsNullOrEmpty(Catalog.Message)) Note(Catalog.Message, true);
            else if (walls && Catalog.Engine != null)
                Note(string.Join("     ", Catalog.Engine.Displays.Select((m, i) => "Экран " + WallpaperEngine.ScreenName(m, i) + "   " +
                    m.Bounds.Width + " × " + m.Bounds.Height + (m.Primary ? "   основной" : ""))));
            else if (hidden) Note("Щёлкните по карточке, чтобы вернуть её");
            else
            {
                int pinned = filtered.TakeWhile(item => Prefs.Get(item.Id).Star).Count();
                Note(pinned == 0 ? "Звезда закрепляет игру в начале списка" : "Закреплено  ·  " + pinned + "     Настройки игры по правому клику");
            }
            if (top) scroll.ScrollToTop();
            ClearCards(); empty.Child = null;
            if (filtered.Count == 0 || walls && Catalog.Engine?.Running == false)
            {
                bool query = search.Text.Length > 0;
                if (walls && Catalog.Engine?.Running == false) Empty("Wallpaper Engine закрыт", "Запустить", () => Run(null, -1));
                else if (query) Empty("Ничего не найдено", "Сбросить поиск", () => search.Clear());
                else if (hidden || walls && Prefs.StarsOnly) Empty(hidden ? "Нет скрытых карточек" : "В избранном пока пусто",
                    "Показать все", delegate { hidden = Prefs.StarsOnly = false; Prefs.Account = null; Save(); Toolbar(); Filter(true); });
                else if (walls) Empty(Catalog.Message ?? "Нет установленных обоев", "Обновить", Refresh);
                else Empty("Выберите игру или папку с играми", "Добавить", AddOptions);
            }
            else ArrangeCards();
        }
        void Empty(string text, string verb, Action action)
        {
            var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var label = Label(text, 16, FontWeights.Medium); label.TextAlignment = TextAlignment.Center;
            panel.Children.Add(label); panel.Children.Add(Primary(verb, action)); empty.Child = panel;
        }
        static ButtonFace Primary(string text, Action click)
        {
            var b = Control(Label(text, 13, FontWeights.Medium), text, click, true, 17);
            b.Margin = new Thickness(0, 12, 0, 0); b.Height = 34; b.HorizontalAlignment = HorizontalAlignment.Center;
            return b;
        }
        public bool Key(KeyEventArgs e)
        {
            if (Editing)
            {
                if (e.Key == System.Windows.Input.Key.Escape) { Dismiss(); return true; }
                return false;
            }
            if (e.Key == System.Windows.Input.Key.Escape && search.Text.Length != 0) { search.Clear(); return true; }
            if (e.Key == System.Windows.Input.Key.F5) { Refresh(); return true; }
            if (e.Key == System.Windows.Input.Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            { search.Focus(); search.SelectAll(); return true; }
            if (e.Key == System.Windows.Input.Key.Enter && search.IsKeyboardFocused && !walls && !hidden)
            {
                if (filter.IsEnabled) Filter(true);
                if (filtered.Count > 0) Run(filtered[0], -1);
                return true;
            }
            if (e.Key == System.Windows.Input.Key.PageDown) { scroll.PageDown(); return true; }
            if (e.Key == System.Windows.Input.Key.PageUp) { scroll.PageUp(); return true; }
            return false;
        }
    }
}
