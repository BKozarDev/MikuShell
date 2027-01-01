using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace MacShell
{
    // MacShell.exe                        run what settings.json says; if it runs already, open the settings window
    // MacShell.exe --autostart            the same, but never opens a window (sign-in, the watchdog)
    // MacShell.exe --settings             open the settings window, start the program first if needed
    // MacShell.exe --calendar             the same, at the address of the calendar
    // MacShell.exe --weather              the same, at the city for the weather
    // MacShell.exe --updates              open the Updates page in that same settings window
    // MacShell.exe --off                  ask, then quit and put the previous cursors back
    // MacShell.exe --only dock,bar,look   run some functions (names: Config.Ids), without settings.json, cursors and shortcuts
    // MacShell.exe --keep-taskbar         never touch the Windows taskbar (for tests)
    // MacShell.exe --quit                 ask the running copy to exit and restore the taskbar
    static class Program
    {
        static readonly string Name = "MacShell.Fallen" + (Log.Test ? "." + new System.IO.DirectoryInfo(Log.Dir).Name : "");

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--wallpaper-host") return WallpaperAddon.Run(args[1]);
            int companionResult;
            if (MikuCompanion.TryCommand(args, out companionResult)) return companionResult;
            if (args.Length == 1 && args[0] == "--companion")
            {
                Signal(".ShowCompanion");
                args[0] = "--settings";
            }
            if (args.Length > 0 && args[0] == "--apply-update") return UpdateInstaller.Worker(args);
            if (args.Length == 2 && args[0] == "--watchdog") return Watchdog(int.Parse(args[1]));
            bool given = args.Length > 0; string cmd = given ? args[0] : "";
            // Isolated update smoke tests can start the new binary and verify
            // its dispatcher without managing the real desktop.
            if (Log.Test && (cmd == "--updated" || cmd == "--update-failed")) { Config.Only = ""; Features.KeepTaskbar = true; }
            if (cmd == "--quit") { Leave(); return Taskbar.Lost ? 1 : 0; }
            if (cmd == "--off") return ShowWindow("Off", "Выключить MacShell", delegate { return new OffWindow(); });
            if (Startup.Installed && (!given || (cmd == "--autostart" && args.Length == 1)) && !Running() && UpdateInstaller.TryQueued()) return 0;
            if (cmd == "--settings" || cmd == "--updates" || cmd == "--calendar" || cmd == "--weather" || cmd == "--clock" || (!given && Running()))
            {
                if (!Running()) Process.Start(new ProcessStartInfo(typeof(Program).Assembly.Location, "--autostart --from-settings") { UseShellExecute = false });
                if (cmd == "--updates") Signal(".ShowUpdates"); if (cmd == "--calendar") Signal(".ShowCalendar"); if (cmd == "--weather") Signal(".ShowWeather"); if (cmd == "--clock") Signal(".ShowClock"); // for a window that is already open
                return ShowWindow("Settings", SettingsWindow.Name_, delegate
                {
                    var w = new SettingsWindow(delegate { Signal(".Changed"); });
                    if (cmd == "--updates") w.ShowUpdates(); if (cmd == "--calendar") w.ShowCalendar(); if (cmd == "--weather") w.ShowWeather(); if (cmd == "--clock") w.ShowClock();
                    Action<string, Action> on = delegate (string name, Action show)
                    {
                        var request = new EventWaitHandle(false, EventResetMode.AutoReset, Name + name);
                        var wait = ThreadPool.RegisterWaitForSingleObject(request, delegate { w.Dispatcher.BeginInvoke(new Action(delegate { if (w.IsVisible) show(); })); }, null, -1, false);
                        w.Closed += delegate { wait.Unregister(null); request.Dispose(); };
                    };
                    on(".ShowUpdates", w.ShowUpdates); on(".ShowCalendar", w.ShowCalendar); on(".ShowWeather", w.ShowWeather); on(".ShowClock", w.ShowClock); return w;
                });
            }
            bool created;
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Quit", out created))
            using (var changed = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Changed"))
            {
                if (!created) { Log.Write("already running"); return 0; }
                return Run(args, quit, changed);
            }
        }

        internal static void ConnectCompanion(SettingsWindow w)
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--companion") >= 0) w.Show(SettingsWindow.CompanionTab);
            var request = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".ShowCompanion");
            var wait = ThreadPool.RegisterWaitForSingleObject(request, delegate
            {
                w.Dispatcher.BeginInvoke(new Action(delegate { if (w.IsVisible) w.Show(SettingsWindow.CompanionTab); }));
            }, null, -1, false);
            w.Closed += delegate { wait.Unregister(null); request.Dispose(); };
        }

        // The settings and the question before switching off are windows of their own process; a second start shows the first window.
        static int ShowWindow(string kind, string title, Func<Window> make)
        {
            bool first;
            using (new Mutex(true, Name + "." + kind, out first))
            {
                if (!first)
                {
                    for (int i = 0; i < 20; i++) { IntPtr h = Native.FindWindow(null, title); if (h != IntPtr.Zero) { Shell.Activate(h); break; } Thread.Sleep(100); }
                    return 0;
                }
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.DispatcherUnhandledException += delegate (object s, DispatcherUnhandledExceptionEventArgs e) { Log.Error("window", e.Exception); e.Handled = true; };
                app.Startup += delegate
                {
                    try { var w = make(); app.MainWindow = w; w.Show(); w.Activate(); }
                    catch (Exception e) { Log.Error("window", e); MessageBox.Show("Окно не открылось: " + Log.Message(e), title); app.Shutdown(); }
                };
                app.Run(); return 0;
            }
        }
        static bool Signal(string name) { EventWaitHandle e; if (!EventWaitHandle.TryOpenExisting(Name + name, out e)) return false; using (e) e.Set(); return true; }
        // From the menus. The click gives us the right to bring a window to the front; pass it on.
        public static void Open(string arg)
        {
            try { using (var p = Process.Start(new ProcessStartInfo(typeof(Program).Assembly.Location, arg) { UseShellExecute = false })) if (p != null) DockNative.AllowSetForegroundWindow(p.Id); }
            catch (Exception e) { Log.Error("open", e); }
        }

        // Ends the running copy, if there is one, and makes sure the taskbar is back.
        public static void Leave()
        {
            try { System.IO.File.Delete(EndingFile); } catch { } // off means off, also after a cancelled shutdown
            EventWaitHandle quit; if (EventWaitHandle.TryOpenExisting(Name + ".Quit", out quit)) using (quit) QuitOther(quit);
            else Restore(10000);
        }

        // Waits until the running copy has gone, so a new start or an update can follow at once.
        static void QuitOther(EventWaitHandle quit)
        {
            string f = PidFile; int pid = 0; try { int.TryParse(System.IO.File.ReadAllText(f), out pid); } catch { }
            quit.Set();
            Process p = null; try { if (pid != 0) p = Process.GetProcessById(pid); } catch (ArgumentException) { }
            if (p != null && p.ProcessName == "MacShell" && !p.WaitForExit(9000)) { Log.Write("quit: the running copy hangs, ending it"); try { p.Kill(); p.WaitForExit(3000); } catch (Exception e) { Log.Error("quit", e); } }
            Restore(10000);
        }
        static string EndingFile { get { return System.IO.Path.Combine(Log.Dir, "session.ending"); } }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        static string PidFile { get { return System.IO.Path.Combine(Log.Dir, "macshell.pid"); } }

        // Updates may ask our own shell to exit cleanly. Never force a process
        // to exit, and leave a copy running from another folder alone.
        internal static bool StopForUpdate(string target, bool request)
        {
            if (!Running()) return true;
            int id;
            if (!request || !int.TryParse(Exchange.Read(PidFile), out id)) return false;
            try
            {
                using (var p = Process.GetProcessById(id))
                {
                    if (!string.Equals(p.MainModule.FileName, target, StringComparison.OrdinalIgnoreCase)) return false;
                    return Signal(".Quit") && p.WaitForExit(15000) && !Running();
                }
            }
            catch (ArgumentException) { return !Running(); }
        }

        static int Run(string[] args, EventWaitHandle quit, EventWaitHandle changed)
        {
            try { System.IO.File.WriteAllText(PidFile, Process.GetCurrentProcess().Id.ToString()); } catch (Exception e) { Log.Error("pid", e); }
            for (int i = 0; i < args.Length; i++) { if (args[i] == "--only" && i + 1 < args.Length) Config.Only = args[++i]; else if (args[i] == "--keep-taskbar") Features.KeepTaskbar = true; }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += delegate (object s, DispatcherUnhandledExceptionEventArgs e) { Log.Error("ui", e.Exception); e.Handled = true; };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { if (e.ExceptionObject is Exception x) Log.Error("FATAL", x); else Log.Write("FATAL"); };
            try { System.IO.File.Delete(EndingFile); } catch { }
            // WPF exits here even if the user then cancels the shutdown; the watchdog starts us again in that case.
            app.SessionEnding += delegate { ending = true; try { System.IO.File.WriteAllText(EndingFile, ""); } catch { } StopAll(); };
            ThreadPool.RegisterWaitForSingleObject(quit, delegate { app.Dispatcher.BeginInvoke(new Action(Quit)); }, null, -1, true);
            ThreadPool.RegisterWaitForSingleObject(changed, delegate { app.Dispatcher.BeginInvoke(new Action(Features.Apply)); }, null, -1, false);
            app.Startup += delegate
            {
                if (Config.Only == null || !Features.KeepTaskbar) Process.Start(new ProcessStartInfo(typeof(Program).Assembly.Location, "--watchdog " + Process.GetCurrentProcess().Id) { UseShellExecute = false });
                if (Config.Only == null) WallpaperAddon.Start();
                try { Startup.MenuEntry(); Startup.Update(); } catch (Exception e) { Log.Error("start menu", e); }
                if (DesktopIcons.Lost) DesktopIcons.Show(); // the last copy and its watchdog were both ended
                if (!Features.KeepTaskbar && Taskbar.Lost) Recover();
                if (Config.Only == null)
                    try { MikuCompanion.Start(); } catch (Exception e) { Log.Error("companion", e); }
                var modules = Features.ApplyAsync();
                // Nothing would show that the program runs, so a start by hand shows the settings.
                if (args.Length == 0) { var c = Config.Load(); if (!Array.Exists(Config.Ids, i => c.Wanted(i))) Open("--settings"); }
                Log.Write("started");
                UpdateService.Start();
                if (args.Length == 2 && (args[0] == "--updated" || args[0] == "--update-failed"))
                    ConfirmStartup(app, args, modules);
            };
            app.Run();
            return 0;
        }

        // The dispatcher can be idle while the Dock is still loading its icons.
        // Confirm a new version only after the first module pass has finished.
        static async void ConfirmStartup(Application app, string[] args, System.Threading.Tasks.Task<bool> modules)
        {
            if (!await modules && args[0] == "--updated") { if (!stopped) Quit(); return; }
            if (!stopped) await app.Dispatcher.InvokeAsync(() => UpdateInstaller.Started(args), DispatcherPriority.ApplicationIdle);
        }

        static bool stopped, ending;
        static void StopAll()
        {
            if (stopped) return; stopped = true;
            UpdateService.Stop();
            try { MikuCompanion.Stop(); } catch (Exception e) { Log.Error("companion stop", e); }
            WallpaperAddon.Stop();
            bool fit = !ending && (Features.Active("gaps") || Features.Active("stage")); Features.StopAll();
            if (fit) try { GapsModule.Finish(); } catch (Exception e) { Log.Error("stop", e); }
            try { Shell.Stop(); } catch (Exception e) { Log.Error("stop", e); }
            Log.Write("stopped");
        }
        // Modules call this from their "quit" menu item.
        public static void Quit() { try { StopAll(); } finally { Application.Current.Shutdown(); } }

        // Another copy is running and owns the taskbar now.
        static bool Running() { EventWaitHandle e; if (!EventWaitHandle.TryOpenExisting(Name + ".Quit", out e)) return false; e.Dispose(); return true; }

        // The old watchdog stands down on restart. Keep trying until Explorer returns or the new Dock takes over.
        static async void Recover()
        {
            while (!stopped && !Taskbar.Managed && Taskbar.Lost && !Taskbar.Restore(0)) await System.Threading.Tasks.Task.Delay(250);
        }
        // These processes have no dispatcher loop. Give both windows a chance on every pass.
        static void Restore(int wait, Func<bool> stop = null)
        {
            for (int t = 0; t <= wait && (DesktopIcons.Lost || Taskbar.Lost); t += 250)
            {
                if (stop != null && stop()) return;
                if (DesktopIcons.Lost) DesktopIcons.Show();
                if (Taskbar.Lost) Taskbar.Restore(0, stop);
                if (t < wait && (DesktopIcons.Lost || Taskbar.Lost)) Thread.Sleep(250);
            }
        }

        // Waits for the main process; if it died without restoring the taskbar, restores it.
        static int Watchdog(int pid)
        {
            try { using (var p = Process.GetProcessById(pid)) p.WaitForExit(); } catch (ArgumentException) { }
            if (Taskbar.Lost && !Running()) Log.Write("watchdog restores the taskbar");
            Restore(60000, Running);
            if (System.IO.File.Exists(EndingFile))
            {
                // A real shutdown ends this process too. Still here 10 s after SM_SHUTTINGDOWN went off: it was cancelled.
                for (int quiet = 0; quiet < 10; quiet = GetSystemMetrics(0x2000) == 0 ? quiet + 1 : 0) Thread.Sleep(1000);
                if (!System.IO.File.Exists(EndingFile) || Running()) return 0; // turned off, or started by hand meanwhile
                try { System.IO.File.Delete(EndingFile); } catch { }
                Log.Write("shutdown was cancelled, starting again");
                Process.Start(new ProcessStartInfo(typeof(Program).Assembly.Location, "--autostart") { UseShellExecute = false });
            }
            return 0;
        }
    }
}
