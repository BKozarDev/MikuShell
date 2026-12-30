#if CURRENT
// One program started several times, each copy with a window of its own: the Dock has to know all of them. On a desktop of its own.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace MacShell
{
    static partial class Perf
    {
        static void Peeks(DockModule d, List<DockWin> l)
        {
            var item = ((IEnumerable)Get(d, "apps")).Cast<object>().Single(); var on = (HashSet<string>)typeof(Features).GetField("active", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null); bool had = on.Contains("peek"); on.Add("peek");
            try
            {
                IntPtr low = l[1].Handle; Native.ShowWindow(low, Native.SW_MINIMIZE); ToastPump(300);
                Set(d, "visible", true); Set(d, "over", true); Set(d, "hovered", item); Action click = () => typeof(DockModule).GetMethod("Click", Fields).Invoke(d, new[] { item }); click(); var peek = (DockPeek)Get(d, "tiles"); Check(peek != null && peek.IsOpen && peek.Count == l.Count, "a click does not show the windows"); ToastPump(300);
                Console.WriteLine("  {0} pictures, {1} live", peek.Count, peek.Live); Snapshot(peek.View, "peek"); click(); Check(!peek.IsOpen, "the second click does not close them"); click(); Check(peek.IsOpen, "no third time");
                var tiles = ((Canvas)((Border)peek.View).Child).Children.Cast<Border>().ToList(); Check(tiles.All(t => t.ActualWidth > 100 && Canvas.GetLeft(t) >= 0 && Canvas.GetLeft(t) + t.ActualWidth <= peek.View.ActualWidth), "a tile outside");
                var wins = (List<DockWin>)Get(item, "Wins"); int n = wins.FindIndex(x => x.Handle == low); ((System.Windows.Threading.DispatcherTimer)Get(d, "tilesTimer")).Stop(); WindowPlaces(peek, tiles, wins); ((System.Windows.Threading.DispatcherTimer)Get(d, "tilesTimer")).Start();
                tiles[n].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent }); var w = Stopwatch.StartNew(); while (w.ElapsedMilliseconds < 3000 && Native.IsIconic(low)) ToastPump(50); Check(!Native.IsIconic(low) && !peek.IsOpen, "the picture does not bring its window");
                click(); ToastPump(600); Check(peek.IsOpen, "closed by itself");
                peek.Update(l.Take(2).ToList(), null); Check(peek.Count == 2, "a closed window stays"); peek.Close(); Console.WriteLine("  a click opens, chooses and closes");
            }
            finally { if (!had) on.Remove("peek"); }
        }
        // Peek: the window at its place on the monitor, nothing else changes.
        static void WindowPlaces(DockPeek peek, List<Border> tiles, List<DockWin> wins)
        {
            Func<string> order = () => { var s = new System.Text.StringBuilder(); Native.EnumWindows(delegate (IntPtr h, IntPtr p) { if (wins.Any(x => x.Handle == h)) s.Append(h + " "); return true; }, IntPtr.Zero); return s.ToString(); };
            RECT at; Native.GetWindowRect(peek.Surface, out at); string before = order(); IntPtr front = Native.GetForegroundWindow();
            for (int n = 0; n < tiles.Count; n++)
            {
                var p = new POINT { X = at.Left + (int)(Canvas.GetLeft(tiles[n]) + 30), Y = at.Top + (int)(Canvas.GetTop(tiles[n]) + 60) }; peek.Look(p); if (n == 0) { ToastPump(150); peek.Look(p); Check(peek.Peek.Target == IntPtr.Zero, "peek without waiting"); ToastPump(300); peek.Look(p); }
                ToastPump(250); IntPtr h = wins[n].Handle; Check(peek.Peek.Target == h && peek.Peek.Shown == 1, "no peek"); RECT r = peek.Peek.At, real; bool small = Native.IsIconic(h);
                if (!small) { MissionNative.DwmGetWindowAttribute(h, 9, out real, 16); Check(Math.Abs(r.Left - real.Left) <= 8 && Math.Abs(r.Top - real.Top) <= 2, "peek at another place"); }
                else { Native.ShowWindow(h, 4); ToastPump(300); MissionNative.DwmGetWindowAttribute(h, 9, out real, 16); Native.ShowWindow(h, Native.SW_MINIMIZE); ToastPump(300); Check(Math.Abs(r.Left - real.Left) <= 8 && Math.Abs(r.Top - real.Top) <= 2 && r.Right - r.Left > 200, "peek of a minimised window: " + r.Left + "," + r.Top + " instead of " + real.Left + "," + real.Top); before = order(); }
            }
            Check(order() == before && Native.GetForegroundWindow() == front, "peek changes the windows"); Check((Native.GetWindowLongPtr(peek.Peek.Handle, Native.GWL_EXSTYLE).ToInt64() & 0x08000028) == 0x08000028, "peek takes clicks");
            peek.Look(new POINT { X = -30000 }); ToastPump(300); Check(peek.Peek.Target == IntPtr.Zero && !Native.IsWindowVisible(peek.Peek.Handle), "peek stays"); Console.WriteLine("  peek at {0} windows, one of them minimised", tiles.Count);
        }
        // A dragged icon lands in the slot under the cursor, whatever other buttons stand before the programs.
        static void Drags()
        {
            var on = (HashSet<string>)typeof(Features).GetField("active", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null); var ids = new[] { "mission", "games", "wallpapers" }; var had = ids.Where(on.Contains).ToList();
            try
            {
                for (int mask = 0; mask < 8; mask++)
                {
                    for (int n = 0; n < 3; n++) if ((mask >> n & 1) != 0) on.Add(ids[n]); else on.Remove(ids[n]);
                    var d = new DockModule(); Set(d, "mon", new MonitorInfo { Scale = 1 }); var apps = (IList)Get(d, "apps");
                    for (int n = 0; n < 6; n++) apps.Add(typeof(DockModule).GetMethod("NewItem", Fields).Invoke(d, new object[] { new DockPin { Name = "P" + n } }));
                    typeof(DockModule).GetMethod("Relayout", Fields).Invoke(d, null); var spots = apps.Cast<object>().Select(a => (double)Get(a, "Target")).ToList(); var me = apps[1]; Set(d, "pressed", me);
                    foreach (int to in new[] { 2, 5, 0, 3, 1 }) foreach (double part in new[] { 2.0, 30, 58 })
                    {
                        typeof(DockModule).GetMethod("DragTo", Fields).Invoke(d, new object[] { spots[to] + part }); Check(apps.IndexOf(me) == to, "dragged to " + to + ", landed at " + apps.IndexOf(me) + ", buttons " + mask);
                    }
                }
                Kept(); Console.WriteLine("  a dragged icon lands under the cursor");
            }
            finally { foreach (var i in ids) if (had.Contains(i)) on.Add(i); else on.Remove(i); }
        }
        // The line between the programs that stay and those that are only open.
        static void Kept()
        {
            var d = new DockModule(); Set(d, "mon", new MonitorInfo { Scale = 1 }); var apps = (IList)Get(d, "apps"); var cells = (IList)Get(d, "cells"); object mid = Get(d, "mid"); Action lay = () => typeof(DockModule).GetMethod("Relayout", Fields).Invoke(d, null);
            for (int n = 0; n < 5; n++) { object i = typeof(DockModule).GetMethod("NewItem", Fields).Invoke(d, new object[] { new DockPin { Name = "P" + n, Target = @"C:\x\p" + n + ".exe" } }); if (n > 2) Set(i, "Pin", null); apps.Add(i); }
            lay(); Check(cells.IndexOf(mid) == cells.IndexOf(apps[3]) - 1, "no line between the two kinds"); Func<object, double> at = i => (double)Get(i, "Target"); double line = at(mid); Check(at(apps[3]) - line == 17 && line - at(apps[2]) == 60, "place of the line");
            Action<object> take = i => { Set(d, "pressed", i); Set(d, "dragging", true); Set(d, "pulled", false); lay(); }; Action<double> to = x => typeof(DockModule).GetMethod("DragTo", Fields).Invoke(d, new object[] { x }); Func<bool> pulled = () => (bool)Get(d, "pulled");
            var me = apps[4]; take(me); to(line + 30); Check(apps.IndexOf(me) == 3 && !pulled(), "first of the open ones"); to(line + 2); Check(apps.IndexOf(me) == 3 && pulled() && at(mid) == line + 60, "last of those that stay"); to(line + 40); Check(pulled(), "the line trembles"); to(line + 75); Check(!pulled() && apps.IndexOf(me) == 3 && at(mid) == line, "back again");
            to(at(apps[0]) + 5); Check(pulled() && apps.IndexOf(me) == 0, "first of all"); typeof(DockModule).GetMethod("SetPin", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new[] { me }); Set(d, "dragging", false); lay(); Check(cells.IndexOf(mid) == cells.IndexOf(apps[4]) - 1, "kept now");
            var pin = apps[1]; take(pin); to(at(apps[4]) + 40); Check(apps.IndexOf(pin) == 3 && !pulled(), "a program that stays went over the line"); Set(d, "dragging", false); foreach (object i in apps) Set(i, "Pin", new DockPin { Name = "x" }); lay(); Check(!cells.Contains(mid), "a line with nothing behind it");

            string dir = Path.Combine(Path.GetTempPath(), "MacShellPin" + Process.GetCurrentProcess().Id); Directory.CreateDirectory(dir);
            try
            {
                string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe"), text = Path.Combine(dir, "a.txt"); File.WriteAllText(text, "x"); File.WriteAllBytes(dir + "\\Мой cmd.lnk", StoredLink(cmd, "/k rem", "t")); File.WriteAllBytes(dir + "\\Текст.lnk", StoredLink(text, "", "t")); File.WriteAllBytes(dir + "\\bad.lnk", new byte[50]);
                Check(DockModule.Pinnable(cmd) && DockModule.Pinnable(dir + "\\Мой cmd.lnk") && !DockModule.Pinnable(dir + "\\Текст.lnk") && !DockModule.Pinnable(text) && !DockModule.Pinnable(dir + "\\bad.lnk"), "what can stay in the Dock");
                var p = DockPins.FromFile(dir + "\\Мой cmd.lnk"); Check(p.Name == "Мой cmd" && string.Equals(p.Target, cmd, StringComparison.OrdinalIgnoreCase) && p.Args == "/k rem" && File.Exists(p.LaunchPath), "a shortcut"); var second = DockPins.FromFile(dir + "\\Мой cmd.lnk"); Check(second.Launch != p.Launch, "the file of another pin was replaced"); File.Delete(p.LaunchPath); File.Delete(second.LaunchPath);
                Check(DockPins.FromFile(cmd).Target == cmd && DockPins.FromFile(text) == null, "a program");
            }
            finally { Directory.Delete(dir, true); }
            using (var hung = Process.Start(new ProcessStartInfo("cmd.exe", "/c pause") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true })) { Check(DockModule.End(new[] { (uint)hung.Id }) && hung.WaitForExit(1000), "a program was not ended"); Check(DockModule.End(new[] { (uint)hung.Id }), "ended twice"); }
        }
        static void News()
        {
            string file = Path.Combine(Log.Dir, "start-new.txt"); File.Delete(file); Action again = () => typeof(StartNew).GetField("known", Hidden).SetValue(null, null); var all = AppIndex.All;
            Func<string, string, AppEntry> app = (id, name) => new AppEntry { Id = id, Name = name, Target = @"C:\" + id + ".exe" }; var l = new List<AppEntry> { app("a", "Альфа"), app("b", "Бета") };
            try
            {
                again(); StartNew.Update(l); Check(StartNew.Count == 0 && l.All(a => !a.New), "the first time everything is new"); l.Add(app("c", "Гамма")); l.Add(app("b2", "Бета")); StartNew.Update(l); Check(StartNew.Count == 1 && l[2].New && !l[3].New, "a new program");
                again(); foreach (var a in l) a.New = false; StartNew.Update(l); Check(l[2].New && StartNew.Count == 1, "forgotten after a restart"); AppIndex.All = l; int told = 0; Action hear = () => told++; StartNew.Changed += hear; StartNew.Ran(@"C:\other.exe", null); Check(told == 0, "another program"); StartNew.Ran(@"C:\C.exe", null); Check(told == 1 && !l[2].New && StartNew.Count == 0, "still new after its start"); StartNew.Changed -= hear;
                again(); StartNew.Update(l); Check(StartNew.Count == 0, "new again"); File.WriteAllText(file, "damaged"); File.Delete(file + ".bak"); again(); StartNew.Update(l); Check(StartNew.Count == 0, "damaged list");
            }
            finally { AppIndex.All = all; again(); File.Delete(file); File.Delete(file + ".bak"); }
            string dir = Path.Combine(Path.GetTempPath(), "MacShellRecent" + Process.GetCurrentProcess().Id); Directory.CreateDirectory(dir + "\\sub");
            try
            {
                for (int n = 0; n < 4; n++) { string f = dir + "\\sub\\файл " + n + ".txt"; if (n != 2) File.WriteAllText(f, "x"); File.WriteAllBytes(dir + "\\" + n + ".lnk", StoredLink(f, "", "t")); File.SetLastWriteTimeUtc(dir + "\\" + n + ".lnk", DateTime.UtcNow.AddMinutes(n)); }
                File.WriteAllBytes(dir + "\\d.lnk", StoredLink(dir, "", "t")); File.WriteAllBytes(dir + "\\e.lnk", new byte[30]); var r = StartRecent.Find(dir, 24); Check(r.Select(a => a.Name).SequenceEqual(new[] { "файл 3.txt", "файл 1.txt", "файл 0.txt" }), "files opened last: " + r.Count); Check(StartRecent.Find(dir, 1).Count == 1 && StartRecent.Find(dir + "\\none", 5).Count == 0, "how many files");
            }
            finally { Directory.Delete(dir, true); }
        }
        // What Windows itself counts as empty.
        static void Bin()
        {
            string dir = Path.Combine(Path.GetTempPath(), "MacShellBin" + Process.GetCurrentProcess().Id); Check(!DockShell.HasFiles(dir), "no folder"); Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(dir + "\\desktop.ini", "x"); File.WriteAllText(dir + "\\$IOLD001.txt", "x"); File.WriteAllText(dir + "\\.other", "x"); Check(!DockShell.HasFiles(dir), "a record without its file"); File.WriteAllText(dir + "\\$IABCDEF.txt", "x"); File.WriteAllText(dir + "\\$RABCDEF.txt", "x"); Check(DockShell.HasFiles(dir), "a deleted file");
                File.Delete(dir + "\\$RABCDEF.txt"); Check(!DockShell.HasFiles(dir), "still full"); File.WriteAllText(dir + "\\$IFOLDER", "x"); Directory.CreateDirectory(dir + "\\$RFOLDER"); Check(DockShell.HasFiles(dir), "a deleted folder");
            }
            finally { Directory.Delete(dir, true); }
        }
        // Synthetic window owners only. Do not terminate anything to check the scope of the command.
        static void ForceChecks()
        {
            var a = new IntPtr(1); var b = new IntPtr(2); var c = new IntPtr(3);
            var owners = new Dictionary<IntPtr, uint> { { a, 101 }, { b, 102 }, { c, 101 } };
            Func<IntPtr[], IntPtr[], IntPtr[], DockModule.ForcePlan> plan = (selected, all, hung) =>
                new DockModule.ForcePlan(selected, all, h => owners[h], h => hung.Contains(h), false);
            var one = new[] { a }; var both = new[] { a, b }; var same = new[] { a, c };
            var p = plan(one, both, one);
            Check(!p.Confirm && p.Pids.Single() == 101 && p.Windows.Count == 1, "one hung window");
            p = plan(both, both, one);
            Check(p.Confirm && p.Pids.Single() == 101 && p.Windows.Count == 1, "a responsive process under the same icon would be ended");
            p = plan(both, both, both);
            Check(p.Confirm && p.Pids.Count == 2 && p.Windows.Count == 2, "two hung processes without a warning");
            p = plan(same, same, one);
            Check(p.Confirm && p.Pids.Single() == 101 && p.Windows.Count == 2, "a second window of the same process under the same icon");
            p = plan(one, new[] { a, b, c }, one);
            Check(p.Confirm && p.Pids.Single() == 101 && p.Windows.Count == 2 && p.Windows.ContainsKey(c), "a shared process under two icons");
            Check(plan(both, both, new IntPtr[0]).Pids.Count == 0, "a window recovered while the menu was open");
            p = new DockModule.ForcePlan(both, both, h => owners[h], h => false, true);
            Check(p.Confirm && p.Pids.Count == 2, "Shift on responsive windows without a warning");
            owners[a] = 0;
            Check(plan(both, both, one).Pids.Count == 0, "unknown owner fell back to a healthy process");
        }
        static void Copies()
        {
            ForceChecks();
            Bin();
            News();
            Drags();
            string exe = Assembly.GetExecutingAssembly().Location; var made = new List<Process>(); DockWorker worker = null;
            var match = typeof(DockModule).GetMethod("Match", BindingFlags.Static | BindingFlags.NonPublic); Func<string, string, bool> pair = (pin, run) => (bool)match.Invoke(null, new object[] { new DockPin { Target = pin }, new DockWin { Exe = run } });
            Check(pair(@"C:\Blender\blender-launcher.exe", @"C:\Blender\blender.exe") && pair(@"C:\Blender\blender.exe", @"C:\Blender\blender.exe"), "a pinned starter does not know its program"); Check(!pair(@"C:\A\blender-launcher.exe", @"C:\B\blender.exe") && !pair(@"C:\A\other-launcher.exe", @"C:\A\blender.exe"), "a strange program under a pin");
            Func<DockPin, string, string, bool> own = (pin, id, args) => (bool)match.Invoke(null, new object[] { pin, new DockWin { Exe = pin.Target, Aumid = id, Args = args } }); var chrome = new DockPin { Target = @"C:\C\chrome.exe", Aumid = "Chrome" }; var second = new DockPin { Target = chrome.Target, Args = "--profile-directory=\"Profile 2\"" };
            Check(own(chrome, "Chrome", null) && !own(chrome, "Chrome.UserData.Profile2", second.Args) && own(second, "Chrome.UserData.Profile2", second.Args) && !own(second, "Chrome.UserData.Profile3", "--profile-directory=\"Profile 3\""), "profiles of a browser"); Check(new DockWin { Exe = chrome.Target, Aumid = "Chrome.UserData.Profile2" }.Key != new DockWin { Exe = chrome.Target, Aumid = "Chrome" }.Key, "profiles share an icon");
            Check(!own(second, "Chrome", null) && !own(second, null, null), "a profile shortcut took the main window");
            Check(own(second, "Chrome.UserData.Profile2", "\"--profile-directory=Profile 2\" --new-window"), "a quoted profile switch");
            second.Aumid = "Chrome.UserData.Profile2";
            Check(!own(second, "Chrome", null) && !own(second, "Chrome.UserData.Profile3", second.Args), "a profile pin took another profile");
            Check(own(second, second.Aumid, null), "an exact profile ID without a relaunch command");
            Check(own(new DockPin { Target = chrome.Target, Args = "--profile-directory=Default" }, "Chrome", null), "the default profile lost the main window");
            try
            {
                var names = new[] { "one.blend", "two.blend", "three.blend", "three.blend" }; // two copies even with the same file
                foreach (var n in names) made.Add(Process.Start(new ProcessStartInfo(exe, "copies-host " + n) { UseShellExecute = false, RedirectStandardInput = true }));
                List<DockWin> l = null; var w = Stopwatch.StartNew(); while (w.ElapsedMilliseconds < 15000 && (l = DockShell.Scan().Where(x => x.Title.EndsWith(".blend")).ToList()).Count < names.Length) ToastPump(100);
                Check(l.Count == names.Length && l.Select(x => x.Handle).Distinct().Count() == names.Length, "windows found: " + l.Count);
                var d = new DockModule(); worker = new DockWorker(); Set(d, "worker", worker); Set(d, "mon", MonitorInfo.All()[0]);
                Set(d, "ui", System.Windows.Threading.Dispatcher.CurrentDispatcher); Set(d, "iconPx", 52);
                typeof(DockModule).GetMethod("Apply", Fields).Invoke(d, new object[] { l });
                var apps = ((IEnumerable)Get(d, "apps")).Cast<object>().ToList(); Check(apps.Count == 1, "icons: " + apps.Count); var wins = (List<DockWin>)Get(apps[0], "Wins"); Check(wins.Count == names.Length, "windows of the icon: " + wins.Count);
                IntPtr low = wins[2].Handle; Native.ShowWindow(low, Native.SW_MINIMIZE); ToastPump(400); Check(Native.IsIconic(low), "not minimised");
                typeof(DockModule).GetMethod("OpenMenu", Fields).Invoke(d, new object[] { apps[0], true }); var menu = Get(d, "menu"); Check(menu != null, "no list");
                var list = (StackPanel)((ScrollViewer)((Border)((Window)Get(menu, "w")).Content).Child).Content; Check(list.Children.Count == names.Length, "rows: " + list.Children.Count); Snapshot((FrameworkElement)((Window)Get(menu, "w")).Content, "copies-list");
                ((Border)list.Children[2]).RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent }); w.Restart(); while (w.ElapsedMilliseconds < 3000 && Native.IsIconic(low)) ToastPump(50);
                Check(!Native.IsIconic(low) && Get(d, "menu") == null, "the chosen window did not come"); Console.WriteLine("  {0} copies, one icon, all in the list", names.Length);
                // Pictures of the windows, also of the minimised one.
                Peeks(d, l);
                // An icon for each window.
                var on = (HashSet<string>)typeof(Features).GetField("active", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null); bool had = on.Contains("dockEach"); on.Add("dockEach");
                try
                {
                    var apply = typeof(DockModule).GetMethod("Apply", Fields); Func<List<object>> items = () => ((IEnumerable)Get(d, "apps")).Cast<object>().ToList(); Func<object, DockWin> only = i => ((List<DockWin>)Get(i, "Wins")).Single();
                    var strange = new DockWin { Handle = new IntPtr(1), Title = "Other", Name = "Other", Exe = @"C:\\Other\\other.exe" }; var some = l.Take(2).Concat(new[] { strange }).Concat(l.Skip(2)).ToList();
                    apply.Invoke(d, new object[] { some }); var row = items(); Check(row.Count == 5 && row.Take(4).All(i => only(i).Exe != strange.Exe) && only(row[4]) == strange, "copies are not side by side"); Check((string)Get(row[1], "Tip") == only(row[1]).Title, "no title above the icon");
                    var places = row.Select(i => only(i).Handle).ToList(); some.Reverse(); apply.Invoke(d, new object[] { some }); Check(items().Select(i => only(i).Handle).SequenceEqual(places) && items().SequenceEqual(row), "icons change places");
                    some.RemoveAll(x => x.Handle == places[0]); apply.Invoke(d, new object[] { some }); Check(items().Select(i => only(i).Handle).SequenceEqual(places.Skip(1)), "the first window closed");
                    typeof(DockModule).GetMethod("SetPin", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new[] { items()[3] }); typeof(DockModule).GetMethod("Normalize", Fields).Invoke(d, null); Check(only(items()[0]) != null && only(items()[0]).Exe == strange.Exe && items().Count == 4, "a pin tears the windows apart");
                    on.Remove("dockEach"); apply.Invoke(d, new object[] { some }); Check(items().Count == 2 && ((List<DockWin>)Get(items()[1], "Wins")).Count == 3, "not one icon again"); Console.WriteLine("  an icon for each window and back");
                }
                finally { if (had) on.Add("dockEach"); else on.Remove("dockEach"); }
            }
            finally { if (worker != null) worker.Stop(); foreach (var p in made) { p.StandardInput.Close(); if (!p.WaitForExit(3000)) p.Kill(); } }
        }
    }
}
#endif
