#if CURRENT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacShell
{
    static partial class Perf
    {
        static void ShelfChecks()
        {
            string dir = Path.Combine(Log.Dir, "shelves-" + Guid.NewGuid().ToString("N"));
            string only = Config.Only; Config.Only = null; Directory.CreateDirectory(dir);
            try
            {
                foreach (string name in new[] { "games", "wallpapers" })
                {
                    var c = new Config();
                    Check(Config.Ids.Contains(name) && !c.On(name), "opt-in " + name);
                    c.Set(name, true); Check(c.On("dock") && c.On(name), "needs Dock");
                    c.Set("dock", false); Check(!c.Wanted(name), "disabled with Dock");
                }
                ShelfFilesCheck(dir);
                var chips = new StackPanel { Orientation = Orientation.Horizontal, Background = Theme.DockSolid };
                foreach (bool wall in new[] { false, true })
                foreach (var icon in ShelfArt.Icon(wall, 52, 84))
                {
                    Check(icon.IsFrozen, "Dock icon");
                    chips.Children.Add(new Image { Width = icon.PixelWidth, Source = icon, Margin = new Thickness(6) });
                }
                Layout(chips, 320, 96); Snapshot(chips, "shelf-icons");
                foreach (bool wall in new[] { false, true }) ShelfLayout(dir, wall);
            }
            finally { Config.Only = only; Theme.Set("dark"); Directory.Delete(dir, true); }
        }
        static void ShelfFilesCheck(string dir)
        {
            var local = Path.Combine(dir, "Games"); Directory.CreateDirectory(local);
            string game = Path.Combine(local, "Game One"); Directory.CreateDirectory(game);
            string bin = Path.Combine(game, "bin", "x64"); Directory.CreateDirectory(bin);
            var exe = Path.Combine(bin, "GameOne.exe"); File.WriteAllBytes(exe, new byte[0]);
            File.WriteAllText(Path.Combine(game, "unins000.exe"), "");
            File.WriteAllText(Path.Combine(local, "setup.exe"), "");
            Directory.CreateDirectory(Path.Combine(local, "Support"));
            var cat = new ShelfCatalog(() => false);
            var games = new GameLibrary(cat); games.Standalone(local); games.Manual(exe);
            Check(cat.Items.Count == 1 && cat.Items[0].Target == exe && cat.Items[0].Source == "Без лаунчера", "standalone / no duplicates / filters");
            Check(cat.Nested.Contains(local), "watch standalone folder");
            var next = Path.Combine(local, "Two.exe"); File.WriteAllText(next, "");
            games.Standalone(local); Check(cat.Items.Count == 2, "discover new EXE");
            File.Delete(next);
            cat = new ShelfCatalog(() => false); new GameLibrary(cat).Standalone(local);
            Check(cat.Items.Count == 1, "remove missing EXE");
            var prefs = new ShelfPrefs { Folders = { local }, Games = { exe }, Order = 2 };
            var id = cat.Items[0].Id;
            var info = prefs.Change(id); info.Star = true; info.Genre = "Стратегия"; info.Title = "Остров";
            string path = Path.Combine(dir, "collection.json"); File.WriteAllText(path, prefs.Serialize());
            prefs = ShelfPrefs.Load(path);
            Check(prefs.Order == 2 && prefs.Get(id).Star && prefs.Get(id).Genre == "Стратегия" &&
                prefs.Folders.Single() == local && prefs.Games.Single() == exe, "persist local choices");
            Check(prefs.Select(cat.Items, "остров страт", false).Count == 1, "search title + genre");
            prefs.Change(id).Hidden = true;
            Check(prefs.Select(cat.Items, "", false).Count == 0 && prefs.Select(cat.Items, "", true).Count == 1, "hide without deleting");
            Check(!ShelfFiles.Local(@"\\server\share\game.exe") && ShelfFiles.Under(bin, @"..\..\unins000.exe") == null, "reject external resources");
            var steam = Path.Combine(dir, "Steam");
            var second = Path.Combine(dir, "Second Steam");
            var apps = Path.Combine(second, "steamapps");
            var home = Path.Combine(steam, "steamapps");
            Directory.CreateDirectory(home); Directory.CreateDirectory(Path.Combine(apps, "common", "Neon"));
            File.WriteAllText(Path.Combine(home, "libraryfolders.vdf"), "\"path\" \"" + second.Replace("\\", "\\\\") + "\"");
            string manifest = "\"name\" \"Neon\"\n\"installdir\" \"Neon\"\n\"StateFlags\" \"6\"\n\"appid\" \"51\"";
            File.WriteAllText(Path.Combine(apps, "appmanifest_51.acf"), manifest);
            File.WriteAllText(Path.Combine(apps, "appmanifest_52.acf"), manifest.Replace("51", "52").Replace("\"6\"", "\"1\""));
            File.WriteAllText(Path.Combine(apps, "appmanifest_53.acf"), manifest.Replace("51", "53").Replace("Neon", ".."));
            var cover = Path.Combine(steam, @"appcache\librarycache\51\hash");
            Directory.CreateDirectory(cover); File.WriteAllText(Path.Combine(cover, "library_capsule.jpg"), "");
            var vdf = Path.Combine(steam, @"appcache\appinfo"); Directory.CreateDirectory(vdf);
            File.WriteAllBytes(Path.Combine(vdf, "appinfo_00.vdf"), new byte[] { 42, 68, 86, 7, 1, 0, 0, 0 });
            var library = new ShelfCatalog(() => false); var scan = new GameLibrary(library); scan.Steam(steam);
            Check(library.Items.Count == 1 && library.Items[0].Art != null && library.Items[0].Target == "steam://rungameid/51", "Steam secondary drive + damaged cache");
            SteamCacheCheck(steam);
            var data = new { InstallLocation = bin, LaunchExecutable = "GameOne.exe", AppName = "sky", CatalogNamespace = "studio",
                CatalogItemId = "ref", DisplayName = "Sky", AppCategories = new[] { "games", "applications" } };
            var json = new JavaScriptSerializer().Serialize(data);
            File.WriteAllText(Path.Combine(dir, "game.item"), json);
            File.WriteAllText(Path.Combine(dir, "editor.item"), json.Replace("games", "engines").Replace("sky", "unreal"));
            File.WriteAllText(Path.Combine(dir, "bad.item"), "{");
            scan.Epic(dir);
            Check(library.Items.Count == 2 && library.Items.Last().Target.Contains("studio%3Aref%3Asky?"), "Epic games only");
            var ws = new ShelfCatalog(() => false);
            string scene = Path.Combine(dir, "environments", "City lights"); Directory.CreateDirectory(scene);
            File.WriteAllText(Path.Combine(scene, "project.json"), "{\"type\":\"Scene\",\"title\":\"City\",\"file\":\"city.json\",\"preview\":\"night.jpg\"}");
            File.WriteAllText(Path.Combine(scene, "night.jpg"), ""); File.WriteAllText(Path.Combine(scene, "city.pkg"), "");
            string unsafeDir = Path.Combine(dir, "environments", "executable"); Directory.CreateDirectory(unsafeDir);
            File.WriteAllText(Path.Combine(unsafeDir, "project.json"), "{\"type\":\"application\",\"file\":\"program.exe\"}");
            File.WriteAllText(Path.Combine(unsafeDir, "program.exe"), "");
            WallpaperEngine.Projects(ws, Path.GetDirectoryName(scene), "Workshop");
            var project = ws.Items.Single();
            Check(project.Art != null && project.Title == "City", "scene and packed file with custom name");
            var displays = TestScreens();
            var engine = new WallpaperEngine("", displays, true);
            string command = engine.Arguments(project, 1, displays);
            Check(command == "-control openWallpaper -file \"" + project.Target + "\" -monitor 1", "quote path and target second monitor");
            Check(engine.Arguments(project, 0, displays.AsEnumerable().Reverse().ToList()) == null, "reject stale monitor order");
            Check(engine.Arguments(project, 2, displays) == null && engine.Arguments(project, -1, displays) == null, "no default screen on invalid input");
            project.Target = exe; Check(engine.Arguments(project, 0, displays) == null, "project.json only");
        }
        // A minimal v42 index and binary KV record. No client files or accounts.
        static void SteamCacheCheck(string folder)
        {
            var dir = Path.Combine(folder, @"appcache\appinfo"); Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "appinfo_01.vdf");
            var words = new[] { "appinfo", "appid", "common", "type", "primary_genre", "config", "launch", "0", "executable" };
            var table = System.Text.Encoding.UTF8.GetBytes(string.Join("\0", words) + "\0");
            foreach (var kind in new[] { "Game", "Application" })
            {
                using (var body = new MemoryStream())
                using (var b = new BinaryWriter(body))
                {
                    Action<int> open = i => { b.Write((byte)0); b.Write(i); };
                    Action<int, string> field = (i, s) => { b.Write((byte)1); b.Write(i); b.Write(System.Text.Encoding.UTF8.GetBytes(s + "\0")); };
                    b.Write(new byte[20]); open(0); b.Write((byte)2); b.Write(1); b.Write(51);
                    open(2); field(3, kind); field(4, "3"); b.Write((byte)8);
                    open(5); open(6); open(7); field(8, "Neon.exe"); b.Write(new byte[] { 8, 8, 8, 8, 8 });
                    using (var output = File.Create(file))
                    using (var w = new BinaryWriter(output))
                    {
                        w.Write(0x0756442A); w.Write(1); w.Write(1); w.Write(256);
                        w.Write(1); w.Write(80); w.Write(words.Length); w.Write(table.Length); w.Write((int)body.Length); w.Write(0L);
                        w.Write(51); w.Write(0); w.Write((int)body.Length); w.Write(64); w.Write(new byte[64]);
                        w.Write(table); w.Write(body.ToArray());
                    }
                }
                var reader = SteamFiles.Metadata(folder, new HashSet<uint> { 51 }, () => false);
                Check(reader.Count == 1 && reader[51].IsGame == (kind == "Game") && reader[51].Genre == "Ролевая игра" &&
                    reader[51].Exe == "Neon.exe", "Steam v42 metadata and application filtering");
                var cat = new ShelfCatalog(() => false); new GameLibrary(cat).Steam(folder);
                Check(cat.Items.Count == (kind == "Game" ? 1 : 0), "Steam v42 non-game exclusion");
            }
        }
        static List<MonitorInfo> TestScreens()
        {
            return new List<MonitorInfo>
            {
                new MonitorInfo { Device = @"\\.\DISPLAY1", Primary = true, Scale = 1, Bounds = new RECT { Right = 2560, Bottom = 1440 } },
                new MonitorInfo { Device = @"\\.\DISPLAY3", Scale = 1.5, Bounds = new RECT { Left = -1920, Right = 0, Bottom = 1080 } }
            };
        }
        static void ShelfLayout(string dir, bool walls)
        {
            var catalog = new ShelfCatalog(() => false) { Engine = new WallpaperEngine("", TestScreens(), true) };
            string[] games = { "Aerial", "Borealis", "Copper Bay", "Drift", "Evergreen", "Highland", "Jetstream", "Korona", "Mirage", "Orbit" };
            string[] places = { "Алый рассвет", "Белые скалы", "Вечерний свет", "Горный перевал", "Далёкий берег", "Зелёная долина", "Млечный путь", "Полночь", "Штиль", "Янтарный лес" };
            string[] kinds = { "Стратегия", "Симулятор", "Приключение", "Гонки", "Экшен" };
            var art = new List<string>();
            for (int i = 0; i < games.Length; i++) art.Add(FixtureArt(dir, walls, games[i], i));
            for (int i = 0; i < (walls ? 500 : 90); i++)
            {
                int k = i % games.Length;
                string prefix = i < 10 ? "" : (walls ? "Яркий пейзаж " : "Voyage ") + i + " ";
                catalog.Items.Add(new ShelfEntry { Id = "sample" + i, Title = i < 10 ? (walls ? places : games)[k] : prefix.Trim(),
                    Source = walls ? "Workshop" : new[] { "Steam", "Xbox", "GOG", "Epic Games", "Без лаунчера" }[i % 5],
                    Genre = walls ? (i % 2 == 0 ? "Сцена" : "Видео") : kinds[i % 5], Art = art[k], Wide = walls });
            }
            foreach (var theme in new[] { "dark", "light" })
            {
                Theme.Set(theme); int calls = 0, target = -2;
                var browser = new ShelfBrowser(walls) { Run = (entry, n) => { calls++; target = n; }, Save = () => { }, Refresh = () => { } };
                try
                {
                    var prefs = new ShelfPrefs(); prefs.Change("sample1").Star = true;
                    browser.Begin(); browser.Show(catalog, prefs);
                    double w = walls ? 962 : 954;
                    Action<double, double> draw = (width, height) =>
                    {
                        Layout(browser, width, height); Pump(45); Layout(browser, width, height);
                        foreach (var b in Children<MenuBarModule.FlatButton>(browser)) b.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent, b));
                    };
                    draw(w, 658); draw(w, 658);
                    var shown = (IDictionary)Get(browser, "visible");
                    Check(shown.Count >= 4 && shown.Count < 40, "virtualized shelf count " + shown.Count);
                    var scroll = (ScrollViewer)Get(browser, "scroll");
                    Check(scroll.ScrollableHeight > 0, "scroll collection");
                    var clock = Stopwatch.StartNew();
                    while (((IDictionary)Get(browser, "cache")).Count < Math.Min(6, shown.Count) && clock.ElapsedMilliseconds < 2000) Pump(30);
                    Check(((IDictionary)Get(browser, "cache")).Count >= 5, "decode visible art");
                    Layout(browser, w, 658); string prefix = (walls ? "wallpapers-" : "games-") + theme;
                    Snapshot(browser, prefix);
                    if (walls)
                    {
                        Press(browser, places[0] + " — " + WallpaperEngine.Description(catalog.Engine.Displays[1], 1));
                        Check(calls == 1 && target == 1, "one click reaches display 3 at ordinal 1");
                        Press(browser, places[0] + " — " + WallpaperEngine.Description(catalog.Engine.Displays[0], 0));
                        Check(calls == 2 && target == 0, "independent wallpaper buttons");
                    }
                    else
                    {
                        Press(browser, "Играть в Aerial"); Check(calls == 1 && target == -1, "launch once");
                        Press(browser, "По жанру"); Check(prefs.Order == 2, "genre order");
                        draw(w, 658); Press(browser, "По лаунчеру"); Check(prefs.Order == 1, "launcher order");
                        draw(w, 658); Press(browser, "По алфавиту"); Check(prefs.Order == 0, "title order");
                    }
                    draw(546, 368); Snapshot(browser, prefix + "-narrow", 1.25);
                    if (walls)
                    {
                        var second = Children<Button>(browser).First(b => AutomationProperties.GetName(b) == places[0] + " — " + WallpaperEngine.Description(catalog.Engine.Displays[1], 1));
                        var bounds = second.TransformToAncestor(browser).TransformBounds(new Rect(second.RenderSize));
                        Check(bounds.Bottom <= 368 && bounds.Width > 85, "screen buttons visible in compact view");
                    }
                    scroll.ScrollToEnd(); draw(546, 368); draw(546, 368);
                    Check(shown.Count > 0 && shown.Count < 25 && !shown.Contains(0), "recycle rows at the end");
                    if (walls)
                    {
                        var last = Children<Button>(browser).FirstOrDefault(b => AutomationProperties.GetName(b).StartsWith("Яркий пейзаж ") &&
                            AutomationProperties.GetName(b).EndsWith(WallpaperEngine.Description(catalog.Engine.Displays[1], 1)));
                        Check(last != null, "reused controls show current names");
                        ShelfEntry played = null; browser.Run = (entry, n) => { played = entry; target = n; };
                        last.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        Check(played != null && AutomationProperties.GetName(last).StartsWith(played.Title + " — ") && target == 1, "no stale target after scroll");
                    }
                    browser.Search.Text = walls ? "Алый рассвет" : "Aerial"; Pump(135); draw(546, 368);
                    Check(shown.Count == 1, "instant search");
                    browser.Search.Clear(); Pump(135); draw(546, 368);
                    Press(browser, "Только избранное"); draw(546, 368);
                    Check(shown.Count == 1 && prefs.StarsOnly, "favorites");
                }
                finally { browser.End(); }
                Check(((IDictionary)Get(browser, "cache")).Count == 0 && Get(browser, "worker") == null, "release previews");
            }
        }
        // Only original synthetic fixtures are rendered for published previews.
        static string FixtureArt(string folder, bool wide, string title, int i)
        {
            var file = Path.Combine(folder, (wide ? "wide" : "cover") + i + ".png");
            int w = wide ? 560 : 320, h = wide ? 315 : 474;
            var v = new DrawingVisual();
            string[] skies = { "#401032", "#151E5D", "#393557", "#180E3E", "#123739", "#363458", "#2B264A", "#36123F", "#3D1934", "#122957" };
            string[] light = { "#FF734D", "#79EDE0", "#FFBC67", "#F847AD", "#A0E68E", "#C1BBCD", "#FFAE91", "#B586F7", "#FFAF49", "#61CBF7" };
            var sky = (Color)ColorConverter.ConvertFromString(skies[i]); var sun = (Color)ColorConverter.ConvertFromString(light[i]);
            using (var dc = v.RenderOpen())
            {
                var rnd = new Random(720 + i);
                dc.DrawRectangle(new LinearGradientBrush(sky, sun, 90) { EndPoint = new Point(0.5, 0.73) }, null, new Rect(0, 0, w, h));
                for (int j = 0; j < 140; j++)
                {
                    double r = rnd.NextDouble() * 1.2;
                    dc.DrawEllipse(Theme.Frozen(140, 255, 255, 255), null, new Point(rnd.Next(w), rnd.Next((int)(h * 0.52))), r, r);
                }
                double radius = (wide ? 45 : 52) + 10 * (i % 4);
                var center = new Point(w * (i % 2 == 0 ? 0.65 : 0.35), h * (0.48 - (i % 3) * 0.06));
                dc.DrawEllipse(new LinearGradientBrush(Colors.Ivory, sun, 90), null, center, radius, radius);
                for (int layer = 0; layer < 5; layer++)
                {
                    var path = new StreamGeometry();
                    using (var p = path.Open())
                    {
                        p.BeginFigure(new Point(0, h), true, true);
                        for (int x = 0; x < w + 24; x += 24)
                        {
                            double y = h * (0.47 + layer * 0.095 + 0.12 * Math.Sin(0.017 * x + layer + i)) - rnd.Next(46);
                            p.LineTo(new Point(x, y), true, false);
                        }
                        p.LineTo(new Point(w, h), true, false);
                    }
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(62 + layer * 45), sky.R, sky.G, sky.B)), null, path);
                }
                if (!wide)
                {
                    var line = new FormattedText(title.ToUpperInvariant(), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Segoe UI"), i % 2 == 0 ? FontStyles.Italic : FontStyles.Normal,
                        i % 3 == 0 ? FontWeights.Black : FontWeights.Light, FontStretches.Normal),
                        Math.Min(55, 355.0 / title.Length), Brushes.White, 1);
                    dc.DrawText(line, new Point((w - line.Width) / 2, i % 2 == 0 ? h * 0.75 : h * 0.11));
                }
            }
            var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(b));
            using (var f = File.Create(file)) png.Save(f);
            return file;
        }
        static void ShelfLive()
        {
            // Local opt-in test. Do not log paths, game names, project titles or artwork.
            foreach (bool walls in new[] { false, true })
            {
                var time = Stopwatch.StartNew(); var c = new ShelfCatalog(() => false);
                if (walls) WallpaperEngine.Scan(c); else new GameLibrary(c).Scan(new string[0], new string[0]);
                Console.WriteLine("{0} scan: {1} ms, {2} entries, {3} watch roots", walls ? "wallpapers" : "games", time.ElapsedMilliseconds, c.Items.Count, c.Watch.Count);
                int art = 0, icons = 0, missing = 0;
                foreach (var item in c.Items)
                {
                    bool icon;
                    var image = ShelfArt.Read(item.Art, item.Icon, walls ? 450 : 280, out icon);
                    if (image == null) missing++; else if (icon) icons++; else art++;
                }
                Console.WriteLine("covers={0}, icons={1}, unavailable={2}, genres={3}", art, icons, missing, c.Items.Count(x => x.Genre != null));
                Check(c.Items.Select(i => i.Id).Distinct().Count() == c.Items.Count, "unique library ids");
                if (walls && c.Engine != null) Console.WriteLine("Screens: " + string.Join(", ", c.Engine.Displays.Select(WallpaperEngine.Description)));
            }
        }
    }
}
#endif
