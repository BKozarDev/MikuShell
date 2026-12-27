#if CURRENT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacShell
{
    static partial class Perf
    {
        static void LauncherGeometry()
        {
            foreach (bool pad in new[] { false, true })
                foreach (bool start in new[] { false, true })
                {
                    var config = new Config();
                    var parse = typeof(Config).GetMethod("Parse", BindingFlags.Instance | BindingFlags.NonPublic);
                    var json = "{\"start\":" + (start ? "true" : "false") + ",\"pad\":" + (pad ? "true" : "false") + "}";
                    Check((bool)parse.Invoke(config, new object[] { json }), "legacy launch preferences");
                    Check(config.Wanted("start") == (pad || start) && config.Wanted("startFull") == pad, "legacy mode lost");
                    config.Set("start", false);
                    Check(!config.Wanted("startFull"), "view activated without menu");
                }
            var previous = StartPins.List;
            try
            {
                StartPins.List = new List<StartPin> { new StartPin { Id = "a" }, new StartPin { Id = "b" }, new StartPin { Id = "c" } };
                var saved = StartPins.List;
                StartWindow.Move("a", saved[0], saved[1], null, null, false, false);
                Check(saved.Count == 2 && saved[0].Items.SequenceEqual(new[] { "b", "a" }), "create pinned folder");
                StartWindow.Move("a", saved[0], null, saved[0], "b", false, false);
                Check(saved[0].Items.SequenceEqual(new[] { "a", "b" }), "reorder a folder");
                StartWindow.Move("c", saved[1], saved[0], null, null, false, false);
                Check(saved.Count == 1 && saved[0].Items.Count == 3, "append to a folder");
                saved[0].Folder = "Папка с пробелами";
                string data = StartPins.Write(saved);
                Check(StartPins.Write(StartPins.Parse(data)) == data, "pin serialization");
                StartWindow.Move("b", saved[0], null, null, null, true, true);
                StartWindow.Move("a", saved[0], null, null, null, true, true);
                Check(saved.Select(i => i.Id).SequenceEqual(new[] { "c", "a", "b" }), "unpack a folder");
                StartWindow.Move("b", saved[2], null, saved[0], "c", false, false);
                Check(saved.Select(i => i.Id).SequenceEqual(new[] { "b", "c", "a" }), "move pin by its edge");
            }
            finally { StartPins.List = previous; }

            foreach (bool full in new[] { false, true })
                foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2, 2.5 })
                    foreach (var size in new[] { new Size(800, 600), new Size(1280, 720), new Size(1080, 1920),
                        new Size(1920, 1080), new Size(2560, 1440), new Size(3440, 1440), new Size(3840, 2160) })
                    {
                        var b = new RECT { Left = -(int)size.Width, Right = 0, Top = -420, Bottom = (int)size.Height - 420 };
                        var area = b; area.Top += (int)(30 * scale); area.Bottom -= (int)(90 * scale);
                        var mon = new MonitorInfo { Scale = scale, Bounds = b, Work = area };
                        var l = StartWindow.Arrange(mon, full, (int)(84 * scale));
                        Check(l.Search.Y >= 0 && l.Search.Y + l.Search.Height < l.Tabs.Y &&
                            l.Tabs.Y + l.Tabs.Height <= l.Grid.Y && l.Grid.Y + l.Grid.Height < l.DotsY &&
                            l.DotsY < l.Footer.Y && l.Footer.Y + l.Footer.Height <= l.Height, "launcher vertical order " + size + " " + scale);
                        Check(l.Compact != full && l.Grid.X >= 0 && l.Grid.Width + l.Grid.X <= l.Width && l.Icon > 0 && l.PerPage >= 2, "launcher overflow");
                        if (full) Check(l.Monitor.Bounds.Equals(b), "full screen offset");
                        else Check(l.Monitor.Bounds.Bottom <= mon.Inner.Bottom && l.Monitor.Bounds.Top >= mon.Inner.Top &&
                            l.Monitor.Bounds.Left >= mon.Inner.Left && l.Monitor.Bounds.Right <= mon.Inner.Right, "panel clips");
                        for (int slot = 0; slot < l.PerPage; slot++)
                        {
                            var r = l.IconAt(slot);
                            var mid = new Point(l.Grid.X + r.X + r.Width / 2, l.Grid.Y + r.Y + r.Height / 2);
                            Check(l.Hit(mid, l.Width, 2 * l.PerPage) == slot + l.PerPage, "launcher page hit");
                        }
                    }
        }
        // Only common program names from this explicit list can appear in a preview.
        // Fetch their regular icons through the shell, using exactly the Dock loader.
        static void SampleIcons(List<AppEntry> apps)
        {
            var names = new[] { "Проводник", "Калькулятор", "Блокнот", "Фотографии", "Google Chrome", "Telegram", "Discord",
                "Microsoft Edge", "Камера", "Microsoft Store", "Paint", "Часы", "Параметры", "Ножницы", "Командная строка",
                "Карты", "Терминал", "Word", "Spotify", "Excel", "Outlook", "Яндекс Музыка", "PowerPoint",
                "OneDrive", "Быстрая помощь", "Диспетчер задач", "Терминал Windows", "Центр отзывов", "Редактор реестра",
                "Панель управления", "Календарь", "Visual Studio Code", "Кино и ТВ", "Steam", "Кодекс", "Codex", "Xbox",
                "7-Zip File Manager", "OBS Studio", "Firefox", "VLC media player", "Microsoft Teams", "Безопасность Windows",
                "Погода", "Набросок на фрагменте экрана", "Запись звука", "Медиаплеер", "Музыка Groove",
                "Звукозапись", "Яндекс", "OneNote", "Git Bash", "Figma", "GitHub Desktop", "Быстрые заметки",
                "Центр управления графикой Intel", "Windows PowerShell", "PowerShell 7 (x64)", "Google Диск", "GeForce Experience",
                "Zoom Workplace", "Notion", "Audacity", "Microsoft Clipchamp", "AIMP", "Дефрагментация и оптимизация дисков" };
            var installed = AppIndex.Folder();
            int at = 0;
            foreach (var title in names)
            {
                var app = installed.FirstOrDefault(entry => string.Equals(entry.Name, title, StringComparison.OrdinalIgnoreCase) ||
                    (title == "Telegram" && entry.Name == "Telegram Desktop") || (title == "Проводник" && entry.Name == "Проводник Windows"));
                if (app == null && title != "Проводник" && title != "Калькулятор") continue;
                var candidates = app == null ? new List<string>() : new List<string> { app.Shell };
                if (app != null && app.IsFile) candidates.Add(app.Target);
                if (title == "Проводник") candidates.Add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
                if (title == "Калькулятор") candidates.Add(System.IO.Path.Combine(Environment.SystemDirectory, "calc.exe"));
                var pair = DockIcons.App(candidates, IntPtr.Zero, 48, 128);
                if (pair[1] == null) continue;
                var a = apps[at++]; a.Name = title; a.Target = null; a.Small = pair[0]; a.Big = pair[1]; AppText.Prepare(a);
                if (at == 42) break;
            }
            foreach (var spec in new[] { "notepad.exe|Блокнот", "mstsc.exe|Удалённый рабочий стол", "charmap.exe|Таблица символов", "magnify.exe|Экранная лупа",
                "osk.exe|Экранная клавиатура", "msinfo32.exe|Сведения о системе", "mspaint.exe|Paint", "cleanmgr.exe|Очистка диска", "narrator.exe|Экранный диктор",
                "mmc.exe|Консоль управления", "dfrgui.exe|Оптимизация дисков", "SnippingTool.exe|Ножницы", "mblctr.exe|Центр мобильности",
                "cttune.exe|Настройка ClearType", "sndvol.exe|Микшер громкости", "msconfig.exe|Конфигурация системы", "colorcpl.exe|Управление цветом",
                "isoburn.exe|Запись образов", "recoverydrive.exe|Диск восстановления", "verifier.exe|Проверка драйверов", "winver.exe|Windows" })
            {
                if (at >= 35) break;
                var pair = spec.Split('|'); var path = System.IO.Path.Combine(Environment.SystemDirectory, pair[0]);
                if (!System.IO.File.Exists(path) || apps.Take(at).Any(x => x.Name == pair[1])) continue;
                var icons = DockIcons.App(new List<string> { path }, IntPtr.Zero, 48, 128); if (icons[1] == null) continue;
                var item = apps[at++]; item.Name = pair[1]; item.Target = null; item.Small = icons[0]; item.Big = icons[1]; AppText.Prepare(item);
            }
            for (int i = at; i < apps.Count; ++i) { apps[i].Name = "Пример " + i; apps[i].Target = null; AppText.Prepare(apps[i]); }
            Console.WriteLine("Preview icons: {0}", at);
            Check(at >= 2 && apps[1].Name == "Калькулятор", "preview catalog");
        }
        static void LauncherPreferences()
        {
            Check(Log.Test && Config.Only == null, "preferences must be isolated");
            var saved = Config.Load();
            try
            {
                foreach (var full in new[] { false, true, false })
                {
                    Config.Edit(c => { c.Set("start", true); c.Set("startFull", full); });
                    var c2 = Config.Load();
                    Check(c2.Wanted("start") && c2.Wanted("startFull") == full, "view not restored from disk");
                    Check(c2.DockSize == saved.DockSize && c2.Colours == saved.Colours && c2.Corners.SequenceEqual(saved.Corners), "changed unrelated settings");
                }
                Config.Edit(c => { c.Set("startFull", true); c.Set("start", false); });
                var off = Config.Load();
                Check(!off.Wanted("start") && !off.Wanted("startFull") && off.On("startFull"), "disabled launcher lost its view");
                Config.Edit(c => c.Set("start", true));
                Check(Config.Load().Wanted("startFull"), "mode lost when enabling launcher");
            }
            finally { saved.Save(); }
        }
        static void LauncherChecks(bool gpu)
        {
            LauncherPreferences();
            var previous = AppIndex.All; var saved = StartPins.List; bool ready = AppIndex.Loaded;
            try
            {
                var apps = SampleApps().Take(74).ToList();
                var basic = new[] { "Проводник", "Калькулятор", "Блокнот", "Календарь", "Google Chrome", "Telegram", "Discord" };
                for (int i = 0; i < basic.Length; i++) { apps[i].Name = basic[i]; AppText.Prepare(apps[i]); }
                if (pictures) SampleIcons(apps);
                AppIndex.All = apps; AppIndex.Loaded = true;
                StartPins.List = new List<StartPin> { new StartPin { Folder = "Работа", Items = new List<string> { "0", "1", "2", "3" } } };
                StartPins.List.AddRange(apps.Skip(4).Take(14).Select(a => new StartPin { Id = a.Id }));
                foreach (bool full in new[] { false, true })
                foreach (var tone in new[] { "dark", "light" })
                {
                    Theme.Set(tone);
                    using (var w = new StartWindow(full, true, gpu))
                        w.CheckWindow(gpu, Check, Pump, (v, s) => Snapshot(v, s + "-" + tone));
                }
            }
            finally { AppIndex.All = previous; AppIndex.Loaded = ready; StartPins.List = saved; Theme.Set("dark"); }
        }
    }

    partial class StartWindow
    {
        internal void CheckWindow(bool gpu, Action<bool, string> check, Action<int> pump, Action<FrameworkElement,string> snapshot)
        {
            var b = new RECT { Left = -24000, Right = -22400, Top = -22000, Bottom = -21000 };
            var area = b; area.Top += 38; area.Bottom -= 88;
            var m = new MonitorInfo { Bounds = b, Work = area, Scale = 1 };
            var pre = Full ? "launchpad" : "compact";
            Setup(m); check(!IsOpen && (stage != null) == gpu, "prepare " + pre);
            OpenOn(m); pump(300);
            check(IsOpen && !hidden && panel.Opacity == 1 && (stage != null) == gpu, "reveal " + pre);
            check(panel.ActualHeight > 0 && Math.Abs(panel.ActualWidth - width) < 2, "input layer layout");
            check(tabs.IsVisible && plane.IsVisible && !results.IsVisible, "empty search");
            check(At(new Point(Place(cells[1]).X + 30, Place(cells[1]).Y + 15)) == cells[1], "click on app");
            if (!gpu) snapshot(panel, pre);
            Console.WriteLine("{0} {1}x{2}, {3}x{4}, open {5:0.0}ms, GPU {6}", pre, layout.Width, layout.Height, layout.Cols, layout.Rows, LastOpen, gpu);
            Turn(1, false); check(Position == layout.Width, "next page");
            Browse(Pins); pump(190); check(page == 0 && cells.Count == 15 && cells[0].App == null && displayed[0].Big != null, "pins");
            if (!gpu) snapshot(panel, pre + "-pins");
            Run(cells[0]); pump(210); check(inner.Count == 4 && cover.IsVisible, "folder");
            if (!gpu) snapshot(panel, pre + "-folder");
            var folderView = Reopen();
            Shut(); Browse(Frequent); check(cells.Count == 9, "frequent"); Browse(All);
            check(page == 1 && Position == layout.Width, "page memory");
            Type("кальк"); pump(40);
            check(filtered && !plane.IsVisible && !tabs.IsVisible && results.IsVisible && hits.Any(h => h.Key == "a:1"), "catalog search");
            if (!gpu) snapshot(panel, pre + "-search");
            var searchView = Reopen();
            Type("2+3"); pump(40); check(hits.Any(h => h.Key == "="), "calculator");
            Type(""); pump(30); check(!filtered && page == 1 && plane.IsVisible, "clear search");
            Turn(0, false);
            Close(true); OpenOn(m); pump(285);
            check(IsOpen && !closing && !hidden && !filtered && (stage != null) == gpu, "fast reopen");
            if (gpu) check(stage.Handles.All(Native.IsWindowVisible), "missing layer");
            Close(false); pump(50);
            check(!IsOpen && !win.IsVisible && (stage == null || !stage.Handles.Any(Native.IsWindowVisible)), "close");
            using (var resized = new StartWindow(!Full, true, gpu))
            {
                resized.OpenOn(m); searchView(resized); pump(250);
                check(resized.filtered && resized.box.Text == "кальк" && resized.Hits.Any(h => h.Key == "a:1"), "switch during search");
                resized.Close(false); resized.OpenOn(m); folderView(resized); pump(250);
                check(resized.section == Pins && resized.open != null && resized.inner.Count == 4 && resized.cover.IsVisible, "switch in a folder");
                resized.Close(false);
            }
            if (stage != null) stage.Cool();
            OpenOn(m); pump(260);
            check(plane.IsVisible && (stage != null) == gpu && !filtered && open == null, "reopen after memory release");
            if (gpu) check(stage.L != null && stage.Handles.All(Native.IsWindowVisible), "lost graphics surfaces");
            Close(false);
            if (gpu && Full && !Light)
            {
                var total = Stopwatch.StartNew();
                for (int i = 0; i < 20; i++)
                {
                    OpenOn(m); pump(50); Close(true);
                    check(!IsOpen, "rapid toggle");
                }
                pump(250);
                check(!closing && !win.IsVisible && !stage.Handles.Any(Native.IsWindowVisible), "unfinished animation after rapid toggles");
                Console.WriteLine("20 interrupted openings and closings in {0}ms", total.ElapsedMilliseconds);
            }
        }
    }
}
#endif
