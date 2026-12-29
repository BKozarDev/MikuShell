#if CURRENT
// One program started several times, each copy with a window of its own: the Dock has to know all of them. On a desktop of its own.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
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
        static void Copies()
        {
            string exe = Assembly.GetExecutingAssembly().Location; var made = new List<Process>(); DockWorker worker = null;
            var match = typeof(DockModule).GetMethod("Match", BindingFlags.Static | BindingFlags.NonPublic); Func<string, string, bool> pair = (pin, run) => (bool)match.Invoke(null, new object[] { new DockPin { Target = pin }, new DockWin { Exe = run } });
            Check(pair(@"C:\Blender\blender-launcher.exe", @"C:\Blender\blender.exe") && pair(@"C:\Blender\blender.exe", @"C:\Blender\blender.exe"), "a pinned starter does not know its program"); Check(!pair(@"C:\A\blender-launcher.exe", @"C:\B\blender.exe") && !pair(@"C:\A\other-launcher.exe", @"C:\A\blender.exe"), "a strange program under a pin");
            try
            {
                var names = new[] { "one.blend", "two.blend", "three.blend", "three.blend" }; // two copies even with the same file
                foreach (var n in names) made.Add(Process.Start(new ProcessStartInfo(exe, "copies-host " + n) { UseShellExecute = false, RedirectStandardInput = true }));
                List<DockWin> l = null; var w = Stopwatch.StartNew(); while (w.ElapsedMilliseconds < 15000 && (l = DockShell.Scan().Where(x => x.Title.EndsWith(".blend")).ToList()).Count < names.Length) ToastPump(100);
                Check(l.Count == names.Length && l.Select(x => x.Handle).Distinct().Count() == names.Length, "windows found: " + l.Count);
                var d = new DockModule(); worker = new DockWorker(); Set(d, "worker", worker); Set(d, "mon", MonitorInfo.All()[0]); typeof(DockModule).GetMethod("Apply", Fields).Invoke(d, new object[] { l });
                var apps = ((IEnumerable)Get(d, "apps")).Cast<object>().ToList(); Check(apps.Count == 1, "icons: " + apps.Count); var wins = (List<DockWin>)Get(apps[0], "Wins"); Check(wins.Count == names.Length, "windows of the icon: " + wins.Count);
                IntPtr low = wins[2].Handle; Native.ShowWindow(low, Native.SW_MINIMIZE); ToastPump(400); Check(Native.IsIconic(low), "not minimised");
                typeof(DockModule).GetMethod("OpenMenu", Fields).Invoke(d, new object[] { apps[0], true }); var menu = Get(d, "menu"); Check(menu != null, "no list");
                var list = (StackPanel)((Border)((Window)Get(menu, "w")).Content).Child; Check(list.Children.Count == names.Length, "rows: " + list.Children.Count); Snapshot((FrameworkElement)((Window)Get(menu, "w")).Content, "copies-list");
                ((Border)list.Children[2]).RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent }); w.Restart(); while (w.ElapsedMilliseconds < 3000 && Native.IsIconic(low)) ToastPump(50);
                Check(!Native.IsIconic(low) && Get(d, "menu") == null, "the chosen window did not come"); Console.WriteLine("  {0} copies, one icon, all in the list", names.Length);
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
