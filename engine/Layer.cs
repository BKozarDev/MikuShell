using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace MikuEngine
{
    // Owns every resource associated with this output. Late callbacks cannot
    // affect an output that replaced us, even if it has the same device name.
    internal sealed class Layer : IDisposable
    {
        internal Plan Plan { get; private set; }
        internal string Error { get; private set; }
        readonly IntPtr parent, icons;
        readonly Action changed;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly Stopwatch clock = new Stopwatch();
        readonly Stopwatch opening = new Stopwatch();
        DispatcherTimer frames;
        HwndSource source;
        IntPtr browserHost;
        Scene picture;
        MediaPlayer video;
        MikuWeb web;
        string file;
        int volume;
        bool ready, playing, closed;
        internal bool Lost { get { return Error == null && !closed &&
            ((source != null && (source.IsDisposed || !Win.IsWindow(source.Handle))) ||
            (browserHost != IntPtr.Zero && !Win.IsWindow(browserHost))); } }

        internal Layer(Plan plan, IntPtr parent, IntPtr icons, Action changed)
        {
            Plan = plan;
            this.parent = parent;
            this.icons = icons;
            this.changed = changed;
        }

        internal bool Matches(Plan next)
        {
            var a = Plan.Track;
            var b = next.Track;
            return !closed && Error == null && Plan.Bounds.Equals(next.Bounds) &&
                a.File == b.File && a.Scene == b.Scene && (a.Scale == b.Scale ||
                (web != null || video != null || frames != null));
        }

        internal void Change(Plan next)
        {
            var old = Plan.Track;
            Plan = next;
            if (old.Fps != next.Track.Fps)
            {
                if (frames != null) frames.Interval = Interval;
                if (web != null) web.SetFps(next.Track.Fps);
            }
            if (old.Scale != next.Track.Scale)
            {
                if (web != null) web.SetFit(next.Track.Scale);
                if (ready && video != null) DrawVideo();
            }
        }
        TimeSpan Interval { get { return TimeSpan.FromMilliseconds(1000.0 / Math.Max(1, Plan.Track.Fps)); } }

        internal void Start()
        {
            try
            {
                string name = Plan.Track.Scene;
                if (name == "Custom")
                {
                    var project = Catalog.Open(Plan.Track.File);
                    if (project == null) { Fail("Файл обоев недоступен. Выберите его заново."); return; }
                    file = project.File;
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (project.Kind == WallpaperKind.Web || ext == ".webm" || ext == ".gif" || ext == ".webp")
                    { OpenWeb(); return; }
                    CreateSurface();
                    if (project.Kind == WallpaperKind.Image) LoadPhoto();
                    else OpenVideo();
                }
                else if (name == "Portrait" || name == "Signal" || name == "Mint" || name == "Orbit")
                {
                    CreateSurface();
                    Show();
                    if (name == "Portrait") return;
                    frames = new DispatcherTimer(DispatcherPriority.Background) { Interval = Interval };
                    frames.Tick += Frame;
                }
                else Fail("Неизвестный пресет обоев.");
            }
            catch (Exception) { Fail("Не удалось создать окно обоев на этом экране."); }
        }

        void CreateSurface()
        {
            Box rect = Plan.Bounds;
            source = Win.Wpf(parent, icons != IntPtr.Zero, rect);
            var size = source.CompositionTarget.TransformFromDevice.Transform(new Vector(rect.Width, rect.Height));
            picture = new Scene(Plan.Track.Scene, size.X, size.Y, 0, Plan.Track.Scale);
            source.RootVisual = picture.Root;
        }

        void Show() { Win.Place(source.Handle, parent, icons, Plan.Bounds); }
        void Frame(object sender, EventArgs e)
        {
            if (playing && !closed && !source.IsDisposed) picture.Draw(clock.Elapsed.TotalSeconds);
        }

        void LoadPhoto()
        {
            string path = file, scale = Plan.Track.Scale;
            var rect = Plan.Bounds;
            bool mirror = false;
            Task.Run(() => MikuThumbnail.Still(path, rect.Width, rect.Height, out mirror, scale))
                .ContinueWith(t =>
                {
                    bool failed = t.Exception != null;
                    if (ui.HasShutdownStarted) return;
                    ui.BeginInvoke(new Action(() =>
                    {
                        if (closed || source == null || source.IsDisposed) return;
                        try
                        {
                            if (!failed && t.Result != null)
                            {
                                var image = t.Result;
                                picture.Media(image, null, image.PixelWidth, image.PixelHeight, scale, mirror);
                                Show();
                                return;
                            }
                        }
                        catch (Exception) { }
                        Fail("Не удалось открыть фото. Проверьте формат и размер изображения.");
                    }));
                }, TaskScheduler.Default);
        }

        void OpenVideo()
        {
            video = new MediaPlayer { IsMuted = true, Volume = 0, ScrubbingEnabled = true };
            video.MediaOpened += Opened;
            video.MediaFailed += VideoFailed;
            video.MediaEnded += Ended;
            opening.Restart();
            try { video.Open(new Uri(file, UriKind.Absolute)); }
            catch (Exception) { Fallback(); }
        }

        void Opened(object sender, EventArgs e)
        {
            if (closed || video == null || sender != video) return;
            if (video.NaturalVideoWidth <= 0 || video.NaturalVideoHeight <= 0)
            { Fallback(); return; }
            try
            {
                opening.Stop();
                ready = true;
                DrawVideo();
                Show();
                video.Position = TimeSpan.Zero;
                SyncVideo();
            }
            catch (Exception) { Fallback(); }
        }

        void DrawVideo()
        {
            picture.Media(null, video, video.NaturalVideoWidth, video.NaturalVideoHeight, Plan.Track.Scale);
        }

        void VideoFailed(object sender, ExceptionEventArgs e)
        {
            if (!closed && video != null && sender == video) Fallback();
        }

        void Ended(object sender, EventArgs e)
        {
            if (closed || video == null || sender != video) return;
            try
            {
                video.Position = TimeSpan.Zero;
                if (playing) video.Play();
            }
            catch (Exception) { Fallback(); }
        }

        void SyncVideo()
        {
            video.IsMuted = volume == 0 || !playing;
            video.Volume = volume / 100.0;
            if (playing) video.Play(); else video.Pause();
        }

        void Fallback()
        {
            if (closed || web != null) return;
            CloseVideo();
            if (Path.GetExtension(file).Equals(".wmv", StringComparison.OrdinalIgnoreCase))
            { Fail("Windows не смогла открыть WMV. Попробуйте MP4 с кодеком H.264."); return; }
            if (source != null) { source.Dispose(); source = null; picture = null; }
            OpenWeb();
        }

        void OpenWeb()
        {
            try
            {
                Box rect = Plan.Bounds;
                browserHost = Win.Browser(parent, icons != IntPtr.Zero, rect);
                Win.Place(browserHost, parent, icons, rect);
                web = new MikuWeb(browserHost, file, Plan.Track.Fps, message =>
                {
                    // Do not release WebView2 from inside its own callback.
                    ui.BeginInvoke(new Action(() =>
                    {
                        if (!closed) Fail(string.IsNullOrWhiteSpace(message) ? "Не удалось открыть веб-обои." : message);
                    }));
                });
                web.Resize(rect.Width, rect.Height);
                web.SetFit(Plan.Track.Scale);
                web.SetVolume(playing ? volume : 0);
                web.Pause(!playing);
            }
            catch (Exception) { Fail("Не удалось открыть обои в WebView2. Проверьте установку Microsoft Edge WebView2 Runtime."); }
        }

        internal void Playback(bool pause, int audio)
        {
            if (closed) return;
            if (video != null && !ready && opening.Elapsed.TotalSeconds > 12) Fallback();
            if (closed) return;
            bool play = !pause && (frames == null || SystemParameters.ClientAreaAnimation);
            if (play == playing && volume == audio) return;
            playing = play;
            volume = audio;
            try
            {
                if (frames != null)
                {
                    if (play) { clock.Start(); frames.Start(); }
                    else { frames.Stop(); clock.Stop(); }
                }
                if (video != null && ready) SyncVideo();
                if (web != null)
                {
                    web.SetVolume(play ? volume : 0);
                    web.Pause(!play);
                }
            }
            catch (Exception) { Fail("Не удалось управлять воспроизведением обоев."); }
        }

        void CloseVideo()
        {
            if (video == null) return;
            opening.Reset();
            ready = false;
            video.MediaOpened -= Opened;
            video.MediaFailed -= VideoFailed;
            video.MediaEnded -= Ended;
            try { video.Close(); } catch (Exception) { }
            video = null;
        }

        void Fail(string text)
        {
            if (closed) return;
            Error = text;
            Dispose();
            changed?.Invoke();
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            clock.Stop();
            if (frames != null) { frames.Stop(); frames.Tick -= Frame; frames = null; }
            CloseVideo();
            if (web != null)
            {
                try { web.Dispose(); } catch (Exception) { }
                web = null;
            }
            if (browserHost != IntPtr.Zero)
            {
                if (Win.IsWindow(browserHost)) Win.DestroyWindow(browserHost);
                browserHost = IntPtr.Zero;
            }
            if (source != null)
            {
                try { source.Dispose(); } catch (Exception) { }
                source = null;
            }
            picture = null;
        }
    }
}
