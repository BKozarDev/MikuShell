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
        internal string AudioWarning { get; private set; }
        readonly IntPtr parent, icons;
        readonly Action changed;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly Stopwatch clock = new Stopwatch();
        readonly Stopwatch opening = new Stopwatch();
        DispatcherTimer frames;
        HwndSource source;
        IntPtr surface;
        Scene picture;
        MediaPlayer video;
        MediaPlayer ambience;
        bool audioChanged;
        MikuWeb web;
        string file;
        int volume;
        bool ready, playing, closed, shown;
        internal bool Lost { get { return Error == null && !closed &&
            ((source != null && (source.IsDisposed || !Win.IsWindow(source.Handle))) ||
            (surface != IntPtr.Zero && !Win.IsWindow(surface))); } }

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
            if (!string.Equals(old.Ambience, next.Track.Ambience, StringComparison.OrdinalIgnoreCase))
            {
                CloseAmbience();
                AudioWarning = null;
                audioChanged = true;
            }
            ApplyFrame();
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
            if (icons != IntPtr.Zero) surface = Win.Surface(parent, true, rect);
            source = Win.Wpf(surface == IntPtr.Zero ? parent : surface, rect);
            var size = source.CompositionTarget.TransformFromDevice.Transform(new Vector(rect.Width, rect.Height));
            picture = new Scene(Plan.Track.Scene, size.X, size.Y, 0, Plan.Track.Scale);
            source.CompositionTarget.BackgroundColor=Colors.Black;
            ApplyFrame();
            source.RootVisual = picture.Root;
        }

        void ApplyFrame()
        {
            var f=Plan.Track.Frame;
            if (web!=null) web.SetTransform(f.Width,f.Height,f.X,f.Y);
            if (source==null || picture==null || source.IsDisposed) return;
            var size=source.CompositionTarget.TransformFromDevice.Transform(new Vector(Plan.Bounds.Width,Plan.Bounds.Height));
            picture.Root.Transform=new MatrixTransform(f.Matrix(size.X,size.Y));
        }

        IntPtr Output { get { return surface != IntPtr.Zero ? surface : source.Handle; } }
        void Show()
        {
            if (source != null && surface != IntPtr.Zero) Win.Fill(source.Handle, Plan.Bounds);
            Win.Place(Output, parent, icons, Plan.Bounds);
            shown = true;
        }

        internal void CheckPlacement()
        {
            if (!closed && shown && Win.NeedsPlacement(Output,parent,icons,Plan.Bounds)) Show();
        }
        void Frame(object sender, EventArgs e)
        {
            if (playing && !closed && !source.IsDisposed) picture.Draw(clock.Elapsed.TotalSeconds);
        }

        void LoadPhoto()
        {
            string path = file, scale = Plan.Track.Scale;
            var rect = Plan.Bounds;
            bool mirror = false;
            // Keep the entire image available for panning after a Fill crop.
            Task.Run(() => MikuThumbnail.Still(path, rect.Width, rect.Height, out mirror, scale=="Fill" ? "Pan" : scale))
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
                // Seek to a decodable frame even if the desktop is currently
                // covered. ScrubbingEnabled keeps this frame visible on pause.
                video.Position = playing ? TimeSpan.Zero : TimeSpan.FromMilliseconds(50);
                SyncVideo();
                SyncAmbience();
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

        int SourceVolume { get { return playing && string.IsNullOrEmpty(Plan.Track.Ambience) ? volume : 0; } }

        void SyncVideo()
        {
            video.IsMuted = SourceVolume == 0;
            video.Volume = SourceVolume / 100.0;
            if (playing) video.Play(); else video.Pause();
        }

        // Optional sound loops independently of either video backend. Open only
        // on the audible output and keep the playhead when muted or paused.
        void SyncAmbience()
        {
            string path = Plan.Track.Ambience;
            if (closed || AudioWarning != null || string.IsNullOrEmpty(path)) return;
            try
            {
                bool audible = playing && volume > 0 && (ready || web != null);
                if (ambience == null)
                {
                    if (!audible) return;
                    if (!Catalog.Local(path) || !string.Equals(Path.GetExtension(path), ".mp3", StringComparison.OrdinalIgnoreCase))
                    { RejectAmbience(); return; }
                    ambience = new MediaPlayer { IsMuted = true, Volume = 0 };
                    ambience.MediaFailed += AmbienceFailed;
                    ambience.MediaEnded += AmbienceEnded;
                    ambience.Open(new Uri(path, UriKind.Absolute));
                }
                ambience.Volume = volume / 100.0;
                ambience.IsMuted = !audible;
                if (audible) ambience.Play(); else ambience.Pause();
            }
            catch (Exception) { RejectAmbience(); }
        }

        void AmbienceEnded(object sender, EventArgs e)
        {
            if (closed || ambience == null || sender != ambience) return;
            try { ambience.Position = TimeSpan.Zero; SyncAmbience(); }
            catch (Exception) { RejectAmbience(); }
        }

        void AmbienceFailed(object sender, ExceptionEventArgs e)
        {
            if (!closed && ambience != null && sender == ambience) RejectAmbience();
        }

        void RejectAmbience()
        {
            CloseAmbience();
            AudioWarning = "Не удалось открыть фоновую дорожку. Видео продолжит играть без звука.";
        }

        void CloseAmbience()
        {
            if (ambience == null) return;
            ambience.MediaEnded -= AmbienceEnded;
            ambience.MediaFailed -= AmbienceFailed;
            try { ambience.Close(); } catch (Exception) { }
            ambience = null;
        }

        void Fallback()
        {
            if (closed || web != null) return;
            CloseVideo();
            if (Path.GetExtension(file).Equals(".wmv", StringComparison.OrdinalIgnoreCase))
            { Fail("Windows не смогла открыть WMV. Попробуйте MP4 с кодеком H.264."); return; }
            shown = false;
            if (source != null) { source.Dispose(); source = null; picture = null; }
            OpenWeb();
        }

        void OpenWeb()
        {
            try
            {
                Box rect = Plan.Bounds;
                if (surface == IntPtr.Zero) surface = Win.Surface(parent, icons != IntPtr.Zero, rect);
                Show();
                web = new MikuWeb(surface, file, Plan.Track.Fps, message =>
                {
                    // Do not release WebView2 from inside its own callback.
                    ui.BeginInvoke(new Action(() =>
                    {
                        if (!closed) Fail(string.IsNullOrWhiteSpace(message) ? "Не удалось открыть веб-обои." : message);
                    }));
                });
                web.Resize(rect.Width, rect.Height);
                ApplyFrame();
                web.SetFit(Plan.Track.Scale);
                web.SetVolume(SourceVolume);
                web.Pause(!playing);
                SyncAmbience();
            }
            catch (Exception) { Fail("Не удалось открыть обои в WebView2. Проверьте установку Microsoft Edge WebView2 Runtime."); }
        }

        internal void Playback(bool pause, int audio)
        {
            if (closed) return;
            if (video != null && !ready && opening.Elapsed.TotalSeconds > 12) Fallback();
            if (closed) return;
            bool play = !pause && (frames == null || SystemParameters.ClientAreaAnimation);
            if (play == playing && volume == audio && !audioChanged) return;
            playing = play;
            volume = audio;
            audioChanged = false;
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
                    web.SetVolume(SourceVolume);
                    web.Pause(!play);
                }
                SyncAmbience();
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
            CloseAmbience();
            CloseVideo();
            if (web != null)
            {
                try { web.Dispose(); } catch (Exception) { }
                web = null;
            }
            if (source != null)
            {
                try { source.Dispose(); } catch (Exception) { }
                source = null;
            }
            if (surface != IntPtr.Zero)
            {
                if (Win.IsWindow(surface)) Win.DestroyWindow(surface);
                surface = IntPtr.Zero;
            }
            picture = null;
        }
    }
}
