using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace MikuEngine
{
    // Small host API. Call from a WPF dispatcher. The renderer and the gallery
    // can share a process or communicate solely through this profile.
    public static class Wallpapers
    {
        public static void Initialize(string directory, string previousSettings)
        {
            new Store(directory).Initialize(previousSettings);
        }
        public static FrameworkElement Gallery(string directory, bool light)
        {
            return new GalleryPage(new Store(directory),light);
        }
        public static IDisposable Start(string directory)
        {
            return new Playback(new Store(directory));
        }
    }

    internal sealed class Playback : IDisposable
    {
        readonly Store store;
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
        FileStream lease;
        Library state;
        DateTime saved, nextPoll;
        string applied, warning = "", issue = "", message;
        Display[] monitors = new Display[0];

        internal Playback(Store store)
        {
            this.store = store;
            timer.Tick += Tick;
            Tick(null,null);
            timer.Start();
        }
        void Status(string text)
        {
            issue = text;
            string value = string.IsNullOrEmpty(warning) ? issue : warning;
            if (message == value) return;
            try { Store.Write(store.Status, value ?? "", false); message = value; } catch (IOException) {} catch (UnauthorizedAccessException) {}
        }
        void Tick(object sender,EventArgs args)
        {
            try
            {
                // Only one renderer per library. A second host can show the
                // gallery and takes over if the first exits or is upgraded.
                if (lease == null) {
                    try { lease = new FileStream(Path.Combine(store.Folder,"render.lock"), FileMode.OpenOrCreate,FileAccess.Write, FileShare.None); }
                    catch (IOException) { return; }
                }
                DateTime now = DateTime.UtcNow;
                DateTime changed = File.GetLastWriteTimeUtc(store.PathName);
                bool reload = state == null || saved != changed;
                if (reload) { state = store.Load(); saved = changed; applied = null; }
                if (!state.Enabled) {
                    if (applied != "Off") { Desktop.Stop(); applied = "Off"; warning = ""; Status(""); }
                    return;
                }
                string[] devices;
                if (state.Mode == "Separate") {
                    if (reload || now >= nextPoll) { monitors = Desktop.Displays(); nextPoll = now.AddSeconds(3); }
                    devices = monitors.Select(x => x.Device).ToArray();
                } else devices = new[] { state.Mode == "Span" ? "+" : "*" };
                long time = now.Ticks;
                var signature = string.Join("|",devices.Select(d => d + ":" +
                    (state.Trying(d,time) ? "trial:" + state.Trial : state.Get(d).At(time))));
                if (applied == signature) return;
                warning = "";
                var tracks = new List<Track>();
                foreach (string d in devices) {
                    string error;
                    var track = state.Resolve(d,time,out error);
                    if (!string.IsNullOrEmpty(error)) warning = error;
                    tracks.Add(track);
                }
                // When mirroring, only one sound source should reach the speakers.
                Status("");
                Desktop.Apply(tracks.ToArray(),Status);
                applied = signature;
            }
            catch (Exception e) {
                warning = "";
                Status("Не удалось применить настройки обоев (" + e.GetType().Name + ").");
            }
        }
        public void Dispose()
        {
            timer.Stop(); timer.Tick -= Tick;
            if (lease != null) {
                try { Desktop.Stop(); }
                finally { lease.Dispose(); lease = null; }
            }
        }
    }
}
