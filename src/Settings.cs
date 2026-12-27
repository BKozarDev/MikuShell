// The settings window. It runs as its own process (MacShell.exe --settings), so for the Dock, the overview and the top bar it is an
// ordinary program. It writes settings.json, signals the main process and shows what state.txt says.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("Настройки MacShell")] // the name that the Dock and the top bar show for the settings window
[assembly: AssemblyProduct("MacShell")]
[assembly: AssemblyVersion("1.0.0.0")] // also in CHANGELOG.md

namespace MacShell
{
    public class SettingsWindow : Window
    {
        public const string Name_ = "Настройки MacShell";
        class Row { public string Id, Title, Text, Off; public Switch Knob; public MacText Note; public Button Again; public FrameworkElement View; }
        class Section { public string Title, Glyph; public Color Color; public List<Row> Rows = new List<Row>(); public Func<FrameworkElement> Extra, More; }

        readonly List<Section> sections = new List<Section>(); readonly Action signal; readonly StackPanel page = new StackPanel { Margin = new Thickness(28, 22, 28, 24) }; readonly StackPanel side = new StackPanel { Margin = new Thickness(10, 14, 10, 10) };
        Config config = Config.Load(); Dictionary<string, string> state = new Dictionary<string, string>(); readonly DispatcherTimer poll; int shown; string last; DateTime asked = DateTime.MinValue;

        static readonly Tone Card = Theme.Duo(0xFF2C2C2E, 0xFFFFFFFF), Push = Theme.Duo(0xFF4A4A4E, 0xFFE4E4E9), Rail = Theme.Duo(0xFF3A3A3C, 0xFFE4E4E9), Chosen = Theme.Duo(0xFF636367, 0xFFFFFFFF);
        readonly ScrollViewer scroll; readonly Border left; DateTime written; string values; readonly DispatcherTimer later;

        public SettingsWindow(Action signal)
        {
            this.signal = signal; Title = Name_; Width = 800; Height = 600; MinWidth = 700; MinHeight = 420; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = Theme.Font; FontSize = 13; UseLayoutRounding = true;
            Add("Dock", "\uE90E", 0x0A84FF, R("dock", "Dock", "Панель со значками программ внизу экрана.", "Снова работает панель задач Windows."),
                R("hide", "Скрывать Dock", "Dock уезжает вниз и появляется, когда мышь дошла до нижнего края экрана.", "Dock виден всегда."),
                R("mini", "Сворачивание в значок", "Окно улетает в значок своей программы и вылетает из него.", "Обычная анимация Windows."),
                R("wins", "Окна как на Mac", "Щелчок в Dock показывает все окна программы. Подсказки макетов Windows скрыты.", "Щелчок в Dock и подсказки как в Windows."),
                R("gaps", "Отступы у окон", "Развёрнутое окно не касается краёв экрана, полосы и Dock.", "Развёрнутое окно занимает всё место, как в Windows."),
                R("icons", "Значки в стиле Mac", "Все значки одной формы, со скруглёнными углами.", "Обычные значки программ.")); sections[0].Extra = SizeRow;
            Add("Верхняя полоса", "\uE75B", 0x5E5CE6, R("bar", "Верхняя полоса", "Меню, часы, звук и сеть вверху каждого монитора.", "Полосы нет, место отдано окнам."),
                R("tray", "Значки программ", "Значки из правого угла панели Windows видны в полосе. Остальные за стрелкой.", "Значков нет, стрелка на время показывает панель Windows."),
                R("spot", "Поиск", "Лупа в полосе: программы, файлы, параметры и калькулятор.", "Лупы нет. Поиск Windows по Win+S работает всегда."),
                R("cc", "Пункт управления", "Сеть, звук, яркость и музыка в одной панели.", "Кнопка открывает панель Windows."),
                R("notes", "Уведомления как на Mac", "Всплывают справа сверху в виде баннеров Mac, часы открывают центр уведомлений.", "Всплывают справа снизу, часы открывают панель Windows.")); sections[1].Extra = BarRow;
            Add("Программы и окна", "\uECA5", 0xFF9F0A, R("pad", "Launchpad", "Сетка всех программ на весь экран.", "Первая кнопка Dock открывает «Пуск»."),
                R("start", "Меню по клавише Windows", "Программы, поиск и питание в меню MacShell. Сочетания с Win сохраняются.", "Клавиша Windows открывает обычный «Пуск»."),
                R("mission", "Все окна", "Обзор открытых окон, как Mission Control.", "Кнопки нет, по Win+Tab открывается обзор Windows."),
                R("switch", "Alt+Tab и Win+Tab как на Mac", "Alt+Tab показывает значки окон. Win+Tab открывает «Все окна».", "Работают обычные Alt+Tab и Win+Tab."),
                R("spaces", "Рабочие столы в обзоре", "Полоса столов вверху обзора: переключить, добавить, закрыть, перетащить окно.", "В обзоре только окна. Столы Windows по Win+Tab работают всегда."),
                R("stage", "Stage Manager", "Одна программа в центре, остальные стопкой слева.", "Окна лежат друг на друге, как обычно."));
            Add("Активные углы", "\uE746", 0xFF375F, R("hot", "Активные углы", "Мышь в углу экрана запускает действие.", "Углы ничего не делают.")); sections[3].Extra = CornersRow;
            Add("Оформление", "\uE790", 0xBF5AF2); sections[4].Extra = ThemeRow;
            Add("Проводник и курсоры", "\uE8B7", 0x30D158, R("look", "Быстрый просмотр по пробелу", "Пробел показывает выбранный в Проводнике файл.", "Пробел работает как обычно."),
                R("cursors", "Курсоры Mac", "Чёрная стрелка и другие указатели macOS.", "Прежние курсоры."));
            Add("Виджеты", "\uE74C", 0x1DB954, R("spotify", "Spotify", "Островок справа от Dock: обложка, песня, назад, пауза, вперёд.", "Островка нет."),
                R("telegram", "Telegram", "Островок с числом новых сообщений. Нажмите, чтобы открыть чаты и ответить.", "Островка нет."),
                R("discord", "Discord", "Островок слева от Dock: голосовой канал, микрофон и звук.", "Островка нет.")); sections[6].Extra = CountRow; sections[6].More = DiscordRow;
            Add("Запуск", "\uE7E8", 0x8E8E93, R("auto", "Запускать вместе с Windows", "Режим macOS включается сам при входе.", "MacShell запускается только вручную."));

            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(214) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(left = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Child = side });
            scroll = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; Grid.SetColumn(scroll, 1); g.Children.Add(scroll);
            // A slider that is being moved: saved at once, and then at most ten times a second.
            later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) }; later.Tick += delegate { later.Stop(); Save(Size); };
            Content = g; Dress(); SourceInitialized += delegate { Dress(); }; Closing += delegate { if (later.IsEnabled) { later.Stop(); Save(Size); } };
            PreviewKeyDown += delegate (object s, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };
            poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; poll.Tick += delegate { Sync(); }; poll.Start(); Closed += delegate { poll.Stop(); };
            Sync();
        }
        // The colours of the window itself; the page is made again with them.
        void Dress()
        {
            Theme.Set(config.Colours); Background = Theme.Duo(0xFF1E1E20, 0xFFF5F5F8); Foreground = Theme.Text; left.Background = Theme.Duo(0xFF28282B, 0xFFEAEAEE); left.BorderBrush = Theme.Rule; Show(shown);
            IntPtr h = new WindowInteropHelper(this).Handle; if (h == IntPtr.Zero) return;
            int on = Theme.Light ? 0 : 1; Native.DwmSetWindowAttribute(h, 20, ref on, 4); int c = Theme.Pick(0x002B2828, 0x00EEEAEA); Native.DwmSetWindowAttribute(h, 35, ref c, 4); // title bar in the colour of the sidebar
        }
        static Row R(string id, string title, string text, string off) { return new Row { Id = id, Title = title, Text = text, Off = off }; }
        void Add(string title, string glyph, int rgb, params Row[] rows) { var s = new Section { Title = title, Glyph = glyph, Color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb) }; s.Rows.AddRange(rows); sections.Add(s); }
        static MacText Label(string t, double size, Brush b, FontWeight? w = null) { return new MacText { Text = t, FontSize = size, Foreground = b, FontWeight = w ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }; }

        internal void Show(int n)
        {
            shown = n; side.Children.Clear(); page.Children.Clear();
            for (int i = 0; i < sections.Count; i++)
            {
                int k = i; var s = sections[i]; var p = new StackPanel { Orientation = Orientation.Horizontal };
                p.Children.Add(new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(5.5), Background = new LinearGradientBrush(Color.Multiply(s.Color, 1.12f), s.Color, 90), Child = new MacText { Text = s.Glyph, FontFamily = Theme.Icons, FontSize = 12.5, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, LayoutTransform = s.Glyph == "\uE75B" ? new RotateTransform(180) : null } });
                var t = Label(s.Title, 13, i == n ? Theme.OnAccent : (Brush)Theme.Text); t.Margin = new Thickness(9, 0, 0, 0); p.Children.Add(t);
                side.Children.Add(Flat(p, i == n ? Theme.Selection : null, new Thickness(8, 5, 8, 5), Theme.ControlRadius, s.Title, delegate { Show(k); }));
            }
            var sec = sections[n]; var h = Label(sec.Title, 22, Theme.Text, FontWeights.Bold); h.Margin = new Thickness(2, 0, 0, 14); page.Children.Add(h);
            var list = new StackPanel(); if (sec.Rows.Count > 0) page.Children.Add(Boxed(list, 0));
            foreach (var r in sec.Rows)
            {
                if (list.Children.Count > 0) list.Children.Add(new Border { Height = 1, Background = Theme.Rule, Margin = new Thickness(14, 0, 14, 0) });
                list.Children.Add(Build(r));
            }
            if (sec.Extra != null) page.Children.Add(Boxed(sec.Extra(), sec.Rows.Count > 0 ? 14 : 0)); if (sec.More != null) page.Children.Add(Boxed(sec.More(), 14));
            if (sec.Rows.Any(r => r.Id == "auto"))
            {
                var p = new StackPanel { Margin = new Thickness(14, 12, 14, 14) }; p.Children.Add(Label("Выключить режим macOS", 13, Theme.Text, FontWeights.SemiBold));
                var d = Label("Панель задач и прежние курсоры вернутся, MacShell закроется. Переключатели останутся как есть.", 12, Theme.SubText); d.Margin = new Thickness(0, 3, 0, 10); p.Children.Add(d);
                p.Children.Add(Flat(Label("Выключить…", 13, Theme.Text), Push, new Thickness(14, 5, 14, 5), 6, "Выключить режим macOS", delegate { new OffWindow { Owner = this }.ShowDialog(); }));
                ((FrameworkElement)p.Children[2]).HorizontalAlignment = HorizontalAlignment.Left;
                page.Children.Add(Boxed(p, 14)); var v = typeof(Program).Assembly.GetName().Version; var about = Label("MacShell " + v.ToString(v.Build > 0 ? 3 : 2), 12, Theme.SubText); about.Margin = new Thickness(2, 12, 0, 0); page.Children.Add(about);
            }
            last = null; Sync();
        }
        static Border Boxed(FrameworkElement e, double above) { return new Border { Background = Card, BorderBrush = Theme.CardStroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(Theme.CardRadius), Child = e, Margin = new Thickness(0, above, 0, 0) }; }
        FrameworkElement Build(Row r)
        {
            var g = new Grid { Margin = new Thickness(14, 11, 14, 12) }; g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var p = new StackPanel { Margin = new Thickness(0, 0, 20, 0) }; p.Children.Add(Label(r.Title, 13, Theme.Text, FontWeights.SemiBold));
            var about = Label(r.Text, 12, Theme.SubText); about.Margin = new Thickness(0, 3, 0, 0); p.Children.Add(about);
            r.Note = Label("", 12, Theme.SubText); r.Note.Margin = new Thickness(0, 3, 0, 0); p.Children.Add(r.Note);
            r.Again = Flat(Label("Повторить", 12, Theme.Text), Push, new Thickness(10, 3, 10, 3), 5, "Повторить: " + r.Title, delegate { asked = DateTime.Now; signal(); }); r.Again.HorizontalAlignment = HorizontalAlignment.Left; r.Again.Margin = new Thickness(0, 6, 0, 0); p.Children.Add(r.Again);
            g.Children.Add(p); r.Knob = new Switch { VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(r.Knob, r.Title); AutomationProperties.SetHelpText(r.Knob, r.Text);
            r.Knob.Click += delegate { Turn(r, r.Knob.IsChecked == true); }; Grid.SetColumn(r.Knob, 1); g.Children.Add(r.Knob); r.View = p; return g;
        }
        // What the number on the Telegram island counts.
        FrameworkElement CountRow()
        {
            var p = new StackPanel { Margin = new Thickness(14, 11, 14, 9) }; var w = Words("Счётчик Telegram", TelegramWindow.Signed ? "Какие непрочитанные сообщения считать на островке." : "Работает после входа в окошке Telegram. Пока видно общее число из программы Telegram."); w.Margin = new Thickness(0, 0, 0, 5); p.Children.Add(w);
            string[] names = { "Личные чаты", "Группы", "Каналы", "Боты", "Чаты без звука", "Архив" }, notes = { null, null, null, null, "Среди отмеченных выше, где выключены уведомления.", "Среди отмеченных выше. Telegram отдаёт только первые десять чатов архива." };
            for (int i = 0; i < names.Length; i++)
            {
                string id = Config.Counted[i], name = names[i]; if (i == 4) p.Children.Add(new Border { Height = 1, Background = Theme.Rule, Margin = new Thickness(0, 5, 0, 5) });
                var g = new Grid { MinHeight = 32 }; var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, notes[i] == null ? 0 : 4, 50, notes[i] == null ? 0 : 4), Children = { Label(name, 13, Theme.Text) } }; if (notes[i] != null) t.Children.Add(Label(notes[i], 12, Theme.SubText)); g.Children.Add(t);
                var knob = new Switch { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; knob.Show(config.TelegramCount.Contains(id)); AutomationProperties.SetName(knob, "Считать: " + name); g.Children.Add(knob); p.Children.Add(g);
                knob.Click += delegate { bool on = knob.IsChecked == true; Change(c => c.TelegramCount = Config.Counted.Where(x => x == id ? on : c.TelegramCount.Contains(x)).ToArray()); };
            }
            return p;
        }
        FrameworkElement DiscordRow()
        {
            var p = new StackPanel { Margin = new Thickness(14, 11, 14, 13) }; p.Children.Add(Label("Подключение Discord", 13, Theme.Text, FontWeights.SemiBold));
            var about = Label("Создайте приложение на странице Discord. Во вкладке OAuth2 включите Public Client, в Redirects добавьте http://localhost и сохраните. Скопируйте сюда Client ID. Client Secret не нужен.", 12, Theme.SubText); about.Margin = new Thickness(0, 3, 0, 9); p.Children.Add(about);
            var row = new StackPanel { Orientation = Orientation.Horizontal }; p.Children.Add(row);
            var box = new TextBox { Width = 200, Text = config.DiscordId, FontSize = 13, Padding = new Thickness(6, 4, 6, 4), Background = Push, Foreground = Theme.Text, CaretBrush = Theme.Text, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), MaxLength = 24, VerticalContentAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(box, "Client ID"); row.Children.Add(box);
            var note = Label(config.DiscordId == "" ? "" : "Сохранено", 12, Theme.SubText);
            var save = Flat(Label("Сохранить", 13, Theme.Text), Push, new Thickness(14, 5, 14, 5), 6, "Сохранить Client ID", delegate
            {
                string s = box.Text.Trim(); if (s != "" && !System.Text.RegularExpressions.Regex.IsMatch(s, @"^\d{15,22}$")) { note.Text = "Введите от 15 до 22 цифр"; note.Foreground = Theme.ErrorText; return; }
                Change(c => c.DiscordId = s); note.Text = s == "" ? "Убрано" : "Сохранено"; note.Foreground = Theme.SubText;
            }); save.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(save);
            var page = Flat(Label("Страница Discord", 13, Theme.Text), Push, new Thickness(14, 5, 14, 5), 6, "Открыть страницу Discord", delegate { MenuBarModule.Launch("https://discord.com/developers/applications"); }); page.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(page);
            note.Margin = new Thickness(0, 7, 0, 0); p.Children.Add(note);
            var g = new Grid { Margin = new Thickness(0, 9, 0, 0) }; g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.Children.Add(Words("Значок сервера на островке", "Сервер, в голосовом канале которого вы сейчас."));
            var knob = new Switch { VerticalAlignment = VerticalAlignment.Center }; knob.Show(config.DiscordIcon); AutomationProperties.SetName(knob, "Значок сервера на островке"); knob.Click += delegate { bool on = knob.IsChecked == true; Change(c => c.DiscordIcon = on); }; Grid.SetColumn(knob, 1); g.Children.Add(knob); p.Children.Add(g); return p;
        }
        FrameworkElement BarRow() { var p = new StackPanel { Children = { EngineRow() } }; if (config.On("tray")) { p.Children.Add(new Border { Height = 1, Background = Theme.Rule, Margin = new Thickness(14, 0, 14, 0) }); p.Children.Add(TrayRow()); } return p; }
        // Every program that has an icon now: beside the clock, or behind the arrow.
        FrameworkElement TrayRow()
        {
            var p = new StackPanel { Margin = new Thickness(14, 11, 14, 8) }; var w = Words("Какие значки видны всегда", "Выключенные лежат за стрелкой. Ещё значок можно перетащить мышью прямо в полосе: влево за стрелку или вправо от неё."); w.Margin = new Thickness(0, 0, 0, 6); p.Children.Add(w);
            var l = TrayModule.List().Select(k => new { k.Name, k.Exe, k.Shown, Title = TrayTitle(k.Exe) }).OrderBy(k => k.Title, StringComparer.CurrentCultureIgnoreCase).ToList(); if (l.Count == 0) p.Children.Add(Label("Сейчас значков нет.", 12, Theme.SubText));
            foreach (var k in l)
            {
                var g = new Grid { Height = 34 }; var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; g.Children.Add(row); var pic = new Image { Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0), Source = TrayPicture(k.Exe) }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality); row.Children.Add(pic); row.Children.Add(Label(k.Title, 13, Theme.Text));
                bool own; var knob = new Switch { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; knob.Show(config.Tray.TryGetValue(k.Name, out own) ? own : k.Shown); AutomationProperties.SetName(knob, k.Title + ": виден всегда"); knob.Click += delegate { bool on = knob.IsChecked == true; Change(c => c.Tray[k.Name] = on); }; g.Children.Add(knob); p.Children.Add(g);
            }
            return p;
        }
        static string TrayTitle(string exe)
        {
            string n = System.IO.Path.GetFileNameWithoutExtension(exe); if (n.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return "Проводник Windows";
            try { string d = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileDescription; if (!string.IsNullOrWhiteSpace(d) && d.Trim().Length <= 60) return d.Trim(); } catch (Exception) { } return n;
        }
        static ImageSource TrayPicture(string exe)
        {
            try { using (var i = System.Drawing.Icon.ExtractAssociatedIcon(exe)) { var b = Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; } } catch (Exception) { return null; }
        }
        FrameworkElement EngineRow()
        {
            var g = new Grid { Margin = new Thickness(14, 10, 14, 10) }; g.Children.Add(Label("Поиск в интернете", 13, Theme.Text, FontWeights.SemiBold));
            g.Children.Add(Segments(new[] { new[] { "google", "Google", "Искать через Google" }, new[] { "yandex", "Яндекс", "Искать через Яндекс" } }, config.Engine, delegate (string id) { Change(c => c.Engine = id); Show(shown); })); return g;
        }
        FrameworkElement ThemeRow()
        {
            var g = new Grid { Margin = new Thickness(14, 11, 14, 12) }; g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(Words("Цвет панелей", "Dock, полоса, меню, поиск, уведомления и это окно. Тема самой Windows не меняется."));
            var s = Segments(new[] { new[] { "dark", "Тёмный", "Тёмные панели" }, new[] { "light", "Светлый", "Светлые панели" }, new[] { "auto", "Как в Windows", "Цвет панелей как в Windows" } }, config.Colours, delegate (string id) { Change(c => c.Colours = id); Dress(); });
            Grid.SetColumn(s, 1); g.Children.Add(s); return g;
        }
        FrameworkElement SizeRow()
        {
            var g = new Grid { Margin = new Thickness(14, 11, 14, 14) }; g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) }); bool can = config.On("dock");
            var words = Words("Размер Dock: " + config.DockSize + " %", "Ещё можно потянуть вверх или вниз черту перед Корзиной."); g.Children.Add(words);
            var bar = new MenuBarModule.VolumeSlider { Height = 20, Value = (config.DockSize - 50) / 100.0, IsEnabled = can, VerticalAlignment = VerticalAlignment.Center, SmallChange = 0.05, Focusable = true, FocusVisualStyle = null }; AutomationProperties.SetName(bar, "Размер Dock"); Grid.SetColumn(bar, 1); g.Children.Add(bar); g.Opacity = can ? 1 : 0.55;
            bar.Changed += delegate (double v)
            {
                int n = 50 + (int)Math.Round(v * 20) * 5; if (n == config.DockSize) return; config = Config.Load(); config.DockSize = n; ((MacText)words.Children[0]).Text = "Размер Dock: " + n + " %"; if (!later.IsEnabled) later.Start();
            };
            return g;
        }
        static readonly string[] ActNames = { "Ничего", "Все окна", "Окна программы", "Рабочий стол", "Уведомления", "Launchpad", "Поиск", "Заблокировать" };
        FrameworkElement CornersRow()
        {
            bool can = config.On("hot"); var g = new Grid { Margin = new Thickness(14, 16, 14, 16), IsEnabled = can, Opacity = can ? 1 : 0.55 }; foreach (double w in new[] { 1.0, 1.1, 1.0 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) }); g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition());
            var screen = new Border { Height = 104, Margin = new Thickness(12, 0, 12, 0), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(3), BorderBrush = Theme.Duo(0xFF636367, 0xFF8E8E93), Background = new LinearGradientBrush(Color.FromRgb(0x5E, 0x5C, 0xE6), Color.FromRgb(0x32, 0xAD, 0xE6), 45) }; Grid.SetColumn(screen, 1); Grid.SetRowSpan(screen, 2); g.Children.Add(screen);
            string[] where = { "Слева сверху", "Справа сверху", "Слева снизу", "Справа снизу" };
            for (int i = 0; i < 4; i++)
            {
                int n = i; var p = new StackPanel { VerticalAlignment = i < 2 ? VerticalAlignment.Top : VerticalAlignment.Bottom }; var t = Label(where[i], Theme.CaptionSize, Theme.SubText); t.Margin = new Thickness(2, 0, 0, 2); p.Children.Add(t);
                p.Children.Add(Choice(ActNames, Array.IndexOf(Config.Acts, config.Corners[i]), where[i], delegate (int a) { Change(c => { c.Corners = (string[])c.Corners.Clone(); c.Corners[n] = Config.Acts[a]; }); Show(shown); }));
                Grid.SetColumn(p, i % 2 * 2); Grid.SetRow(p, i / 2); g.Children.Add(p);
            }
            return g;
        }
        static StackPanel Words(string title, string text)
        {
            var p = new StackPanel { Margin = new Thickness(0, 0, 20, 0), VerticalAlignment = VerticalAlignment.Center }; p.Children.Add(Label(title, 13, Theme.Text, FontWeights.SemiBold)); var a = Label(text, 12, Theme.SubText); a.Margin = new Thickness(0, 3, 0, 0); p.Children.Add(a); return p;
        }
        // Each option: id, text, name for screen readers.
        static FrameworkElement Segments(string[][] options, string now, Action<string> pick)
        {
            var seg = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var e in options) { string id = e[0]; seg.Children.Add(Flat(Label(e[1], 12.5, Theme.Text), now == id ? Chosen : null, new Thickness(12, 3, 12, 3), 5, e[2], delegate { pick(id); })); }
            return new Border { Background = Rail, CornerRadius = new CornerRadius(6), Padding = new Thickness(1), Child = seg, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        }
        // A button that opens a list.
        static FrameworkElement Choice(string[] options, int now, string name, Action<int> pick)
        {
            var d = new DockPanel(); var v = new MacText { Text = "\uE70D", FontFamily = Theme.Icons, FontSize = 9, Foreground = Theme.SubText, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(v, Dock.Right); d.Children.Add(v);
            var t = Label(options[Math.Max(0, now)], 12.5, Theme.Text); t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TipWhenTrimmed = true; d.Children.Add(t);
            var list = new StackPanel { Margin = new Thickness(5), MinWidth = 170 }; var pop = new Popup { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom, VerticalOffset = 3 }; int closed = 0; pop.Closed += delegate { closed = Environment.TickCount; };
            var b = Flat(d, Push, new Thickness(10, 4, 10, 4), 6, name + ": " + options[Math.Max(0, now)], delegate { if (unchecked(Environment.TickCount - closed) > 250) pop.IsOpen = true; }); // the click that closes the list must not open it again
            for (int i = 0; i < options.Length; i++)
            {
                int n = i; var row = new Grid(); row.Children.Add(new MacText { Text = i == now ? "\u2713" : "", FontSize = 12, Foreground = Theme.Text }); var l = Label(options[i], 13, Theme.Text); l.Margin = new Thickness(18, 0, 0, 0); row.Children.Add(l);
                list.Children.Add(Flat(row, null, new Thickness(8, 4, 12, 4), 5, options[i], delegate { pop.IsOpen = false; pick(n); }));
            }
            pop.Child = new Border { Child = list, Background = Theme.Menu, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(Theme.CardRadius), Margin = new Thickness(0, 0, 10, 10), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Direction = 270, Opacity = 0.35 } };
            pop.PlacementTarget = b; var host = new Grid(); host.Children.Add(b); host.Children.Add(pop); return host;
        }
        // The keyboard ring lives outside the control so focus never moves a label or a switch.
        internal static Style FocusRing(double radius)
        {
            var ring = new FrameworkElementFactory(typeof(Border)); ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius + 2)); ring.SetValue(MarginProperty, new Thickness(-2));
            ring.SetValue(Border.BorderThicknessProperty, new Thickness(2)); ring.SetValue(Border.BorderBrushProperty, (Brush)Theme.AccentText);
            return new Style(typeof(Control)) { Setters = { new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = ring }) } };
        }
        static Button Flat(UIElement content, Brush back, Thickness pad, double radius, string name, Action click)
        {
            var face = new FrameworkElementFactory(typeof(Border)); face.SetValue(Border.BackgroundProperty, back ?? Brushes.Transparent); face.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            var tint = new FrameworkElementFactory(typeof(Border), "tint"); tint.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius)); tint.SetValue(Border.PaddingProperty, pad);
            tint.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter))); face.AppendChild(tint);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = face }; bool selected = back == (Brush)Theme.Selection || back == (Brush)Chosen;
            if (!selected) template.Triggers.Add(new Trigger { Property = IsMouseOverProperty, Value = true, Setters = { new Setter(Border.BackgroundProperty, (Brush)Theme.Hover, "tint") } });
            template.Triggers.Add(new Trigger { Property = ButtonBase.IsPressedProperty, Value = true, Setters = { new Setter(Border.BackgroundProperty, selected ? Theme.Pressed.Light : (Brush)Theme.Pressed, "tint") } });
            var b = new Button { Content = content, Margin = new Thickness(0, 1, 0, 1), FocusVisualStyle = FocusRing(radius), HorizontalContentAlignment = HorizontalAlignment.Stretch, Template = template };
            AutomationProperties.SetName(b, name); b.Click += delegate { click(); }; return b;
        }

        // ---------------------------------------------------------------- state
        void Turn(Row r, bool on)
        {
            if (r.Id == "auto") { try { Startup.Auto = on; } catch (Exception e) { Log.Error("autostart", e); MessageBox.Show(this, "Не получилось изменить автозапуск: " + Log.Message(e), Name_); } last = null; Sync(); return; }
            // The user picked other cursors in Windows; "on" means ours again, and the present ones become the ones to go back to.
            if (r.Id == "cursors" && on && Startup.Installed && MacCursors.UserChose) try { MacCursors.Restore(); }
                catch (Exception e) { Log.Error("cursors", e); MessageBox.Show(this, "Не получилось включить курсоры Mac: " + Log.Message(e), Name_); last = null; Sync(); return; }
            Change(c => c.Set(r.Id, on)); if (r.Id == "dock" || r.Id == "hot") Show(shown); // what stands below depends on it
        }
        // The program itself also writes these settings (the Dock can be dragged to another size), so the newest are changed.
        void Change(Action<Config> set) { Save(set); }
        void Size(Config c) { c.DockSize = config.DockSize; }
        static DateTime Stamp() { try { return File.GetLastWriteTimeUtc(System.IO.Path.Combine(Log.Dir, "settings.json")); } catch { return DateTime.MinValue; } }
        void Save(Action<Config> set)
        {
            try { config = Config.Edit(set); written = Stamp(); values = config.Values; asked = DateTime.Now; signal(); } catch (Exception e) { Log.Error("settings", e); MessageBox.Show(this, "Не получилось сохранить настройки: " + Log.Message(e), Name_); config = Config.Load(); }
            last = null; Sync();
        }
        static string Read() { try { return Exchange.Read(System.IO.Path.Combine(Log.Dir, "state.txt")); } catch { return null; } }
        internal void Sync(string fake = null)
        {
            DateTime at = Stamp(); if (written == DateTime.MinValue) { written = at; values = config.Values; }
            if (at != written && !later.IsEnabled && Mouse.LeftButton == MouseButtonState.Released) { written = at; config = Config.Load(); last = null; if (config.Values != values) { values = config.Values; Dress(); return; } }
            if (Theme.Wants(config.Colours) != Theme.Light) { Dress(); return; } // Windows went dark or light
            string s = fake ?? Read() ?? "", key = s + (Startup.Auto ? "a" : "") + (MacCursors.Ours ? "c" : "") + ((DateTime.Now - asked).TotalSeconds < 2 ? "q" : ""); if (key == last) return; last = key;
            state = s.Split('\n').Select(x => x.Trim().Split(new[] { ' ' }, 2)).Where(x => x.Length == 2).GroupBy(x => x[0]).ToDictionary(x => x.Key, x => x.Last()[1]);
            bool fresh = (DateTime.Now - asked).TotalSeconds < 2; // the main process may not have started on it yet
            foreach (var r in sections[shown].Rows)
            {
                string now; state.TryGetValue(r.Id, out now); bool want = r.Id == "auto" ? Startup.Auto : config.On(r.Id), can = r.Id == "auto" || config.Allowed(r.Id), other = r.Id == "cursors" && want && Startup.Installed && MacCursors.UserChose;
                bool failed = now != null && now.StartsWith("error"), busy = now == "busy";
                r.Knob.Show(want && !other); r.Knob.IsEnabled = can && !(busy && r.Id == "cursors");
                r.Note.Foreground = !can ? Theme.Text : failed ? Theme.ErrorText : Theme.SubText;
                r.Note.Text = !can ? (Config.Needs(r.Id)[0] == "bar" ? "Нужна " : "Нужен ") + string.Join(" или ", Config.Needs(r.Id).Select(Needed)) + "." : failed && !fresh ? "Не запустилось: " + now.Substring(5).Trim() : busy ? (want ? "Включается…" : "Выключается…")
                    : other ? "В Windows выбраны другие курсоры, они не тронуты." : !want ? "Сейчас: " + char.ToLower(r.Off[0]) + r.Off.Substring(1) : s.Length == 0 && r.Id != "auto" ? "Программа не запущена." : r.Id == "notes" && !config.On("bar") ? "Центр уведомлений открывают часы, для них нужна верхняя полоса." : "";
                r.Note.Visibility = r.Note.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible; r.Again.Visibility = failed && can && !fresh ? Visibility.Visible : Visibility.Collapsed; r.View.Opacity = can ? 1 : 0.85;
            }
        }
        static string Needed(string id) { return id == "dock" ? "Dock" : id == "bar" ? "верхняя полоса" : id == "pad" ? "Launchpad" : id == "mission" ? "обзор «Все окна»" : "поиск"; }
    }

    // The macOS switch.
    class Switch : ToggleButton
    {
        readonly Border track = new Border { Width = 38, Height = 22, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(0) };
        readonly Ellipse knob = new Ellipse { Width = 18, Height = 18, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0) }; readonly TranslateTransform at = new TranslateTransform();
        readonly SolidColorBrush back = new SolidColorBrush(((SolidColorBrush)Theme.SwitchOff).Color);
        public Switch()
        {
            knob.RenderTransform = at; track.Background = back; track.Child = knob; Content = track; FocusVisualStyle = SettingsWindow.FocusRing(11); Template = new ControlTemplate(typeof(ToggleButton)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
            Checked += delegate { Move(IsLoaded); }; Unchecked += delegate { Move(IsLoaded); }; IsEnabledChanged += delegate { track.Background = IsEnabled ? back : (Brush)Theme.SwitchOff; Opacity = IsEnabled ? 1 : 0.65; };
        }
        public void Show(bool on) { if (IsChecked != on) IsChecked = on; }
        void Move(bool slide)
        {
            double x = IsChecked == true ? 16 : 0; var c = ((SolidColorBrush)(IsChecked == true ? Theme.Accent : Theme.SwitchOff)).Color; var d = TimeSpan.FromMilliseconds(slide ? 160 : 0);
            if (!slide) { at.BeginAnimation(TranslateTransform.XProperty, null); back.BeginAnimation(SolidColorBrush.ColorProperty, null); at.X = x; back.Color = c; return; }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            at.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, d) { EasingFunction = ease }); back.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(c, d) { EasingFunction = ease });
        }
    }

    // "Turn the macOS look off": from the settings, the menus and the .cmd file.
    class OffWindow : Window
    {
        public OffWindow()
        {
            Theme.Set(Config.Load().Colours); Title = "Выключить режим macOS"; SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Theme.Duo(0xFF28282A, 0xFFF5F5F8); Foreground = Theme.Text; FontFamily = Theme.Font; FontSize = 13; UseLayoutRounding = true;
            SourceInitialized += delegate { int on = Theme.Light ? 0 : 1; Native.DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref on, 4); };
            var p = new StackPanel { Margin = new Thickness(22, 18, 22, 18), Width = 340 };
            p.Children.Add(new MacText { Text = "Выключить режим macOS?", FontSize = 15, FontWeight = FontWeights.SemiBold });
            p.Children.Add(new MacText { Text = "Вернутся панель задач и прежние курсоры, MacShell закроется. Включить снова: «Настройки MacShell» в меню «Пуск».", TextWrapping = TextWrapping.Wrap, Foreground = Theme.SubText, Margin = new Thickness(0, 6, 0, 0) });
            if (Startup.Auto) p.Children.Add(new MacText { Text = "При следующем входе в Windows режим включится снова.", TextWrapping = TextWrapping.Wrap, Foreground = Theme.SubText, Margin = new Thickness(0, 8, 0, 0) });
            var auto = new CheckBox { Content = "Больше не включать при входе", Foreground = Theme.Text, IsChecked = false, Margin = new Thickness(0, 12, 0, 0), Visibility = Startup.Auto ? Visibility.Visible : Visibility.Collapsed }; p.Children.Add(auto);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            var no = new Button { Content = "Отмена", IsCancel = true, Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(0, 0, 8, 0) }; var yes = new Button { Content = "Выключить", IsDefault = true, Padding = new Thickness(14, 4, 14, 4) }; row.Children.Add(no); row.Children.Add(yes); p.Children.Add(row);
            no.Click += delegate { Close(); };
            yes.Click += async delegate
            {
                IsEnabled = false; bool stop = auto.IsChecked == true; string bad = null;
                await Task.Run(delegate
                {
                    try { if (stop) Startup.Auto = false; } catch (Exception e) { Log.Error("off", e); bad = Log.Message(e); }
                    // Cursors that the user picked in Windows stay, so the switch goes off; otherwise the next start would replace them.
                    try { Program.Leave(); } catch (Exception e) { Log.Error("off", e); bad = Log.Message(e); }
                    try { if (Startup.Installed) WindowsModule.Restore(); } catch (Exception e) { Log.Error("off", e); bad = Log.Message(e); }
                    try { if (Startup.Installed && MacCursors.Restore()) Config.Edit(c => c.Set("cursors", false)); } catch (Exception e) { Log.Error("off", e); bad = Log.Message(e); }
                });
                if (bad != null) MessageBox.Show(this, "Не всё получилось вернуть: " + bad, Title);
                Application.Current.Shutdown();
            };
            Content = p;
        }
    }
}
