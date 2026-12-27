// Use generated rows and detached WPF controls. Never run an application or read indexed documents.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacShell
{
    static partial class Perf
    {
        static void Interactions()
        {
            Theme.Set("dark");
            Catalog();
            SearchList();
            Timings();
            Sliders();
#if CURRENT
            PadInput();
#endif
        }
        static List<AppEntry> SampleApps()
        {
            string[] samples = { "Telegram", "Настройки экрана", "Фотографии", "Заметки", "Проводник", "Google Chrome",
                "Обзор задач", "Visual Studio", "Калькулятор", "Календарь", "Paint", "Spotify", "Discord", "Блокнот" };
            var entries = new List<AppEntry>();
            for (int i = 0; i < 560; i++)
            {
                var app = new AppEntry { Name = samples[i % samples.Length] + (i < samples.Length ? "" : " " + i), Id = i.ToString() };
                if (i % samples.Length == 13) app.Target = @"C:\Apps\Notepad.exe";
                AppText.Prepare(app); entries.Add(app);
            }
            return entries;
        }
        static void Catalog()
        {
            var previous = AppIndex.All;
            try
            {
                string[] queries = { "те", "руд", "хром", "кальк", "s", "ыу", "мш", "провод", "блок", "vs", "Paint",
                    "об за", "screen", "notepad", "телеграм", "проводник", "ыез", "gfhfv", "дискорд", "параметры", "-", "отсутствует" };
                AppIndex.All = SampleApps();
                var files = new List<SpotHit>();
                var order = new List<string>();
                foreach (string q in queries)
                {
                    var results = AppIndex.Find(q, 1000);
                    var expected = results.Take(6).Select(a => "a:" + a.Id);
                    var found = SpotWindow.Gather(q, files, false, false);
                    Check(found.Where(h => h.Group == "Программы").Select(h => h.Key).SequenceEqual(expected), "app ranking mismatch " + q);
                    order.Add(q + "|" + string.Join(",", results.Select(a => a.Id)) + "|" + string.Join(",", found.Select(h => h.Key)));
                }
                Check(AppIndex.Find("хром", 6).First().Name == "Google Chrome" && AppIndex.Find("notepad", 6).First().Name == "Блокнот", "aliases lost");
                if (pictures) System.IO.File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "catalog.txt"), order);
                Measure("Search 560 apps + pages", 220, i => SpotWindow.Gather(queries[i % queries.Length], files, false, false));
            }
            finally { AppIndex.All = previous; }
        }
        static void Sliders()
        {
            var slider = new MenuBarModule.VolumeSlider { Height = 22, Width = 246, Glyph = "\uE995" };
            int changed = 0; slider.Changed += x => changed++;
            Layout(slider, 246, 22);
            var visual = new DrawingVisual();
            var paint = (Action<DrawingContext>)Delegate.CreateDelegate(typeof(Action<DrawingContext>), slider, "OnRender");
            Measure("Slider thumb + glyph", 900, i =>
            {
                slider.Show((i % 100) * 0.01, i % 50 == 0);
                using (var dc = visual.RenderOpen()) paint(dc);
            });
            Check(changed == 0, "programmatic slider change");
            slider.Value = 0.31; Check(changed == 1, "lost user slider change");
            slider.Glyph = "\uE706"; slider.Height = 18; Layout(slider, 246, 18);
            using (var dc = visual.RenderOpen()) paint(dc);
#if CURRENT
            Check(((FormattedText)Get(slider, "glyphText")).Text == slider.Glyph && (double)Get(slider, "glyphHeight") == 18, "stale glyph");
#endif
        }
        static RenderTargetBitmap GridImage(PadLayout grid, List<AppEntry> entries)
        {
            var v = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            using (var dc = v.RenderOpen()) PadArt.Page(dc, grid, entries, 0, "");
            var image = new RenderTargetBitmap(grid.Grid.Width, grid.Grid.Height, 96, 96, PixelFormats.Pbgra32);
            image.Render(v); return image;
        }
        static void GridSamples()
        {
            var proof = new DrawingVisual();
            using (var dc = proof.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(44, 54, 85), Color.FromRgb(21, 29, 58), 86), null, new Rect(0, 0, 1024, 380));
                int row = 0;
                foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
                {
                    var m = new MonitorInfo { Scale = scale, Bounds = new RECT { Right = 1920, Bottom = 1080 } };
                    var grid = new PadLayout(m, 28, 990);
                    var items = new[] { "Проводник", "Звук и яркость", "Настройки MacShell", "Обзор окон" }
                        .Select(name => new AppEntry { Name = name, Note = "Программы" }).ToList();
                    var image = GridImage(grid, items);
                    int width = Math.Min(1024, 4 * grid.CellW);
                    int height = (int)Math.Ceiling(scale * 44);
                    dc.DrawImage(new CroppedBitmap(image, new Int32Rect(0, (int)grid.IconAt(0).Bottom, width, height)),
                        new Rect((1024 - width) / 2, row * 87, width, height));
                    row++;
                }
            }
            var result = new RenderTargetBitmap(1024, 380, 96, 96, PixelFormats.Pbgra32);
            result.Render(proof);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(result));
            using (var file = System.IO.File.Create(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pad-type.png"))) png.Save(file);
        }
#if CURRENT
        static void RasterChecks()
        {
            var icons = new[] { DockIcons.Launchpad(52, 94)[1], DockIcons.StartButton(52, 94)[1] };
            foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                var m = new MonitorInfo { Scale = scale, Bounds = new RECT { Right = 1920, Bottom = 1080 } };
                var grid = new PadLayout(m, 28, 990);
                var entries = Enumerable.Range(0, grid.PerPage).Select(i => new AppEntry {
                    Name = i % 3 == 0 ? "Объект и очень длинная подпись " + i : "Фото " + i,
                    Note = i % 2 == 0 ? "Новая папка" : null, Big = icons[i % 2] }).ToList();
                entries.Reverse(0, 6); entries[6].Note = "Обновлено"; entries[7].Name = "Файлы";
                var direct = GridImage(grid, entries);
                var raw = new int[grid.Grid.Width * grid.Grid.Height];
                direct.CopyPixels(raw, grid.Grid.Width * 4, 0);
                var worker = new PadPainter(grid);
                bool ready = false;
                worker.Post(delegate
                {
                    worker.Raster(entries.Take(1).ToList());
                    worker.Raster(entries);
                    ready = true;
                });
                worker.Stop(); Check(worker.Join(5000) && ready, "worker raster failed");
                foreach (int pad in new[] { 0, 19 })
                {
                    int pitch = grid.Grid.Width + pad;
                    int[] uploaded = new int[pitch * grid.Grid.Height];
                    var pinned = GCHandle.Alloc(uploaded, GCHandleType.Pinned);
                    try { worker.CopyTo(pinned.AddrOfPinnedObject(), pitch * 4); }
                    finally { pinned.Free(); }
                    for (int y = 0; y < grid.Grid.Height; y++)
                    for (int x = 0; x < pitch; x++)
                        if (uploaded[y * pitch + x] != (x < grid.Grid.Width ? raw[y * grid.Grid.Width + x] : 0))
                            throw new Exception("worker row pitch or raster mismatch at " + x + "," + y);
                }
                Console.WriteLine("Scale {0}: {1} pixels match on both row pitches", scale, raw.Length);
            }
        }
        static void Pump(int ms)
        {
            var loop = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += delegate { timer.Stop(); loop.Continue = false; };
            timer.Start(); Dispatcher.PushFrame(loop);
        }
        sealed class ButtonProbe : MenuBarModule.FlatButton
        {
            public ButtonProbe() : base(new MacText { Text = "Пример" }, new Thickness(8), 10) { }
            bool over;
            protected override bool Lit { get { return over; } }
            public void Point(bool value) { over = value; Paint(true); }
        }
        static void Transitions()
        {
            Console.WriteLine("Client animations enabled: " + Motion.Enabled);
            var toggle = new Switch();
            var button = new ButtonProbe();
            var art = new Border { Height = 24, Width = 64, Background = Theme.Accent };
            var content = new StackPanel { Children = { toggle, button, art } };
            var w = new Window { Width = 360, Height = 180, Content = content, WindowStyle = WindowStyle.None,
                ShowInTaskbar = false, ShowActivated = false, Focusable = false, Left = -32000, Top = -32000 };
            int frames = 0;
            bool switched = false, lifted = false, entering = false;
            EventHandler sample = delegate
            {
                frames++;
                double thumb = ((TranslateTransform)Get(toggle, "at")).X;
                switched |= thumb > 0 && thumb < 16;
                lifted |= art.RenderTransform.Value.OffsetY < 0;
                entering |= content.Opacity > 0 && content.Opacity < 1;
            };
            try
            {
                Motion.Start.Prepare(content); w.Show(); w.UpdateLayout();
                var size = content.RenderSize;
                Check(content.Opacity > 0 && content.IsHitTestVisible, "inert first frame");
                CompositionTarget.Rendering += sample;
                Motion.Start.Play(content);
                for (int i = 0; i < 11; ++i)
                {
                    bool on = i % 2 == 0;
                    toggle.Show(on); button.Point(on); Motion.Lift(art, on);
                    Motion.Press((ScaleTransform)Get(toggle, "squeeze"), on, Motion.Enabled);
                    (on ? Motion.Next : Motion.Previous).Play(content);
                    Pump(22);
                    double x = ((TranslateTransform)Get(toggle, "at")).X;
                    Check(x >= 0 && x <= 16 && content.RenderSize == size && content.IsHitTestVisible, "toggle or layout changed outside bounds");
                }
                Motion.Press((ScaleTransform)Get(toggle, "squeeze"), false, Motion.Enabled);
                button.Point(false); Motion.Lift(art, false); Pump(360);
                Check(toggle.IsChecked == true && ((TranslateTransform)Get(toggle, "at")).X == 16, "rapid toggle endpoint");
                Check(((SolidColorBrush)Get(toggle, "back")).Color == ((SolidColorBrush)Theme.Accent).Color, "stale switch colour");
                var plate = (Border)button.Content;
                Check(((SolidColorBrush)plate.Background).Color.A == 0, "stale hover");
                Check(content.Opacity == 1 && content.RenderTransform.Value.IsIdentity && art.RenderTransform.Value.IsIdentity, "stale entrance transform");
                Check(((ScaleTransform)Get(toggle, "squeeze")).Value.IsIdentity, "stale press");
                if (Motion.Enabled) Check(switched && lifted && entering, "missing intermediate switch, lift or fade frames");
                Console.WriteLine("11 reversals, {0} WPF callbacks, settled", frames);
            }
            finally { CompositionTarget.Rendering -= sample; w.Close(); }

            new Config().Save();
            var settings = new SettingsWindow(delegate { })
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000,
                ShowInTaskbar = false, ShowActivated = false, Focusable = false
            };
            try
            {
                ((Window)settings).Show(); Pump(200);
                var clock = Stopwatch.StartNew();
                for (int i = 0; i < 32; ++i) { settings.Show(i % 8); Pump(18); }
                Pump(320);
                var pages = (Grid)Get(settings, "pages");
                var page = pages.Children.OfType<ContentControl>().Single(v => v.IsVisible);
                Check(page.Opacity == 1 && page.RenderTransform.Value.IsIdentity && (int)Get(settings, "shown") == 7, "settings stale page");
                Console.WriteLine("32 rapid tab changes, {0} ms including frame waits, settled", clock.ElapsedMilliseconds);
            }
            finally { settings.Close(); }
        }
#endif
#if CURRENT
        static void WaitForPainter(PadStage stage)
        {
            var clock = Stopwatch.StartNew();
            while (stage.Warming && clock.ElapsedMilliseconds < 3000) Pump(2);
            Check(!stage.Warming && !(bool)Get(stage, "warmFailed"), "background drawing failed or stalled");
        }
        static void PadStress()
        {
            var m = new MonitorInfo { Scale = 1.5, Bounds = new RECT { Left = -7000, Right = -3160, Bottom = 2160 } };
            var grid = new PadLayout(m, 42, 2040);
            var icon = DockIcons.Overview(78, grid.Icon)[1];
            var entries = Enumerable.Range(0, grid.PerPage * 10).Select(i => new AppEntry { Name = "Программа " + i, Big = icon }).ToList();
            using (var app = Process.GetCurrentProcess())
            using (var stage = new PadStage(m.Bounds, delegate { return false; }))
            {
                stage.Use(m, grid);
                Check(stage.SurfaceLimit == 3, "expected minimum page budget for 4K");
                stage.SetItems(entries, "", true, 1); stage.Draw(0);
                var pages = (System.Collections.IList)Get(stage, "pages");
                long start = 0, peak = 0;
                for (int pass = 0; pass <= 60; pass++)
                {
                    int at = pass % 16; if (at > 8) at = 16 - at;
                    stage.Draw(at); stage.Turn(at, false);
                    for (int i = 0; i < 2 && stage.CanPreload(at); i++)
                    {
                        stage.DrawNext(at, () => true); WaitForPainter(stage);
                    }
                    Check(!stage.CanPreload(at) && (bool)Get(pages[at], "Drawn") && (bool)Get(pages[at + 1], "Drawn") &&
                        (at == 0 || (bool)Get(pages[at - 1], "Drawn")), "wrong 4K neighbours");
                    Check(pages.Cast<object>().Count(p => Get(p, "Pic") != null) <= 3, "4K surfaces grew");
                    app.Refresh(); peak = Math.Max(peak, app.PrivateMemorySize64);
                    if (pass < 4) continue;
                    if (pass == 4 || pass == 60)
                    {
                        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); Pump(100); app.Refresh();
                        if (pass == 4) start = peak = app.PrivateMemorySize64;
                    }
                    if (pass == 4 || pass % 10 == 0)
                        Console.WriteLine("4K pass {0}, private {1:F1} MiB, peak {2:F1} MiB, handles {3}, threads {4}",
                            pass, app.PrivateMemorySize64 / 1048576.0, peak / 1048576.0, app.HandleCount, app.Threads.Count);
                    Check(peak - start < 64L * 1048576, "unbounded staging memory");
                }
                Check(app.PrivateMemorySize64 - start < 64L * 1048576, "retained pages");
                var worker = (DockWorker)Get(stage, "painter");
                stage.Hide(); Check(worker.Join(3000), "preload worker alive after hide");
                worker = null;
                Check(Get(stage, "painter") == null && !stage.Warming, "worker retained");
                stage.Cool();
                Check(pages.Count == 0 && stage.L == null, "grid retained after cooldown");
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); Pump(100); app.Refresh();
                Console.WriteLine("4K after hide and cooldown, private {0:F1} MiB, handles {1}, threads {2}",
                    app.PrivateMemorySize64 / 1048576.0, app.HandleCount, app.Threads.Count);
            }
        }
#endif
        static void Compositor()
        {
            // Exercise the actual WinRT compositor surfaces without showing a fullscreen window.
            var monitor = new MonitorInfo { Scale = 1, Bounds = new RECT { Left = -3000, Right = -1080, Bottom = 1080 } };
            var grid = new PadLayout(monitor, 28, 990);
            var apps = Enumerable.Range(0, 4 * grid.PerPage).Select(i => new AppEntry { Name = "Программа " + i }).ToList();
#if CURRENT
            var dock = new DockBack(monitor, delegate { });
            var glass = DockGlass.Create(dock.Handle);
            try
            {
                if (glass != null)
                {
                    glass.Shape(80, 670, 72, 20);
                    for (int i = 0; i <= 88; i++) glass.Shape(80, 670, 72, 20, i);
                    glass.Shape(80, 670, 72, 24, 88);
                    dynamic clip = Get(glass, "clip");
                    Check(clip.Top == 88.5f && clip.Bottom == 159.5f && clip.TopLeftRadius.X == 24f, "Dock clip or radius stale");
                    glass.Shape(70, 680, 72, 24);
                    Check(clip.Top == 0.5f && clip.Left == 70.5f && clip.Right == 679.5f, "Dock clip after reveal");
                }
                Console.WriteLine("Dock backdrop " + (glass == null ? "unavailable" : "OK"));
            }
            finally { if (glass != null) glass.Dispose(); dock.DestroyHandle(); }
#endif
            using (var stage = new PadStage(monitor.Bounds, delegate { return false; }))
            {
                stage.Use(monitor, grid);
                stage.SetItems(apps, "", true, 1); stage.Draw(0);
                stage.Search("", true); stage.Dots(4, 0); stage.Select(1, -1);
                stage.Appear(true, 180);
                int version = 1;
                Measure("Update other pad page", 25, i =>
                {
                    apps[grid.PerPage].Name = "Новое " + i;
                    stage.SetItems(apps, "", true, ++version); stage.Draw(0); stage.Search("", true); stage.Dots(4, 0);
                });
                var pictures = new[] { DockIcons.StartButton(52, 94)[1], DockIcons.Overview(52, 94)[1] };
                int swap = 0;
                Measure("Update visible icons", 25, i =>
                {
                    var bitmap = pictures[swap++ % 2];
                    for (int slot = 0; slot < grid.PerPage; slot++) apps[slot].Big = bitmap;
                    stage.SetItems(apps, "", true, ++version); stage.Draw(0);
                });
                Measure("New visible grid", 16, i =>
                {
                    for (int slot = 0; slot < grid.PerPage; slot++) apps[slot].Name = "Программа " + slot + " " + swap;
                    swap++; stage.SetItems(apps, "", true, ++version); stage.Draw(0);
                });
                // Simulate input arriving just as painting a spare page starts. Count actual
                // time until the dispatcher processes it, not merely the time to enqueue work.
                var delays = new double[15]; var costs = new double[15];
                var ui = Dispatcher.CurrentDispatcher;
                var pages = (System.Collections.IList)Get(stage, "pages");
                for (int pass = -1; pass < delays.Length; pass++)
                {
                    for (int k = 0; k < grid.PerPage; k++)
                        apps[grid.PerPage + k].Name = "Программа " + pass + " " + k;
                    stage.SetItems(apps, "", true, ++version); stage.Draw(0);
                    double lag = -1; var clock = Stopwatch.StartNew();
                    ui.BeginInvoke(DispatcherPriority.Input, new Action(delegate { lag = clock.Elapsed.TotalMilliseconds; }));
#if CURRENT
                    stage.DrawNext(0, () => true);
#else
                    stage.DrawNext(0);
#endif
                    if (pass >= 0) costs[pass] = clock.Elapsed.TotalMilliseconds;
                    ui.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
                    Check(lag >= 0, "input not delivered");
                    if (pass >= 0) delays[pass] = lag;
#if CURRENT
                    WaitForPainter(stage);
#endif
                    Check((bool)Get(pages[1], "Drawn"), "missing adjacent page");
                }
                Array.Sort(delays); Array.Sort(costs);
                Console.WriteLine("Input during preload: n={0}, p50 {1:F3} ms, max {2:F3} ms", delays.Length, delays[7], delays.Last());
                Console.WriteLine("Preload call on UI: n={0}, p50 {1:F3} ms, max {2:F3} ms", costs.Length, costs[7], costs.Last());
#if CURRENT
                stage.DrawNext(0, () => true); Check(stage.Warming, "expected asynchronous preload");
                apps[grid.PerPage * 2].Big = pictures[0]; stage.SetItems(apps, "", true, ++version);
                WaitForPainter(stage);
                Check(!(bool)Get(pages[2], "Drawn"), "stale preload replaced a new icon");
                stage.DrawNext(0, () => false); WaitForPainter(stage);
                Check(!(bool)Get(pages[2], "Drawn"), "preload interrupted a gesture");
                stage.DrawNext(0, () => true); stage.Draw(2); WaitForPainter(stage);
                Check((bool)Get(pages[2], "Drawn"), "direct turn lost to worker");
#endif
                for (int page = 1; page < 4; page++) stage.Draw(page);
                stage.Turn(1, true); stage.Turn(0, true); stage.MoveTo(200);
                stage.Turn(1, true); stage.Turn(3, true); stage.Turn(0, false);
                Check(stage.Position == 0, "Launchpad position after jump");
                stage.Appear(false, 90);
#if CURRENT
                stage.Appear(true, 0); stage.Appear(false, 0);
                stage.SetItems(apps, "та же выдача", true, ++version);
                Check(!stage.CanPreload(0), "identical pages repainted");
                apps[0].Note = "Другое"; stage.SetItems(apps, "та же выдача", true, ++version);
                Check(stage.CanPreload(0), "stale note"); stage.Draw(0);
                Check(!stage.CanPreload(0), "unrelated pages invalidated");
                for (int i = 0; i < 45; i++)
                    Check(stage.DotAt(new Point((grid.Width - 420) / 2 + PadArt.DotX(grid, 420, 45, i), grid.DotsY), 45) == i, "nearest dot");
#endif
                var many = Enumerable.Range(0, 16 * grid.PerPage).Select(i => new AppEntry { Name = "Значок " + i }).ToList();
                stage.SetItems(many, "", true, ++version);
                var surfaces = new HashSet<object>(); int peak = 0;
                foreach (int index in Enumerable.Range(0, 16).Concat(Enumerable.Range(0, 15).Reverse()))
                {
                    stage.Draw(index); stage.Turn(index, false);
#if CURRENT
                    for (int j = 0; j < 6 && stage.CanPreload(index); j++)
                    {
                        stage.DrawNext(index, () => true); WaitForPainter(stage);
                    }
                    Check(!stage.CanPreload(index), "preload never idles");
#endif
                    Check((bool)Get(pages[index], "Drawn"), "evicted visible page");
                    var visible = pages.Cast<object>().Select(p => Get(p, "Pic")).Where(pic => pic != null).ToList();
                    Check(visible.Distinct().Count() == visible.Count, "surface used twice");
                    surfaces.UnionWith(visible); peak = Math.Max(peak, visible.Count);
                }
                Console.WriteLine("16 pages, {0} apps: {1} unique surfaces, {2} peak, {3:F1} MiB raw grid pixels",
                    many.Count, surfaces.Count, peak, peak * 4.0 * grid.Grid.Width * grid.Grid.Height / 1048576);
#if CURRENT
                Check(surfaces.Count <= stage.SurfaceLimit, "page textures grew");
                stage.Turn(1, true);
                if (Motion.Enabled)
                {
                    Check(stage.Hold(), "press missed page movement");
                    double stopped = stage.Position;
                    Pump(50);
                    Check(!stage.Turning && stage.Position == stopped && !stage.Hold(), "page moved between press and release");
                }
                stage.DragTo(grid.Width * 7.5); stage.Draw(14);
                Check((bool)Get(pages[7], "Drawn") && (bool)Get(pages[8], "Drawn") && (bool)Get(pages[14], "Drawn"), "lost drag frame");
                stage.Turn(14, true); stage.DragTo(grid.Width * 2.4); stage.Turn(3, true); stage.DragTo(-30); stage.Turn(0, false);
                stage.SetItems(new List<AppEntry>(), "!!!", true, ++version);
                stage.Draw(0); Check((bool)Get(pages[0], "Drawn") && !stage.CanPreload(0), "empty after recycling");
                stage.SetItems(many, "", true, ++version); stage.Draw(0);
                stage.DrawNext(0, () => true);
#endif
                stage.Cool(); stage.Use(monitor, grid); stage.SetItems(apps, "", true, ++version);
                stage.Draw(0); stage.Search("", true); stage.Dots(4, 0);
#if CURRENT
                Pump(180);
                Check(!stage.Warming && stage.CanPreload(0) && !(bool)Get(pages[1], "Drawn"), "stale page after reset");
#endif
            }
        }
#if CURRENT
        static void PadInput()
        {
            var w = new PageWheel();
            Check(w.Step(120, 1) == 1 && w.Step(120, 15) == 1 && w.Step(-120, 16) == -1 && w.Step(240, 24) == 2, "dropped notches");
            Check(w.Step(40, 26) == 0 && w.Step(80, 45) == 1 && w.Step(90, 54) == 0 && w.Step(65, 70) == 0, "touchpad momentum");
            Check(w.Step(-80, 73) == 0 && w.Step(-40, 82) == -1, "touchpad reversal");
            Check(w.Step(-90, 300) == 0 && w.Step(-30, 450) == 0, "stale partial notch");
            Check(w.Step(60, int.MaxValue - 3) == 0 && w.Step(60, int.MinValue + 5) == 1, "tick wrap");
            foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                var m = new MonitorInfo { Scale = scale, Bounds = new RECT { Right = 1920, Bottom = 1080 } };
                var grid = new PadLayout(m, 28, 990);
                double dx = grid.Width / 2;
                for (int page = 0; page < 2; page++)
                for (int i = 0; i < grid.PerPage; i++)
                {
                    var cell = grid.IconAt(i);
                    var p = new Point(grid.Grid.X + cell.X + cell.Width / 2 + page * grid.Width - dx, grid.Grid.Y + cell.Y + cell.Height / 2);
                    if (p.X < 0 || p.X >= grid.Width) continue;
                    int expected = page * grid.PerPage + i;
                    Check(grid.Hit(p, dx, 2 * grid.PerPage) == expected, "wrong icon under moving pointer");
                    Check(grid.Hit(p, dx, expected) == -1, "empty slot launched");
                }
            }
            var apps = new List<AppEntry> { new AppEntry { Name = "Один" }, new AppEntry { Name = "Два" } };
            var stamp = new PadContents(); stamp.Capture(apps, 0, 1, "");
            apps[1].Note = "Три";
            Check(stamp.Matches(apps, 0, 1, ""), "offscreen change dirtied visible page");
            apps[0].Big = DockIcons.Launchpad(52, 84)[0];
            Check(!stamp.Matches(apps, 0, 1, ""), "delayed bitmap not detected");
            stamp.Capture(apps, 0, 1, ""); apps[0].Name = "Переименовано";
            Check(!stamp.Matches(apps, 0, 1, ""), "rename missed");
            apps.Clear(); stamp.Capture(apps, 0, 1, "Загрузка");
            Check(!stamp.Matches(apps, 0, 1, "Нет результатов"), "stale empty state");
        }
#endif
        static void Timings()
        {
#if !CURRENT
            var ease = (Ease)Delegate.CreateDelegate(typeof(Ease), typeof(DockModule).GetMethod("Ease", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static));
#endif
            foreach (int hz in new[] { 30, 60, 90, 120, 144, 165, 240 })
            {
                foreach (bool zoom in new[] { true, false })
                {
                    double x = 0, dt = 1.0 / hz;
#if CURRENT
                    double speed = 0;
                    double rate = zoom ? DockModule.ZoomRate : DockModule.SlideRate;
#endif
                    int n = 0, near = 0; bool active;
                    do
                    {
                        double before = x;
#if CURRENT
                        active = Motion.Approach(ref x, ref speed, 1, rate, dt);
#else
                        active = ease(ref x, 1, dt, zoom ? 0.07 : 0.06, 0.004);
#endif
                        n++; if (near == 0 && x >= 0.95) near = n;
                        Check(x >= before && x <= 1 && n <= hz, "Dock monotonic motion");
                    } while (active);
                    Check(x == 1, "Dock exact endpoint");
                    if (hz == 60 || hz == 144) Console.WriteLine("{0} {1} Hz: 95% {2:F1} ms, stop {3:F1} ms", zoom ? "zoom" : "slide", hz, 1000 * near * dt, 1000 * n * dt);
#if CURRENT
                    Check(near * dt <= (zoom ? 0.15 : 0.18) && n * dt <= 0.28, "Dock response time");
                    for (int i = 0; i < hz * 2; ++i)
                    {
                        Motion.Approach(ref x, ref speed, i % 9 < 5 ? 0 : 1, rate, i % 7 == 0 ? 0.08 : dt);
                        Check(x >= 0 && x <= 1 && !double.IsNaN(speed), "overshoot during reversals");
                    }
                    for (int i = 0; i < hz; ++i) Motion.Approach(ref x, ref speed, 0, rate, dt);
                    Check(x == 0 && speed == 0, "Dock still moving");
#endif
                }
            }
        }
#if CURRENT
        static void DockResponse(DockModule dock, Border root, Action<double> draw)
        {
            var item = Get(dock, "hovered");
            Set(dock, "winH", 184.0); Set(dock, "ampTarget", 1.0);
            Layout(root, 1200, 184); draw(0);
            var bubble = Get(item, "Bubble"); var label = Get(item, "Label");
            Set(dock, "mouse", -240.0); draw(0); Set(dock, "mouse", 21.0); draw(0);
            Check(bubble != null && bubble == Get(item, "Bubble") && label == Get(item, "Label"), "lost label on return");
            Set(dock, "pressed", item);
            dock.Advance(0.04, 0.04, true); draw(0.04);
            Check((double)Get(item, "Press") > 0.8, "delayed press");
            Snapshot(root, "dock-press");
            Set(dock, "pressed", null);
            item.GetType().GetMethod("Jump", Fields).Invoke(item, new object[] { 0.0, true });
            dock.Advance(0.31, 0.1, true); draw(0.31);
            Check((double)Get(item, "Top") >= 37 && (double)Get(item, "Top") < 63, "tooltip clipped above jump");
            Snapshot(root, "dock-jump");
            Set(dock, "shown", false); Set(dock, "ampTarget", 0.0);
            dock.Advance(0.36, 0.05, true);
            Check((double)Get(dock, "away") > 0 && (double)Get(dock, "away") < 1, "unfinished hide");
            Check(!dock.Advance(0.4, 0.04, false) && (double)Get(dock, "away") == 1 && (double)Get(item, "Bounce") < 0, "system animations disabled");
            Set(dock, "shown", true); Set(dock, "winH", 152.0); dock.Advance(0.5, 0.1, false);
        }
#endif
        static List<SpotHit> Results(int step)
        {
            string query = new[] { "М", "Му", "Муз", "Музы", "Музык", "Музыка", "Музык", "Музы" }[step % 8];
            var hits = new List<SpotHit>();
            for (int i = 0; i < 12; i++)
            {
                bool web = i == 11;
                hits.Add(new SpotHit {
                    Key = "r" + i, Group = i < 5 ? "Программы" : i < 8 ? "Параметры" : web ? "Интернет" : "Файлы и папки",
                    Title = web ? "Искать «" + query + "» в интернете" : new[] { "Музыка", "Звукозапись", "Медиапроигрыватель", "Монтаж", "Метро", "Громкость", "Звук", "Микрофон", "Моя музыка", "Аудио", "Подборка" }[i],
                    Glyph = i < 5 ? "\uE8D6" : i < 8 ? "\uE713" : web ? "\uE774" : "\uE8B7",
                    Colour = i < 5 ? Colors.OrangeRed : i < 8 ? Colors.DimGray : Colors.DodgerBlue,
                    Detail = i >= 8 && !web ? "Библиотека › Музыка" : ""
                });
            }
            return hits;
        }
        static void BindSearch(StackPanel list, List<SpotHit> hits, Action<SpotHit, bool> run)
        {
#if CURRENT
            ((SpotRows)list).Update(hits, 0);
#else
            list.Children.Clear(); string group = null;
            foreach (var h in hits)
            {
                if (h.Group != group) { list.Children.Add(SpotWindow.Head(h.Group, group == null)); group = h.Group; }
                list.Children.Add(SpotWindow.Line(h, run));
            }
            SpotWindow.Paint(hits[0], true);
#endif
        }
        // Post at most one change per frame. Count the first subsequent WPF rendering callback
        // with the new results laid out. No keyboard hooks, real file index, forced layout or launch.
        static void Typing()
        {
            Theme.Set("dark");
            Action<SpotHit, bool> run = (h, ctrl) => { throw new Exception("unexpected search action"); };
#if CURRENT
            var list = new SpotRows(run, i => { });
#else
            var list = new StackPanel();
#endif
            var box = new TextBox { FontSize = 23, Height = 46 };
            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
            var panel = new DockPanel { Children = { box, scroll }, Background = Theme.Solid };
            DockPanel.SetDock(box, System.Windows.Controls.Dock.Top);
            var w = new Window { Width = 680, Height = 620, Content = panel, WindowStyle = WindowStyle.None,
                AllowsTransparency = true, ShowInTaskbar = false, ShowActivated = false, Focusable = false, Left = -32000, Top = -32000 };
            var previous = AppIndex.All;
            var files = Results(0).Where(h => h.Group == "Файлы и папки").ToList();
            string[] queries = { "З", "За", "Зам", "Заме", "Замет", "Заметк", "Заметки", "Заметк", "Замет", "Заме", "Зам", "За" };
            const int warm = 24, n = 120;
            int step = 0, changes = 0;
            var total = new double[n]; var work = new double[n];
            List<SpotHit> hits = null;
            box.TextChanged += delegate
            {
                hits = SpotWindow.Gather(box.Text, files, false, false);
                BindSearch(list, hits, run); changes++;
            };
            var loop = new DispatcherFrame();
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            timeout.Tick += delegate { loop.Continue = false; };
            var clock = Stopwatch.StartNew();
            TimeSpan? last = null; double posted = 0, spent = 0;
            bool pending = false;
            EventHandler render = delegate(object sender, EventArgs args)
            {
                var time = ((RenderingEventArgs)args).RenderingTime;
                if (time == last || step >= n + warm) return;
                last = time;
                if (pending)
                {
                    if (changes != step + 1 || !list.IsArrangeValid || !hits[0].Row.IsArrangeValid) return;
                    double elapsed = clock.Elapsed.TotalMilliseconds - posted;
                    Check(hits[0].Group == "Программы" && hits.Last().Title.Contains(queries[step % queries.Length]),
                        "stale or missing typed results");
                    if (step >= warm) { total[step - warm] = elapsed; work[step - warm] = spent; }
                    if (++step == n + warm) { loop.Continue = false; return; }
                }
                pending = true; posted = clock.Elapsed.TotalMilliseconds;
                w.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
                {
                    double start = clock.Elapsed.TotalMilliseconds;
                    box.Text = queries[step % queries.Length];
                    spent = clock.Elapsed.TotalMilliseconds - start;
                }));
            };
            try
            {
                AppIndex.All = SampleApps();
                w.Show(); CompositionTarget.Rendering += render; timeout.Start(); Dispatcher.PushFrame(loop);
            }
            finally { CompositionTarget.Rendering -= render; timeout.Stop(); w.Close(); AppIndex.All = previous; }
            Check(step == n + warm && changes == step, "typing timeout or skipped input: " + step + "/" + changes);
            Array.Sort(total); Array.Sort(work);
            Console.WriteLine("Typing n={0}, change p50 {1:F3} / p95 {2:F3} ms, queued to WPF p50 {3:F3} / p95 {4:F3} ms",
                n, work[n/2], work[n*95/100], total[n/2], total[n*95/100]);
        }
        static void SearchList()
        {
            Action<SpotHit, bool> run = (h, ctrl) => { throw new Exception("unexpected search action"); };
#if CURRENT
            var list = new SpotRows(run, i => { });
#else
            var list = new StackPanel();
#endif
            var root = new Border { Background = Theme.Solid, Child = list, Padding = new Thickness(8) };
            var variants = Enumerable.Range(0, 8).Select(Results).ToArray();
            Measure("Search rows + layout", 160, i =>
            {
                BindSearch(list, variants[i % 8], run);
                Layout(root, 680, 620);
            });
            Snapshot(root, "search-rows");
#if CURRENT
            var first = Results(0);
            first[0].Key = "=";
            first[0].File = @"C:\Test\Notes";
            first[0].Detail = "Документы › … › Notes";
            list.Update(first, 0); Layout(root, 680, 620);
            var row = first[0].Row;
            Check((string)first[0].More.ToolTip == first[0].File && row.Height == 46, "path tip and calculator height");
            var second = Results(3);
            list.Update(second, 3); Layout(root, 680, 620);
            Check(first.All(x => x.Row == null && x.Place == null), "stale file receiver");
            Check(second[0].Row == row && row.Height == 38 && second[0].Name.FontSize == 14 && second[0].More.ToolTip == null, "rebound search row");
            Check(row.Background == Brushes.Transparent && second[3].Row.Background == (Brush)Theme.Selection, "recycled selection");
            first[0].Icon = new DrawingImage(); SpotRows.Thumbnails(first);
            Check(!(second[0].Place.Child is Image), "late icon from old query");
            second[0].Icon = first[0].Icon; SpotRows.Thumbnails(second);
            Check(second[0].Place.Child is Image, "missing current icon");
            second.Reverse(); second.RemoveRange(1, 3);
            list.Update(second, -1);
            Check(second.All(h => h.Row != null && h.Row.Parent == list) && second.Select(x => x.Row).Distinct().Count() == second.Count,
                "lost row during regrouping");
            Check(second.Last().Place.Child is Image && !(second[0].Place.Child is Image), "icon migrated to wrong result");
            list.ClearResults();
            Check(list.Children.Count == 0 && second.All(x => x.Row == null), "results after close");
#endif
        }
    }
}
