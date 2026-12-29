// The shell knows only the three public entry points of the embedded module.
// Never load a plugin or a managed assembly from a wallpaper project.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace MacShell
{
    static class WallpaperAddon
    {
        static readonly Assembly Host = typeof(WallpaperAddon).Assembly;
        internal static bool Included { get { return Host.GetManifestResourceNames().Contains("MikuEngine.dll"); } }
        static readonly Lazy<Type> Entry = new Lazy<Type>(delegate {
            using (var stream = Host.GetManifestResourceStream("MikuEngine.dll"))
            using (var bytes = new MemoryStream())
            {
                stream.CopyTo(bytes);
                return Assembly.Load(bytes.ToArray()).GetType("MikuEngine.Wallpapers", true);
            }
        });
        static string Data { get { return Path.Combine(Log.Dir, "wallpapers"); } }
        static string Legacy { get { return Path.Combine(Log.Dir, "settings.json"); } }
        static object Call(string name, params object[] args)
        {
            return Entry.Value.GetMethod(name, BindingFlags.Public | BindingFlags.Static).Invoke(null, args);
        }

        static Process child;
        static EventWaitHandle stop;
        static int restarts;
        static string StopName(int id) { return @"Local\MikuEngine.Stop." + id; }
        internal static void Start()
        {
            if (!Included || child != null) return;
            try
            {
                // Take the one-time snapshot before a new shell overwrites legacy settings.
                if (!File.Exists(Path.Combine(Data, "library.json"))) Call("Initialize", Data, Legacy);
                int id;
                using (var me = Process.GetCurrentProcess()) id = me.Id;
                stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopName(id));
                child = Process.Start(new ProcessStartInfo(Host.Location, "--wallpaper-host " + id)
                    { UseShellExecute = false, CreateNoWindow = true });
                var dispatcher = Application.Current.Dispatcher;
                child.Exited += (sender, args) => {
                    if (!dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(new Action(delegate {
                        if (!ReferenceEquals(child, sender)) return;
                        Stop();
                        if (restarts++ < 2) Start();
                        else try {
                            File.WriteAllText(Path.Combine(Data, "status.txt"), "Движок обоев остановился. Перезапустите MikuShell или откройте Miku Wallpapers.");
                        } catch (Exception error) { Log.Error("wallpaper status", error); }
                    }));
                };
                child.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Log.Error("wallpaper start", ex); Stop(); }
        }
        internal static void Stop()
        {
            try { stop?.Set(); child?.WaitForExit(2400); }
            catch (Exception ex) { Log.Error("wallpaper stop", ex); }
            finally { stop?.Dispose(); stop = null; child?.Dispose(); child = null; }
        }
        internal static int Run(string parent)
        {
            int id;
            if (!Included || !int.TryParse(parent, out id) || id <= 0) return 2;
            try
            {
                using (var owner = Process.GetProcessById(id))
                using (var leave = EventWaitHandle.OpenExisting(StopName(id)))
                {
                    if (!string.Equals(owner.MainModule.FileName, Host.Location, StringComparison.OrdinalIgnoreCase)) return 2;
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    Action close = () => { if (!app.Dispatcher.HasShutdownStarted) app.Dispatcher.BeginInvoke(new Action(app.Shutdown)); };
                    owner.EnableRaisingEvents = true;
                    owner.Exited += delegate { close(); };
                    var wait = ThreadPool.RegisterWaitForSingleObject(leave, delegate { close(); }, null, -1, true);
                    try
                    {
                        if (owner.HasExited || leave.WaitOne(0)) return 0;
                        using (var engine = (IDisposable)Call("Start", Data)) app.Run();
                    }
                    finally { wait.Unregister(null); }
                    return 0;
                }
            }
            catch (Exception ex) { Log.Error("wallpaper host", ex); return 1; }
        }
        internal static FrameworkElement View()
        {
            try
            {
                Call("Initialize", Data, Legacy);
                return (FrameworkElement)Call("Gallery", Data, Theme.Light);
            }
            catch (Exception ex)
            {
                Log.Error("wallpaper gallery", ex);
                return new TextBlock { Text = "Модуль обоев не загрузился. Остальные настройки доступны.", Foreground = Theme.ErrorText };
            }
        }
    }

    public partial class SettingsWindow
    {
        internal const int GalleryTab = FeedbackTab + 1, CompanionTab = GalleryTab + 1;
        void BuildGallery() { page.Children.Add(WallpaperAddon.View()); }
    }
}
