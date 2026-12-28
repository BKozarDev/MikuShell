using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Picture = MacShell.ShelfPictures.Picture;
using ButtonFace = MacShell.MenuBarModule.FlatButton;
using static MacShell.MenuBarModule;

namespace MacShell
{
    sealed partial class ShelfBrowser
    {
        sealed class Card
        {
            public volatile bool Live;
            public volatile int Version;
            public bool Starred;
            public string Key;
            public Border Ground;
            public MacText Title, Meta, Type;
            public ButtonFace Launch, Star;
            public readonly List<ButtonFace> Screens = new List<ButtonFace>();
            public Grid Root;
            public Border Poster;
            public Image Symbol;
            public UIElement Placeholder;
            public ShelfEntry Item;
        }
        readonly Dictionary<int, Card> visible = new Dictionary<int, Card>();
        internal readonly ShelfPictures Pictures;
        CancellationTokenSource pendingArt;
        DockWorker worker;
        double oldWidth, lastOffset;
        int movedAt;
        void ClearCards()
        {
            foreach (var card in visible.Values) card.Live = false;
            canvas.Children.Clear(); canvas.Height = 0; visible.Clear();
        }
        // Canvas holds one viewport plus one row on each side. Scrolling within a
        // row moves existing visuals; no item templates or image requests are rebuilt.
        void ArrangeCards()
        {
            if (!active || filtered.Count == 0 || Catalog == null || empty.Child != null) return;
            double view = scroll.ViewportWidth, height = scroll.ViewportHeight;
            if (view < 100 || height < 30) return;
            if (Math.Abs(oldWidth - view) > 0.5) { ClearCards(); oldWidth = view; }
            const double gapX = 16, left = 20;
            int columns = Math.Max(1, (int)Math.Floor((view - 2 * left + gapX) / (walls ? 240 : 163)));
            double width = Math.Floor((view - 2 * left + gapX) / columns - gapX);
            double art = Math.Round(width * (walls ? 9.0 / 16 : squares ? 1 : 1.48));
            int buttons = walls ? (Catalog.Engine?.Displays.Count ?? 0) : 0;
            int perRow = Math.Max(1, (int)(width / 78));
            int rows = (buttons + perRow - 1) / perRow;
            double pitch = art + (walls && !hidden ? 47 + rows * 34 : 62);
            int total = (filtered.Count + columns - 1) / columns;
            double extent = total * pitch + 14;
            if (canvas.Height != extent) canvas.Height = extent;
            double offset = Math.Min(Math.Max(0, extent - height), scroll.VerticalOffset);
            if (Math.Abs(offset - lastOffset) > 0.5) { movedAt = Environment.TickCount; lastOffset = offset; }
            int first = Math.Max(0, (int)(offset / pitch) - 1) * columns;
            int last = Math.Min(filtered.Count, ((int)Math.Ceiling((offset + height) / pitch) + 1) * columns);
            // Move existing controls to their new row. Do not rebind a pressed
            // button under the pointer or transfer keyboard focus to another game.
            var reusable = new Stack<Card>();
            foreach (var index in visible.Keys.Where(i => i < first || i >= last).ToArray())
            {
                var old = visible[index]; visible.Remove(index); old.Live = false;
                if (old.Root.IsMouseCaptureWithin || old.Root.IsKeyboardFocusWithin) canvas.Children.Remove(old.Root);
                else reusable.Push(old);
            }
            for (int i = first; i < last; i++)
            {
                if (visible.ContainsKey(i)) continue;
                var card = reusable.Count > 0 ? reusable.Pop() : Make(width, art, pitch, perRow);
                visible.Add(i, card); Bind(card, filtered[i]);
                Canvas.SetTop(card.Root, 6 + (i / columns) * pitch);
                Canvas.SetLeft(card.Root, left + i % columns * (width + gapX));
                if (card.Root.Parent == null) canvas.Children.Add(card.Root);
                LoadArt(card, width);
            }
            foreach (var old in reusable) canvas.Children.Remove(old.Root);
        }
        void LoadArt(Card card, double width)
        {
            var item = card.Item;
            int version = card.Version;
            bool square = squares, custom = Prefs.Get(item.Id).Cover != null;
            string file = item.Cover(Prefs);
            string key = card.Key = ShelfPictures.Key(item, file, square, custom);
            var previous = Pictures.Get(key);
            if (previous != null) { Paint(card, previous, false); return; }
            int pixels = walls ? (int)Math.Ceiling(width * 1.7) : 288;
            var dispatcher = Dispatcher;
            worker.Post(delegate
            {
                if (!card.Live || version != card.Version) return;
                var picture = Pictures.Read(item, file, square, custom, Covers, pixels);
                if (!card.Live || version != card.Version) return;
                dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    if (card.Live && version == card.Version && active)
                        Paint(card, Pictures.Get(key) ?? picture, walls);
                }));
            });
        }
        // A library request belongs to the collection, not to a recycled card.
        // Scrolling, sorting or typing never starts or cancels a lookup.
        void CancelPosters()
        {
            var request = pendingArt; pendingArt = null;
            if (request != null) request.Cancel();
        }
        async void FindPosters()
        {
            CancelPosters();
            if (!active || walls || squares || !online || Covers == null || Catalog == null || Prefs == null) return;
            var request = pendingArt = new CancellationTokenSource();
            var token = request.Token;
            try
            {
                // Let the first layout and any immediate view switch finish.
                await Task.Delay(100, token);
                token.ThrowIfCancellationRequested();
                var games = Prefs.Select(Catalog.Items, "", false).Where(x => Prefs.Get(x.Id).Cover == null).ToArray();
                var ui = Dispatcher;
                int next = -1;
                async Task Fetch()
                {
                    for (int i; (i = Interlocked.Increment(ref next)) < games.Length; )
                    {
                        token.ThrowIfCancellationRequested();
                        var item = games[i];
                        string key = ShelfPictures.Key(item, item.Art, false, false);
                        var preview = Pictures.Get(key);
                        if (preview != null && !preview.Search && !preview.Symbol && GameCovers.Portrait(preview.Image)) continue;
                        if (preview == null && !item.Wide && ShelfArt.HasPoster(item.Art)) continue;
                        var result = await Covers.Find(item, true, token).ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                        if (result == null || (preview != null && !preview.Symbol && !GameCovers.Portrait(result))) continue;
                        var image = new Picture { Image = result, Stamp = preview?.Stamp ?? 0 };
                        Pictures.Remember(key, image, true);
                        if (ui.HasShutdownStarted) return;
                        _ = ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                        {
                            if (token.IsCancellationRequested || !active || squares || !online) return;
                            foreach (var card in visible.Values)
                                if (card.Live && card.Key == key) Paint(card, image, true);
                        }));
                    }
                }
                await Task.WhenAll(Task.Run((Func<Task>)Fetch, token), Task.Run((Func<Task>)Fetch, token));
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Log.Write("covers: " + e.GetType().Name); }
            finally
            {
                if (pendingArt == request) pendingArt = null;
                request.Dispose();
            }
        }
        void Paint(Card card, Picture picture, bool fade)
        {
            if (picture.Image == null) return;
            card.Placeholder.Visibility = Visibility.Collapsed;
            bool banner = !walls && !squares && !picture.Symbol && !GameCovers.Portrait(picture.Image);
            if (squares || picture.Symbol || banner)
            {
                card.Symbol.Width = card.Root.Width * (squares ? .91 : banner ? .88 : .56);
                card.Symbol.Source = picture.Image;
            }
            else
            {
                card.Symbol.Source = null;
                // Preserve the whole box, including titles close to the top and bottom.
                if (!walls)
                {
                    card.Ground.Child.Visibility = Visibility.Collapsed;
                    card.Ground.Background = new ImageBrush(picture.Image) { Stretch = Stretch.UniformToFill, Opacity = .32 };
                }
                card.Poster.Background = new ImageBrush(picture.Image) { Stretch = walls ? Stretch.UniformToFill : Stretch.Uniform };
            }
            if (fade && unchecked(Environment.TickCount - movedAt) > 170 && Motion.Enabled && card.Poster.IsVisible)
                card.Poster.BeginAnimation(OpacityProperty, Motion.Tween(0.4, 1, 140));
        }
        static readonly Brush black = Theme.Frozen(174, 12, 14, 24);
        static readonly Brush gold = Theme.Frozen(255, 255, 201, 68);
        static readonly Brush shine = Theme.Frozen(40, 255, 255, 255);
        static MacText Line(string text, double size, bool strong = false)
        {
            var line = Label(text, size, strong ? FontWeights.SemiBold : FontWeights.Normal);
            line.TextTrimming = TextTrimming.CharacterEllipsis; line.TipWhenTrimmed = true;
            if (!strong) line.Foreground = Theme.SubText;
            return line;
        }
        static Border TagLine(string text)
        {
            var ink = Label(text, 11, FontWeights.Medium); ink.Foreground = Brushes.White;
            return new Border { Child = ink, CornerRadius = new CornerRadius(7), Background = black, IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(9), Padding = new Thickness(8, 3, 8, 4) };
        }
        string StarAction(bool star)
        {
            if (walls) return star ? "Убрать из избранного" : "В избранное";
            return star ? "Открепить из избранного" : "Закрепить в избранном";
        }
        void Bind(Card card, ShelfEntry item)
        {
            card.Version++;
            card.Item = item;
            card.Ground.Child.Visibility = Visibility.Visible;
            card.Live = true;
            card.Poster.BeginAnimation(OpacityProperty, null);
            card.Poster.Background = null; card.Symbol.Source = null;
            card.Placeholder.Visibility = Visibility.Visible;
            card.Ground.Background = ShelfArt.Backdrop(item.Id);
            string title = item.Label(Prefs), genre = item.Category(Prefs);
            card.Title.Text = title;
            if (card.Type != null) card.Type.Text = genre;
            if (card.Meta != null) card.Meta.Text = Prefs.Order == 2 ? genre + "  ·  " + item.Source : item.Source + "  ·  " + genre;
            if (card.Launch != null)
            {
                AutomationProperties.SetName(card.Launch, (hidden ? "Вернуть " : "Играть в ") + title);
                card.Launch.ToolTip = title + "\n" + item.Source + "  ·  " + genre;
            }
            for (int i = 0; i < card.Screens.Count; i++)
            {
                string label = title + " — " + WallpaperEngine.Description(Catalog.Engine.Displays[i], i);
                AutomationProperties.SetName(card.Screens[i], label); card.Screens[i].ToolTip = label;
            }
            card.Starred = Prefs.Get(item.Id).Star;
            card.Poster.BorderBrush = !walls && card.Starred ? gold : shine;
            card.Poster.BorderThickness = new Thickness(!walls && card.Starred ? 2 : 1);
            string star = StarAction(card.Starred);
            AutomationProperties.SetName(card.Star, star); card.Star.ToolTip = star;
            var glyph = (MacText)((Border)card.Star.Content).Child;
            glyph.Text = card.Starred ? "\uE735" : "\uE734";
            glyph.Foreground = card.Starred ? gold : Brushes.White;
            card.Star.BeginAnimation(OpacityProperty, null);
            card.Star.Opacity = card.Root.IsMouseOver || card.Starred ? 1 : 0;
        }
        Card Make(double width, double artHeight, double pitch, int perRow)
        {
            var card = new Card { Root = new Grid { Width = width, Height = pitch - 8, Background = Brushes.Transparent } };
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            card.Root.Children.Add(content);
            var cover = new Grid { Width = width, Height = artHeight };
            var radius = new CornerRadius(12);
            var emptyArt = new Grid { Clip = new RectangleGeometry(new Rect(0, 0, width, artHeight), 12, 12) };
            var orbit = new System.Windows.Shapes.Ellipse { Width = width * 1.75, Height = width * 1.75, Stroke = shine, StrokeThickness = 1.5,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-width * 0.35, 0, 0, -width * 0.7) };
            emptyArt.Children.Add(orbit);
            var ghost = Glyph(walls ? "\uE91B" : "\uE7FC", 46);
            ghost.Foreground = Brushes.White; ghost.Opacity = 0.55; ghost.HorizontalAlignment = HorizontalAlignment.Center;
            card.Placeholder = ghost; emptyArt.Children.Add(ghost);
            card.Symbol = new Image { Width = width * (squares ? .91 : .56), Height = artHeight * (squares ? .91 : .57), Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(card.Symbol, BitmapScalingMode.HighQuality);
            emptyArt.Children.Add(card.Symbol);
            card.Ground = new Border { CornerRadius = radius, Child = emptyArt };
            cover.Children.Add(card.Ground);
            card.Poster = new Border { CornerRadius = radius, BorderBrush = shine, BorderThickness = new Thickness(1) };
            RenderOptions.SetBitmapScalingMode(card.Poster, BitmapScalingMode.HighQuality);
            cover.Children.Add(card.Poster);
            if (walls)
            {
                var tag = TagLine(""); card.Type = (MacText)tag.Child; cover.Children.Add(tag);
            }
            var play = new Border { Background = black, CornerRadius = new CornerRadius(22), Width = 44, Height = 44,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Opacity = 0 };
            var arrow = Glyph(hidden ? "\uE8A7" : "\uE768", 19);
            arrow.Foreground = Brushes.White; arrow.HorizontalAlignment = HorizontalAlignment.Center;
            play.Child = arrow;
            bool clickable = !walls || hidden;
            if (clickable)
            {
                cover.Children.Add(play);
                var b = card.Launch = Control(cover, "", delegate
                {
                    if (card.Live) { if (hidden) ToggleHidden(card.Item); else Run(card.Item, -1); }
                }, false, 0);
                b.Width = width; b.Height = artHeight; b.HoverBrush = Brushes.Transparent;
                content.Children.Add(b);
            }
            else content.Children.Add(cover);
            var name = card.Title = Line("", 14, true); name.Margin = new Thickness(1, 7, 1, 0); name.Height = 19;
            content.Children.Add(name);
            if (walls && !hidden)
            {
                var displays = Catalog.Engine.Displays;
                var targets = new UniformGrid { Columns = Math.Min(perRow, Math.Max(1, displays.Count)), Margin = new Thickness(-3, 4, -3, 0) };
                for (int i = 0; i < displays.Count; i++)
                {
                    int index = i;
                    var display = displays[index];
                    var label = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                    var screen = Glyph("\uE7F4", 13); screen.Margin = new Thickness(0, 0, 6, 0);
                    label.Children.Add(screen);
                    label.Children.Add(Label("Экран " + WallpaperEngine.ScreenName(display, index), 12, FontWeights.Medium));
                    var target = Control(label, "", () => { if (card.Live) Run(card.Item, index); }, false, 0);
                    card.Screens.Add(target);
                    target.Margin = new Thickness(3, 2, 3, 2); target.NormalBrush = Theme.Card; target.HoverBrush = Theme.FocusFill;
                    targets.Children.Add(target);
                }
                content.Children.Add(targets);
            }
            else
            {
                var meta = card.Meta = Line("", 12);
                meta.Height = 17; meta.Margin = new Thickness(1, 1, 1, 0); content.Children.Add(meta);
            }
            var star = card.Star = Tool("\uE734", "", () => { if (card.Live) Star(card.Item); });
            star.NormalBrush = black; star.HoverBrush = Theme.Frozen(230, 18, 19, 26);
            star.Height = star.Width = 30; star.HorizontalAlignment = HorizontalAlignment.Right;
            star.VerticalAlignment = VerticalAlignment.Top; star.Margin = new Thickness(8);
            card.Root.Children.Add(star);
            Action<bool> hover = on =>
            {
                if (!card.Live) return;
                Motion.Lift(cover, on);
                Fade(star, card.Starred || on); if (clickable) Fade(play, on);
            };
            card.Root.MouseEnter += delegate { hover(true); };
            card.Root.MouseLeave += delegate { hover(card.Root.IsKeyboardFocusWithin); };
            card.Root.IsKeyboardFocusWithinChanged += delegate { hover(card.Root.IsMouseOver || card.Root.IsKeyboardFocusWithin); };
            card.Root.MouseRightButtonUp += (s, e) => { e.Handled = true; Edit(card.Item); };
            card.Root.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Apps) { e.Handled = true; Edit(card.Item); } };
            return card;
        }
        static void Fade(UIElement element, bool show)
        {
            double before = element.Opacity; element.Opacity = show ? 1 : 0;
            if (Motion.Enabled && element.IsVisible)
                element.BeginAnimation(OpacityProperty, Motion.Tween(before, show ? 1 : 0, show ? 105 : 85));
        }
    }
}
