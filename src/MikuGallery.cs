using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using IO = System.IO;

namespace MacShell
{
    public partial class SettingsWindow
    {
        internal const int GalleryTab = FeedbackTab + 1, CompanionTab = GalleryTab + 1;
        static readonly string[] Titles = { "Сигнал", "Рассвет", "Орбита", "Мику" };
        static readonly string[] Keys = { "Signal", "Mint", "Orbit", "Portrait" };
        static readonly string[] Video = { ".mp4", ".wmv", ".mov", ".webm", ".mkv" };
        static readonly string[] Web = { ".htm", ".html" };
        static readonly StringComparer SamePath = StringComparer.OrdinalIgnoreCase;
        static readonly SemaphoreSlim loaders = new SemaphoreSlim(3);
        readonly Dictionary<string, ImageSource> covers = new Dictionary<string, ImageSource>(SamePath);
        static Brush Ink(byte r, byte g, byte b) { return Theme.Frozen(255, r, g, b); }

        static TextBlock Caption(string s, double em, Brush ink, bool bold = false)
        {
            return new TextBlock { Text = s, Foreground = ink, FontSize = em, FontFamily = Theme.Font,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center };
        }
        static Button ActionButton(string name, string glyph, Action click, bool primary = false)
        {
            Brush ink = primary ? Theme.OnAccent : (Brush)Theme.Text;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var icon = Caption(glyph, 13, ink);
            icon.FontFamily = Theme.Icons;
            icon.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(icon);
            row.Children.Add(Caption(name, 13, ink, true));
            var button = Flat(row, primary ? (Brush)Theme.Selection : (Brush)Push, new Thickness(13, 8, 13, 8), 8, name, click);
            button.VerticalAlignment = VerticalAlignment.Center;
            button.Cursor = Cursors.Hand;
            return button;
        }

        void BuildGallery()
        {
            // The header is static, including when Windows has disabled all animations.
            var header = new Border { Height = 166, CornerRadius = new CornerRadius(16),
                Background = new ImageBrush(MikuWallpaper.Preview("Portrait", 1400, 525)) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Center },
                BorderBrush = Theme.CardStroke, BorderThickness = new Thickness(1), Padding = new Thickness(24, 0, 0, 0) };
            var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            var tag = new StackPanel { Orientation = Orientation.Horizontal };
            tag.Children.Add(new Border { Width = 3, Height = 12, Background = Ink(255, 103, 149), Margin = new Thickness(0, 0, 7, 0) });
            tag.Children.Add(Caption("MIKU   /   01", 11, Ink(103, 243, 220), true));
            copy.Children.Add(tag);
            var title = Caption("Обои", 32, Brushes.White, true);
            title.Margin = new Thickness(-1, 1, 0, 8); copy.Children.Add(title);
            var add = ActionButton("Добавить файлы", "\uE710", PickFiles, true);
            add.HorizontalAlignment = HorizontalAlignment.Left;
            copy.Children.Add(add);
            header.Child = copy;
            page.Children.Add(header);
            var gallery = new StackPanel();
            page.Children.Add(gallery);
            var target = page;
            target.AllowDrop = true;
            target.PreviewDragOver += (o, e) => {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
                e.Handled = true;
            };
            target.Drop += (o, e) => {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) Import(files);
                e.Handled = true;
            };
            var error = Label("", 12, Theme.ErrorText);
            error.Margin = new Thickness(0, 8, 0, 0);
            page.Children.Add(error);
            var status = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            Action update = () => {
                if (!target.IsVisible) return;
                string issue = MikuWallpaper.Error;
                error.Visibility = string.IsNullOrEmpty(issue) ? Visibility.Collapsed : Visibility.Visible;
                error.Text = issue;
            };
            status.Tick += delegate { update(); };
            target.IsVisibleChanged += delegate { if (target.IsVisible) { update(); status.Start(); } else status.Stop(); };
            target.Unloaded += delegate { status.Stop(); };
            FillGallery(gallery);
        }

        void RefreshGallery()
        {
            var host = sections[GalleryTab].Host;
            var owner = host == null ? null : host.Content as StackPanel;
            if (owner != null) FillGallery((StackPanel)owner.Children[1]);
        }

        void SceneEdit(Action<Config> edit)
        {
            Change(edit);
            RefreshGallery();
        }

        static void SelectScene(Config c, string id, string path = "")
        {
            c.Scene = id;
            c.SceneFile = path;
            c.ScenePaused = false;
        }

        void SelectFile(string file)
        {
            if (!ShelfFiles.Local(file) || !IO.File.Exists(file) || !MikuWallpaper.Accepts(file))
            {
                MessageBox.Show(this, "Файл не найден на локальном диске. Добавьте его заново или уберите из галереи.", Name_);
                return;
            }
            if (MikuWallpaper.NeedsFrame(file) && !MikuWallpaper.FrameAvailable)
            {
                OfferFrame();
                return;
            }
            if (Web.Contains(IO.Path.GetExtension(file).ToLowerInvariant()) &&
                MessageBox.Show(this, "HTML может обращаться к сети и получать спектр звука через Frame. Вы доверяете этому файлу и хотите открывать его при запуске MikuShell?\n\n" + file,
                    "Веб-обои", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            SceneEdit(c => SelectScene(c, "Custom", file));
        }
        void OfferFrame()
        {
            if (MessageBox.Show(this, "Для WebM, MKV и HTML нужен frame-rust. Открыть страницу загрузки на GitHub?",
                "Frame", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/aliumutidiz/frame-rust/releases") { UseShellExecute = true }); }
            catch { MessageBox.Show(this, "Не удалось открыть страницу frame-rust.", Name_); }
        }

        void PickFiles()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Добавить обои", Multiselect = true, CheckFileExists = true,
                Filter = "Все обои|*.mp4;*.mov;*.wmv;*.webm;*.mkv;*.html;*.htm;*.jpg;*.jpeg;*.png;*.bmp|Видео|*.mp4;*.mov;*.wmv;*.webm;*.mkv|Фотографии|*.jpg;*.jpeg;*.png;*.bmp|Веб-обои|*.html;*.htm" };
            if (dlg.ShowDialog(this) == true) Import(dlg.FileNames);
        }

        void Import(string[] files)
        {
            var accepted = files.Where(x => ShelfFiles.Local(x) && MikuWallpaper.Accepts(x) && IO.File.Exists(x))
                .Distinct(SamePath).ToArray();
            int skipped = files.Length - accepted.Length;
            if (accepted.Length > 0)
                SceneEdit(c => {
                    var additions = accepted.Where(x => !c.Library.Contains(x, SamePath)).ToArray();
                    int room = Math.Max(0, 120 - c.Library.Count);
                    skipped += Math.Max(0, additions.Length - room);
                    c.Library.InsertRange(0, additions.Take(room));
                });
            if (skipped > 0)
                MessageBox.Show(this, "Пропущено файлов — " + skipped + ". Выбирайте фото, видео или HTML на локальном диске. Галерея вмещает 120 файлов.", Name_);
            if (accepted.Length == 1 && config.Library.Contains(accepted[0], SamePath)) SelectFile(accepted[0]);
        }

        void FillGallery(StackPanel body)
        {
            body.Children.Clear();
            int index = Array.IndexOf(Keys, config.Scene);
            bool custom = config.Scene == "Custom";
            string ext = custom ? IO.Path.GetExtension(config.SceneFile).ToLowerInvariant() : "";
            bool live = index >= 0 && index < 3;
            bool frame = custom && MikuWallpaper.NeedsFrame(config.SceneFile);
            bool pause = live || (custom && !frame && Video.Contains(ext));
            string name = custom ? IO.Path.GetFileName(config.SceneFile) : index >= 0 ? Titles[index] : "Фон Windows";

            var now = new DockPanel { Margin = new Thickness(0, 15, 0, 0) };
            if (config.Scene != "Off")
            {
                var off = ActionButton("Фон Windows", "\uE7F4", () => SceneEdit(c => SelectScene(c, "Off")));
                DockPanel.SetDock(off, Dock.Right); now.Children.Add(off);
            }
            if (pause)
            {
                var toggle = ActionButton(config.ScenePaused ? "Продолжить" : "Пауза", config.ScenePaused ? "\uE768" : "\uE769",
                    () => SceneEdit(c => c.ScenePaused = !c.ScenePaused));
                toggle.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(toggle, Dock.Right); now.Children.Add(toggle);
            }
            var track = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0) };
            track.Children.Add(Caption(name, 17, Theme.Text, true));
            string mode = frame ? "Frame" : config.Scene == "Off" ? "Обои оболочки выключены" :
                pause && config.ScenePaused ? "На паузе" : pause ? "Живые обои" : "Изображение";
            track.Children.Add(Caption(mode, 12, Theme.AccentText));
            now.Children.Add(track);
            body.Children.Add(now);

            var presets = new UniformGrid { Columns = 4, Margin = new Thickness(-5, 11, -5, 0) };
            for (int i = 0; i < Keys.Length; ++i)
            {
                var id = Keys[i];
                presets.Children.Add(Tile(Titles[i], id, null, id == config.Scene, i < 3 ? "\uE768" : "\uEB9F",
                    () => SceneEdit(c => SelectScene(c, id))));
            }
            body.Children.Add(presets);
            if (live)
            {
                var speed = new DockPanel { Margin = new Thickness(13, 9, 11, 9) };
                var choices = Segments(new[] { "12", "20", "30", "60" }.Select(n => new[] { n, n, n + " кадров в секунду" }).ToArray(),
                    config.SceneFps.ToString(CultureInfo.InvariantCulture), key => SceneEdit(c => c.SceneFps = int.Parse(key, CultureInfo.InvariantCulture)));
                DockPanel.SetDock(choices, Dock.Right); speed.Children.Add(choices);
                speed.Children.Add(Caption("Кадров в секунду", 13, Theme.Text, true));
                body.Children.Add(Boxed(speed, 11));
            }
            var head = new DockPanel { Margin = new Thickness(1, 20, 0, 9) };
            var frameLabel = Caption("Подключить Frame ↗", 12, Theme.AccentText);
            var help = Flat(frameLabel, null, new Thickness(5), 6, "Подключить Frame", OfferFrame);
            Action frameStatus = () => {
                bool connected = MikuWallpaper.FrameAvailable;
                frameLabel.Text = connected ? "Frame подключён" : "Подключить Frame ↗";
                help.IsEnabled = !connected;
            };
            frameStatus();
            help.IsVisibleChanged += delegate { if (help.IsVisible) frameStatus(); };
            DockPanel.SetDock(help, Dock.Right); head.Children.Add(help);
            head.Children.Add(Caption("Моя коллекция" + (config.Library.Count == 0 ? "" : "   ·   " + config.Library.Count), 16, Theme.Text, true));
            body.Children.Add(head);
            if (config.Library.Count == 0)
            {
                var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8, 19, 8, 19) };
                var line = Caption("Перетащите сюда фото или видео", 14, Theme.Text, true);
                line.HorizontalAlignment = HorizontalAlignment.Center; empty.Children.Add(line);
                var formats = Caption("MP4, MOV, WMV, JPG, PNG, BMP   ·   Через Frame — WebM, MKV, HTML", 12, Theme.SubText);
                formats.Margin = new Thickness(0, 5, 0, 0); empty.Children.Add(formats);
                body.Children.Add(Flat(empty, Card, new Thickness(3), 12, "Добавить обои", PickFiles));
            }
            else
            {
                var local = new UniformGrid { Columns = 4, Margin = new Thickness(-5, 0, -5, 0) };
                foreach (string file in config.Library)
                {
                    string suffix = IO.Path.GetExtension(file).ToLowerInvariant();
                    bool active = custom && SamePath.Equals(file, config.SceneFile);
                    var card = new Grid();
                    card.Children.Add(Tile(IO.Path.GetFileNameWithoutExtension(file), null, file, active,
                        Video.Contains(suffix) ? "\uE768" : Web.Contains(suffix) ? "\uE774" : "\uEB9F", () => SelectFile(file)));
                    var remove = Flat(Caption("×", 16, Brushes.White), Ink(12, 33, 42), new Thickness(6, 0, 6, 2), 10, "Убрать из коллекции",
                        () => {
                            covers.Remove(file);
                            SceneEdit(c => {
                                c.Library.RemoveAll(x => SamePath.Equals(x, file));
                                if (c.Scene == "Custom" && SamePath.Equals(c.SceneFile, file)) SelectScene(c, "Off");
                            });
                        });
                    remove.HorizontalAlignment = HorizontalAlignment.Right; remove.VerticalAlignment = VerticalAlignment.Top;
                    remove.Margin = new Thickness(0, 12, 16, 0); remove.ToolTip = "Убрать из коллекции, сохранив файл на диске";
                    card.Children.Add(remove); local.Children.Add(card);
                }
                body.Children.Add(local);
            }
        }

        Button Tile(string name, string id, string file, bool chosen, string glyph, Action click)
        {
            var layout = new StackPanel();
            var image = new Border { Height = 88, CornerRadius = new CornerRadius(8), Background = Rail };
            ImageSource source;
            var key = file ?? id;
            if (!covers.TryGetValue(key, out source) && file == null)
                covers[key] = source = MikuWallpaper.Preview(id, 352, 198, 2);
            if (source != null) Cover(image, source);
            else
            {
                var format = Caption(IO.Path.GetExtension(file).TrimStart('.').ToUpperInvariant(), 14, Theme.AccentText, true);
                format.HorizontalAlignment = HorizontalAlignment.Center;
                image.Child = format;
                image.Loaded += delegate { LoadCover(image, file); };
            }
            layout.Children.Add(new Border { BorderBrush = chosen ? (Brush)Theme.Accent : Brushes.Transparent, BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(2), Child = image });
            var detail = new DockPanel { Margin = new Thickness(6, 5, 5, 5) };
            var badge = Caption(chosen ? "\uE73E" : glyph, 11, chosen ? Theme.AccentText : Theme.SubText, true);
            badge.FontFamily = Theme.Icons; DockPanel.SetDock(badge, Dock.Right); detail.Children.Add(badge);
            detail.Children.Add(Caption(name, 13, chosen ? Theme.AccentText : Theme.Text, true));
            layout.Children.Add(detail);
            var pick = Flat(layout, null, new Thickness(1), 11, name + (chosen ? ", выбрано" : ""), click);
            pick.Margin = new Thickness(4, 1, 4, 3); pick.Cursor = Cursors.Hand; pick.ToolTip = file ?? name;
            if (id != null && id != "Portrait" && SystemParameters.ClientAreaAnimation)
            {
                // Short, low-resolution previews run only under the pointer.
                var clock = new System.Diagnostics.Stopwatch();
                var demo = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
                Action finish = () => { demo.Stop(); clock.Reset(); Cover(image, source); };
                demo.Tick += delegate {
                    if (!pick.IsVisible || !pick.IsMouseOver || clock.Elapsed.TotalSeconds >= 6) { finish(); return; }
                    Cover(image, MikuWallpaper.Preview(id, 352, 198, 2 + clock.Elapsed.TotalSeconds));
                };
                pick.MouseEnter += delegate { clock.Restart(); demo.Start(); };
                pick.MouseLeave += delegate { finish(); };
                pick.Unloaded += delegate { finish(); };
            }
            return pick;
        }

        static void Cover(Border tile, ImageSource image)
        {
            tile.Child = null;
            tile.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        }

        async void LoadCover(Border tile, string path)
        {
            await loaders.WaitAsync();
            try
            {
                if (!tile.IsLoaded) return;
                ImageSource source;
                if (!covers.TryGetValue(path, out source))
                {
                    source = await Task.Run(() => MikuThumbnail.Load(path, 352, 198));
                    if (config.Library.Contains(path, SamePath)) covers[path] = source;
                }
                if (source != null && tile.IsLoaded) Cover(tile, source);
            }
            catch (Exception e) { Log.Error("gallery preview", e); }
            finally { loaders.Release(); }
        }
    }
}
