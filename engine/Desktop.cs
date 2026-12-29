using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MikuEngine
{
    internal sealed class Plan
    {
        internal string Key;
        internal Track Track;
        internal Screen[] Targets;
        internal Box Bounds;
        internal bool Covered(HashSet<string> covered)
        {
            return Targets.All(m => covered.Contains(m.Device));
        }
    }

    // One dispatcher per host, one layer per selected output. No dependency on
    // a WPF Application object, the shell, its settings files or its lifetime.
    internal static class Desktop
    {
        static readonly Dictionary<string, Layer> layers = new Dictionary<string, Layer>(StringComparer.OrdinalIgnoreCase);
        static Screen[] screens = new Screen[0];
        static Track[] tracks = new Track[0];
        static Session session;
        static DispatcherTimer check;
        static IntPtr parent, icons;
        static bool refresh;
        static Action<string> report;
        static string lastMessage;
        static int wait;

        internal static Display[] Displays()
        {
            return Win.Screens().Select(m => new Display { Device = m.Device, Left = m.Bounds.Left,
                Top = m.Bounds.Top, Width = m.Bounds.Width,
                Height = m.Bounds.Height, Primary = m.Primary }).ToArray();
        }

        internal static ImageSource Preview(string preset, int width, int height, double seconds = 0)
        {
            if (width < 1 || height < 1 || (long)width * height > 33554432) throw new ArgumentOutOfRangeException();
            var scene = new Scene(preset, width, height, seconds);
            var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(scene.Root);
            bmp.Freeze();
            return bmp;
        }

        internal static Plan[] Arrange(Track[] selected, Screen[] monitors)
        {
            if (monitors.Length == 0) return new Plan[0];
            var span = selected.FirstOrDefault(t => t.Device == "+");
            if (span != null) return new[] { new Plan { Key = "+", Track = span, Targets = monitors, Bounds = Box.Span(monitors) } };
            var duplicate = selected.FirstOrDefault(t => t.Device == "*");
            var plans = new List<Plan>();
            foreach (var m in monitors)
            {
                var track = selected.FirstOrDefault(t => String.Equals(t.Device, m.Device, StringComparison.OrdinalIgnoreCase)) ?? duplicate;
                if (track != null && track.Scene != "Off")
                    plans.Add(new Plan { Key = m.Device, Track = track, Targets = new[] { m }, Bounds = m.Bounds });
            }
            return plans.ToArray();
        }

        static Track Copy(Track track)
        {
            return new Track { Device = track.Device, Scene = track.Scene, File = track.File, Ambience = track.Ambience,
                Frame = track.Frame.Copy(),
                Scale = track.Scale == "Fit" || track.Scale == "Stretch" ? track.Scale : "Fill",
                Fps = Math.Min(60, Math.Max(1, track.Fps)), Volume = Math.Min(100, Math.Max(0, track.Volume)),
                Paused = track.Paused, PauseCovered = track.PauseCovered, PauseBattery = track.PauseBattery };
        }

        internal static void Apply(Track[] selected, Action<string> status)
        {
            var next = (selected ?? new Track[0]).Where(t => t != null).Select(Copy).ToArray();
            if (next.All(t => t.Scene == "Off"))
            {
                Stop();
                status?.Invoke("");
                return;
            }
            tracks = next;
            report = status;
            lastMessage = null;
            wait = 0;
            if (session == null)
            {
                session = new Session();
                session.Changed = Wake;
                session.Reset = () => refresh = true;
                check = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
                check.Tick += Tick;
                check.Start();
            }
            Update(true);
        }

        internal static void Stop()
        {
            if (check != null) { check.Stop(); check.Tick -= Tick; check = null; }
            if (session != null) { session.Dispose(); session = null; }
            Clear();
            screens = new Screen[0];
            tracks = new Track[0];
            refresh = false;
            report = null;
            lastMessage = null;
            wait = 0;
        }

        static void Clear()
        {
            foreach (var item in layers.Values) item.Dispose();
            layers.Clear();
            parent = icons = IntPtr.Zero;
        }

        static void Notify(string text)
        {
            if (text == lastMessage) return;
            lastMessage = text;
            report?.Invoke(text);
        }

        static void Errors()
        {
            Notify(string.Join(Environment.NewLine, layers.Values.Select(s => s.Error ?? s.AudioWarning)
                .Where(e => !string.IsNullOrEmpty(e)).Distinct()));
        }

        static void Tick(object sender, EventArgs e) { Update(false); }
        static void Wake()
        {
            // Do not create child HWNDs during a synchronous power broadcast.
            if (check != null) check.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (session != null) SetPlayback();
            }));
        }

        static bool SameDisplays(Screen[] a, Screen[] b)
        {
            return a.Length == b.Length && !a.Where((m, i) => m.Device != b[i].Device ||
                m.Primary != b[i].Primary || !m.Bounds.Equals(b[i].Bounds)).Any();
        }

        static void Update(bool changed)
        {
            try
            {
                var now = Win.Screens();
                if (refresh || !SameDisplays(screens, now) || !Win.IsWindow(parent) ||
                    (icons != IntPtr.Zero && !Win.IsWindow(icons)) || layers.Values.Any(s => s.Lost))
                {
                    Clear();
                    refresh = false;
                    screens = now;
                    if (now.Length == 0 || !Win.FindDesktop(out parent, out icons))
                    {
                        // Explorer may be starting up after sign-in or an update.
                        if (++wait > 2) Notify("Слой обоев Проводника пока недоступен. Повторяем подключение.");
                        return;
                    }
                    changed = true;
                    wait = 0;
                }
                screens = now;
                if (changed) Reconcile(Arrange(tracks, screens));
                SetPlayback();
                Errors();
            }
            catch (Exception)
            {
                Clear();
                Notify("Не удалось подключить обои к рабочему столу. Повторяем подключение.");
            }
        }

        static void Reconcile(Plan[] plans)
        {
            foreach (var key in layers.Keys.Where(k => !plans.Any(p => p.Key == k)).ToArray())
            { layers[key].Dispose(); layers.Remove(key); }
            foreach (var plan in plans)
            {
                Layer layer;
                if (layers.TryGetValue(plan.Key, out layer))
                {
                    if (layer.Matches(plan)) { layer.Change(plan); continue; }
                    layer.Dispose();
                }
                layers[plan.Key] = layer = new Layer(plan, parent, icons, Errors);
                layer.Start();
            }
        }

        static void SetPlayback()
        {
            bool locked = session.Paused, saving = Win.SavingPower;
            var covered = !locked && layers.Values.Any(s => s.Plan.Track.PauseCovered)
                ? Win.Covered(screens) : new HashSet<string>();
            var playingFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var layer in layers.Values.OrderByDescending(l => l.Plan.Track.Volume).ThenByDescending(l => l.Plan.Targets[0].Primary))
            {
                layer.CheckPlacement();
                var track = layer.Plan.Track;
                bool pause = ShouldPause(layer.Plan, locked, saving, covered);
                // Duplicated outputs must not play multiple copies of the audio.
                string audio = track.AudioSource;
                bool quiet = !string.IsNullOrEmpty(audio) && playingFiles.Contains(audio);
                layer.Playback(pause, quiet ? 0 : track.Volume);
                if (!pause && track.Volume>0 && layer.Error == null && layer.AudioWarning == null && !string.IsNullOrEmpty(audio))
                    playingFiles.Add(audio);
            }
        }

        internal static bool ShouldPause(Plan plan, bool locked, bool saving, HashSet<string> covered)
        {
            var track = plan.Track;
            return locked || track.Paused || (saving && track.PauseBattery) ||
                (track.PauseCovered && plan.Covered(covered));
        }
    }
}
