// MikuShell's own wallpaper renderer. Each surface is a disabled child of
// Explorer's wallpaper layer. We never change Windows' wallpaper or icon view.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacShell
{
    internal static class MikuWallpaper
    {
        static readonly List<Surface> screens = new List<Surface>();
        static readonly Stopwatch clock = new Stopwatch();
        static DispatcherTimer frames, check;
        static string current, file;
        static bool rebuild, userPaused, playing, videoReady;
        static int attempts;
        static Process worker;
        static IntPtr job;
        static MediaPlayer player;

        static string ErrorPath { get { return Path.Combine(Log.Dir, "wallpaper-error.txt"); } }
        internal static string Error
        {
            get { try { return Exchange.Read(ErrorPath) ?? ""; } catch (IOException) { return ""; } catch (UnauthorizedAccessException) { return ""; } }
        }
        static void Report(string message)
        {
            try { if (Error != message) Exchange.Write(ErrorPath, message, false, false); }
            catch (Exception e) { Log.Error("wallpaper status", e); }
        }
        static void Fail(string message) { Report(message); Stop(); }

        static string Extension(string path)
        {
            try { return (Path.GetExtension(path) ?? "").ToLowerInvariant(); }
            catch (ArgumentException) { return ""; }
        }
        internal static bool NeedsFrame(string path)
        {
            switch (Extension(path))
            {
                case ".webm": case ".mkv": case ".html": case ".htm": return true;
                default: return false;
            }
        }
        static bool Video(string path)
        {
            switch (Extension(path))
            {
                case ".mp4": case ".wmv": case ".mov": return true;
                default: return false;
            }
        }
        internal static bool Accepts(string path)
        {
            switch (Extension(path))
            {
                case ".png": case ".jpg": case ".jpeg": case ".bmp": return true;
                default: return Video(path) || NeedsFrame(path);
            }
        }

        // Called on the shell dispatcher. Never attach a preview to Explorer.
        internal static void Apply(string preset, string customFile = null, bool paused = false, int fps = 20)
        {
            if (preset != "Custom") customFile = null;
            var interval = TimeSpan.FromMilliseconds(1000.0 / Math.Min(60, Math.Max(1, fps)));
            userPaused = paused;
            if (frames != null && preset == current && customFile == file)
            {
                frames.Interval = interval;
                PauseIfCovered();
                return;
            }
            Stop();
            Report("");
            if (preset != "Signal" && preset != "Mint" && preset != "Orbit" &&
                preset != "Portrait" && preset != "Custom") return;
            current = preset;
            file = customFile;
            Shell.DisplaysChanged += Changed;
            Shell.ExplorerRestarted += Changed;
            frames = new DispatcherTimer(DispatcherPriority.Background) { Interval = interval };
            frames.Tick += Tick;
            check = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            check.Tick += Check;
            check.Start();
            clock.Restart();
            attempts = 0;
            Start();
        }

        internal static void Stop()
        {
            Shell.DisplaysChanged -= Changed;
            Shell.ExplorerRestarted -= Changed;
            if (check != null) { check.Stop(); check.Tick -= Check; check = null; }
            if (frames != null) { frames.Stop(); frames.Tick -= Tick; frames = null; }
            clock.Reset();
            Clear();
            current = file = null;
            rebuild = false;
        }

        static void Clear()
        {
            if (frames != null) frames.Stop();
            foreach (var s in screens)
                try { s.Source.Dispose(); } catch (Exception e) { Log.Error("wallpaper release", e); }
            screens.Clear();
            if (player != null)
            {
                player.MediaOpened -= Opened;
                player.MediaFailed -= Failed;
                player.MediaEnded -= Ended;
                try { player.Close(); } catch (Exception e) { Log.Error("wallpaper video close", e); }
                player = null;
                playing = videoReady = false;
            }
            if (job != IntPtr.Zero) { Native.CloseHandle(job); job = IntPtr.Zero; }
            if (worker == null) return;
            try { if (!worker.HasExited) worker.Kill(); }
            catch (InvalidOperationException) { }
            catch (Exception e) { Log.Error("wallpaper worker", e); }
            worker.Dispose();
            worker = null;
        }

        static void Changed() { rebuild = true; attempts = 0; }
        static void Start()
        {
            Clear();
            rebuild = false;
            try
            {
                bool custom = current == "Custom";
                if (custom && (!Accepts(file) || !ShelfFiles.Local(file) || !File.Exists(file)))
                { Fail("Файл обоев недоступен. Выберите файл на локальном диске."); return; }
                if (custom && NeedsFrame(file)) { StartFrame(); return; }
                IntPtr parent, icons;
                if (FindDesktop(out parent, out icons))
                    foreach (var m in MonitorInfo.All()) Attach(m, parent, icons);
                if (screens.Count == 0)
                {
                    // Explorer can start later than we do at sign-in.
                    if (++attempts < 6) { rebuild = true; return; }
                    Log.Write("wallpaper: desktop layer unavailable");
                    Report("Не удалось найти слой обоев Проводника. Смените пресет или перезапустите Проводник.");
                    return; // Keep listening for TaskbarCreated.
                }
                attempts = 0;
                Report("");
                if (custom && Video(file))
                {
                    // One decoder for all monitors. DrawVideo tracks the player's
                    // frames directly, independently of the procedural scene timer.
                    player = new MediaPlayer { IsMuted = true, Volume = 0, ScrubbingEnabled = true };
                    player.MediaOpened += Opened;
                    player.MediaFailed += Failed;
                    player.MediaEnded += Ended;
                    player.Open(new Uri(Path.GetFullPath(file), UriKind.Absolute));
                }
                else if (custom) LoadPhoto(file, screens.ToArray());
                PauseIfCovered();
            }
            catch (Exception e) { Log.Error("wallpaper", e); Fail("Не удалось загрузить обои. Проверьте файл или выберите другой пресет."); }
        }

        static async void LoadPhoto(string path, Surface[] targets)
        {
            try
            {
                foreach (var s in targets)
                {
                    var r = s.Display.Bounds;
                    bool mirror = false;
                    var image = await Task.Run(() => MikuThumbnail.Still(path, r.Width, r.Height, out mirror));
                    if (!screens.Contains(s) || s.Source.IsDisposed) return; // a different wallpaper won
                    if (image == null) throw new InvalidDataException();
                    s.Picture.Media(image, null, image.PixelWidth, image.PixelHeight, mirror);
                }
            }
            catch (Exception e)
            {
                if (!screens.Contains(targets[0])) return;
                Log.Error("wallpaper image", e);
                Fail("Не удалось открыть фото. Проверьте формат и размер изображения.");
            }
        }

        static void Opened(object sender, EventArgs e)
        {
            if (player == null || sender != player) return;
            if (player.NaturalVideoWidth <= 0 || player.NaturalVideoHeight <= 0)
            { Failed(sender, null); return; }
            videoReady = true;
            foreach (var s in screens)
                s.Picture.Media(null, player, player.NaturalVideoWidth, player.NaturalVideoHeight);
            player.Position = TimeSpan.Zero;
            PauseIfCovered();
        }

        static void Failed(object sender, ExceptionEventArgs e)
        {
            if (player == null || sender != player) return;
            if (e != null) Log.Error("wallpaper video", e.ErrorException);
            Fail("Windows не смогла воспроизвести видео. Попробуйте MP4 с кодеком H.264.");
        }

        static void Ended(object sender, EventArgs e)
        {
            if (player == null || sender != player) return;
            player.Position = TimeSpan.Zero;
            if (playing) player.Play();
        }

        static void Check(object sender, EventArgs args)
        {
            if (rebuild || screens.Exists(s => s.Source.IsDisposed || !Native.IsWindow(s.Source.Handle)))
            { Start(); return; }
            if (worker != null && worker.HasExited)
            {
                Log.Write("wallpaper: frame-tools stopped, code " + worker.ExitCode);
                Fail("frame-rust завершил работу. Проверьте файл и установку движка.");
                return;
            }
            PauseIfCovered();
        }

        static void PauseIfCovered()
        {
            if (current == "Portrait" || (current == "Custom" && !videoReady) || current == null) return;
            IntPtr active = Native.GetForegroundWindow();
            bool maximized = (Native.GetWindowLongPtr(active, -16).ToInt64() & 0x01000000) != 0;
            IntPtr covered = maximized ? Native.MonitorFromWindow(active, 0) : IntPtr.Zero;
            bool play = false;
            foreach (var s in screens)
            {
                s.Paused = covered == s.Display.Handle || Shell.IsFullscreen(s.Display);
                play |= !s.Paused;
            }
            play &= !userPaused;
            if (videoReady)
            {
                if (play != playing)
                {
                    playing = play;
                    if (play) player.Play(); else player.Pause();
                }
                return;
            }
            if (play && SystemParameters.ClientAreaAnimation) { clock.Start(); frames.Start(); }
            else { frames.Stop(); clock.Stop(); }
        }

        static void Tick(object sender, EventArgs args)
        {
            double t = clock.Elapsed.TotalSeconds;
            foreach (var s in screens)
                if (!s.Paused && !s.Source.IsDisposed) s.Picture.Draw(t);
        }

        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd, ref POINT p);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
        static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr w, IntPtr l, uint flags, uint wait, out IntPtr result);

        // Windows 11 raised desktop: our HWND sits between the icons and the
        // background in Progman. Classic Explorer has a separate WorkerW below
        // the icon host. Never make a top-level window if neither exists.
        static bool FindDesktop(out IntPtr parent, out IntPtr icons)
        {
            parent = icons = IntPtr.Zero;
            IntPtr pm = Native.FindWindow("Progman", null);
            if (pm == IntPtr.Zero) return false;
            uint shellPid;
            Native.GetWindowThreadProcessId(pm, out shellPid);
            for (int pass = 0; pass < 3; ++pass)
            {
                if (pass > 0)
                {
                    IntPtr result;
                    SendMessageTimeout(pm, 0x052C, new IntPtr(pass == 1 ? 13 : 0), new IntPtr(pass == 1 ? 1 : 0), 2, 250, out result);
                }
                var view = Native.FindWindowEx(pm, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (view != IntPtr.Zero && Native.FindWindowEx(pm, IntPtr.Zero, "WorkerW", null) != IntPtr.Zero)
                { parent = pm; icons = view; return true; }
                IntPtr host = IntPtr.Zero;
                Native.EnumWindows((w, _) =>
                {
                    uint pid;
                    Native.GetWindowThreadProcessId(w, out pid);
                    if (pid != shellPid || Native.FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero) return true;
                    var sibling = Native.FindWindowEx(IntPtr.Zero, w, "WorkerW", null);
                    if (sibling == IntPtr.Zero || !Native.IsWindowVisible(sibling)) return true;
                    Native.GetWindowThreadProcessId(sibling, out pid);
                    if (pid != shellPid) return true;
                    host = sibling;
                    return false;
                }, IntPtr.Zero);
                if (host != IntPtr.Zero) { parent = host; return true; }
            }
            return false;
        }

        sealed class Surface
        {
            internal HwndSource Source;
            internal MonitorInfo Display;
            internal Scene Picture;
            internal bool Paused;
        }

        static void Attach(MonitorInfo display, IntPtr parent, IntPtr icons)
        {
            var r = display.Bounds;
            var origin = new POINT { X = r.Left, Y = r.Top };
            if (!ScreenToClient(parent, ref origin)) return;
            var p = new HwndSourceParameters("MikuShell Wallpaper", r.Width, r.Height)
            {
                ParentWindow = parent, PositionX = origin.X, PositionY = origin.Y,
                WindowStyle = 0x40000000 | 0x08000000 | 0x04000000, // CHILD, DISABLED, CLIPSIBLINGS
                ExtendedWindowStyle = (int)(Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW),
                UsesPerPixelTransparency = icons != IntPtr.Zero
            };
            var source = new HwndSource(p);
            var surface = new Surface { Source = source, Display = display };
            screens.Add(surface);
            var size = source.CompositionTarget.TransformFromDevice.Transform(new Vector(r.Width, r.Height));
            surface.Picture = new Scene(current, size.X, size.Y, clock.Elapsed.TotalSeconds);
            source.RootVisual = surface.Picture.Root;
            if (!Native.SetWindowPos(source.Handle, icons, origin.X, origin.Y, r.Width, r.Height,
                    Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW))
                throw new InvalidOperationException("Wallpaper layer changed.");
        }

        static string FramePath()
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (var folder in new[] { "Programs", "MikuShell" })
            {
                string path = Path.Combine(local, folder, @"frame-rust\bin\frame-tools.exe");
                if (File.Exists(path)) return path;
            }
            return null;
        }

        internal static bool FrameAvailable { get { return FramePath() != null; } }

        // Allow only local media, never a URI, a command line or a project
        // directory. frame-tools can also host arbitrary executables.
        internal static string FrameArguments(string path)
        {
            if (!ShelfFiles.Local(path) || path.Contains("\"")) return null;
            string quoted = " \"" + Path.GetFullPath(path) + "\"";
            switch (Extension(path))
            {
                case ".html": case ".htm":
                    return "run-web" + quoted + " --mute --no-interactive --fps 30";
                case ".webm": case ".mkv":
                    return "run-video" + quoted + " --mute --scale fill";
                default: return null;
            }
        }

        [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW")] static extern IntPtr CreateJobObject(IntPtr attributes, IntPtr name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr h, int kind, ref Limits info, int length);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr h, IntPtr process);
        // JOBOBJECT_EXTENDED_LIMIT_INFORMATION. Only LimitFlags is set.
        [StructLayout(LayoutKind.Sequential)]
        struct Limits
        {
            public long PerProcess, PerJob;
            public uint LimitFlags;
            public UIntPtr MinWorkingSet, MaxWorkingSet;
            public uint ActiveProcesses;
            public UIntPtr Affinity;
            public uint Priority, Scheduling;
            public ulong Reads, Writes, Other, ReadBytes, WriteBytes, OtherBytes;
            public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
        }

        static void StartFrame()
        {
            string exe = FramePath(), args = FrameArguments(file);
            if (exe == null || args == null || !File.Exists(file))
            { Fail("Для WebM, MKV и HTML установите frame-rust и проверьте путь к файлу."); return; }
            job = CreateJobObject(IntPtr.Zero, IntPtr.Zero);
            var info = new Limits { LimitFlags = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            if (job == IntPtr.Zero || !SetInformationJobObject(job, 9, ref info, Marshal.SizeOf(info)))
                throw new InvalidOperationException("Cannot track wallpaper worker.");
            worker = Process.Start(new ProcessStartInfo(exe, args)
            {
                WorkingDirectory = Path.GetDirectoryName(exe), CreateNoWindow = true, UseShellExecute = false
            });
            if (worker == null || !AssignProcessToJobObject(job, worker.Handle))
                throw new InvalidOperationException("Cannot supervise wallpaper worker.");
        }

        // Off-screen rendering for settings, diagnostics and regression tests.
        internal static ImageSource Preview(string preset, int width, int height, double seconds = 0)
        {
            if (width < 1 || height < 1 || (long)width * height > 33554432) throw new ArgumentOutOfRangeException();
            var scene = new Scene(preset, width, height, seconds);
            var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(scene.Root);
            bmp.Freeze();
            return bmp;
        }

        // A uniform 900-unit canvas preserves circles at any aspect ratio.
        // The static layer is retained. Only the small paths are redrawn.
        sealed class Scene
        {
            internal readonly ContainerVisual Root = new ContainerVisual();
            readonly DrawingVisual motion = new DrawingVisual();
            readonly double w;
            readonly string mode;
            const double Tau = Math.PI * 2;
            static readonly Brush White = Solid(0xFFF2FFFE), Pink = Solid(0xFFFF639B);
            static readonly Brush Glow = Halo(0x9059FFF5), Rose = Halo(0xD0FF689E);
            static readonly Pen Wave = Stroke(0x7C43EFDC, 1.1), Silk = Stroke(0xAAFFFFFF, 1.2);
            static readonly Pen Mist = Stroke(0x3440DDEB, 1), Rim = Stroke(0x55E9FBFF, 1);
            static readonly Pen Ring = Stroke(0x688AAFFF, 1.25), Blush = Stroke(0xB9FF8FBC, 1.2);
            static readonly Pen Pulse = Stroke(0xAAABFFF5, 2);

            internal Scene(string mode, double width, double height, double t)
            {
                this.mode = mode;
                w = width * 900 / height;
                var canvas = new ContainerVisual { Transform = new ScaleTransform(height / 900, height / 900) };
                Root.Children.Add(canvas);
                var background = new DrawingVisual();
                using (var dc = background.RenderOpen())
                {
                    switch (mode)
                    {
                        case "Portrait": Portrait(dc); break;
                        case "Custom": dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w, 900)); break;
                        case "Orbit": Night(dc); break;
                        case "Mint": Dawn(dc); break;
                        default: Signal(dc); break;
                    }
                }
                canvas.Children.Add(background);
                canvas.Children.Add(motion);
                if (mode != "Portrait" && mode != "Custom") Draw(t);
            }

            internal void Media(BitmapSource image, MediaPlayer video, int width, int height, bool mirror = false)
            {
                double scale = Math.Max(w / width, 900.0 / height);
                var rect = new Rect((w - width * scale) / 2, (900 - height * scale) / 2, width * scale, height * scale);
                using (var dc = motion.RenderOpen())
                {
                    if (mirror) dc.PushTransform(new ScaleTransform(-1, 1, w * .5, 450));
                    if (image != null) dc.DrawImage(image, rect);
                    else dc.DrawVideo(video, rect);
                    if (mirror) dc.Pop();
                }
            }

            internal void Draw(double t)
            {
                using (var dc = motion.RenderOpen())
                {
                    if (mode == "Orbit") Satellites(dc, t);
                    else if (mode == "Mint") Dunes(dc, t);
                    else if (mode == "Signal") Waves(dc, t);
                }
            }

            static Color C(uint rgb)
            { return Color.FromArgb((byte)(rgb >> 24), (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb); }
            static Brush Solid(uint rgb) { var b = new SolidColorBrush(C(rgb)); b.Freeze(); return b; }
            static Pen Stroke(uint rgb, double size) { var p = new Pen(Solid(rgb), size); p.Freeze(); return p; }
            static Brush Halo(uint rgb)
            {
                var b = new RadialGradientBrush(C(rgb), C(rgb & 0x00FFFFFF));
                b.GradientStops.Add(new GradientStop(C((rgb & 0x00FFFFFF) | ((rgb >> 26) << 24)), .57));
                b.Freeze();
                return b;
            }
            static Brush Fade(double angle, params uint[] colors)
            {
                var b = new LinearGradientBrush { StartPoint = new Point(0, 0),
                    EndPoint = new Point(Math.Cos(angle), Math.Sin(angle)) };
                for (int i = 0; i < colors.Length; ++i)
                    b.GradientStops.Add(new GradientStop(C(colors[i]), (double)i / (colors.Length - 1)));
                b.Freeze();
                return b;
            }
            static void Light(DrawingContext d, double x, double y, double size, bool pink = false)
            {
                var p = new Point(x, y);
                d.DrawEllipse(pink ? Rose : Glow, null, p, size * 8, size * 8);
                d.DrawEllipse(pink ? Pink : White, null, p, size, size);
            }

            void Portrait(DrawingContext d)
            {
                using (var stream = typeof(MikuWallpaper).Assembly.GetManifestResourceStream("MikuShell.Portrait"))
                {
                    if (stream == null) { Signal(d); return; }
                    var image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    image.Freeze();
                    double scale = Math.Max(w / image.PixelWidth, 900.0 / image.PixelHeight);
                    double width = scale * image.PixelWidth, height = scale * image.PixelHeight;
                    d.DrawImage(image, new Rect((w - width) * .68, (900 - height) * .35, width, height));
                }
            }

            void Stars(DrawingContext d, int count)
            {
                var rand = new Random(3901);
                for (int i = 0; i < count; ++i)
                {
                    double x = rand.NextDouble() * w, y = rand.NextDouble() * 900;
                    double r = .4 + 1.3 * Math.Pow(rand.NextDouble(), 5);
                    if (r > 1.55) Light(d, x, y, r, i % 4 == 0);
                    else d.DrawEllipse(i % 3 == 0 ? White : Rim.Brush, null, new Point(x, y), r, r);
                }
            }

            void Signal(DrawingContext d)
            {
                d.DrawRectangle(Fade(1.4, 0xFF05161E, 0xFF062F36, 0xFF071119), null, new Rect(0, 0, w, 900));
                d.DrawEllipse(Halo(0x9824AA98), null, new Point(.72 * w, 334), w * .5, 520);
                d.DrawEllipse(Halo(0x633F5EC3), null, new Point(.39 * w, 592), w * .42, 410);
                d.DrawEllipse(Halo(0x45EF337C), null, new Point(.99 * w, 560), w * .36, 370);
                Stars(d, (int)(w / 14));
            }

            // Three cubic segments share tangents. The two families of lines
            // open and fold at different speeds, like a synthesizer trace.
            void Waves(DrawingContext d, double t)
            {
                double a = Math.Sin(.27 * t), b = Math.Sin(.19 * t + 1), c = Math.Cos(.32 * t);
                for (int i = 0; i < 39; ++i)
                {
                    double z = i / 38.0, u = Math.Sin(3.14 * z);
                    double p = 600 - 180 * z + 31 * a, q = 347 + 130 * z + 40 * b;
                    var g = new StreamGeometry();
                    using (var path = g.Open())
                    {
                        path.BeginFigure(new Point(-5, 530 + 107 * z + 18 * a), false, false);
                        path.BezierTo(new Point(.13 * w, 282 + 545 * z), new Point(.22 * w, p + 9 * c), new Point(.31 * w, p), true, true);
                        path.BezierTo(new Point(.49 * w, p - 18 * c), new Point(.53 * w, q + 358 * u + 37 * c),
                            new Point(.72 * w, q), true, true);
                        path.BezierTo(new Point(.91 * w, q - 358 * u - 37 * c), new Point(.89 * w, 515 + 254 * z + a * 100),
                            new Point(w + 5, 432 + 185 * z), true, true);
                    }
                    g.Freeze();
                    var pen = i == 0 ? Silk : i == 38 ? Blush : i % 4 == 0 ? Wave : Mist;
                    d.DrawGeometry(null, pen, g);
                }
                // Slow, silent rhythm. No dependency on system audio.
                for (int i = -23; i <= 23; ++i)
                {
                    double x = w * .72 + 6 * i;
                    double r = 1 + Math.Pow(1 - Math.Abs(i) / 24.0, 2) *
                        (15 + 29 * Math.Pow(Math.Sin(i * .48 + t * .9), 2) + 18 * Math.Sin(.55 * t + .88 * i));
                    double y = 412 + 40 * b;
                    d.DrawLine(i == 0 ? Blush : Pulse, new Point(x, y - r), new Point(x, y + r));
                }
                for (int i = 0; i < 22; ++i)
                {
                    double x = ((i * .618 + .007 * t) % 1) * w;
                    Light(d, x, 433 + 160 * Math.Sin(Tau * x / w + i * .64 + .15 * t), 1.7 + .9 * Math.Cos(t + i), i % 6 == 0);
                }
            }

            void Dawn(DrawingContext d)
            {
                d.DrawRectangle(Fade(1.52, 0xFF9BDDD3, 0xFFE5F9EF, 0xFFFFE2DB), null, new Rect(0, 0, w, 900));
                var center = new Point(w * .67, 398);
                d.DrawEllipse(Halo(0xFFF9FFFC), null, center, 456, 456);
                d.DrawEllipse(Halo(0x77FF9CAF), null, center, 235, 235);
                d.DrawEllipse(Fade(1.46, 0xFFFF8A9A, 0xFFFFCEAC, 0xFFFFF2D3), null, center, 125, 125);
                for (int i = 0; i < 3; ++i)
                    d.DrawEllipse(null, i == 0 ? Silk : Rim, center, 146 + i * 69, 146 + i * 69);
            }

            static readonly Brush[] folds = {
                Fade(.8, 0xFFADDCD9, 0xFFFCFDF6, 0xFFADDED4),
                Fade(.3, 0xFF74C5C6, 0xFFAFE4D8, 0xFFDEFAEE),
                Fade(.65, 0xFF5FB9B0, 0xFF7FDED1, 0xFFA7DDD3),
                Fade(.7, 0xFF4698A2, 0xFF7ACCC4, 0xFFE6F5DE),
                Fade(.75, 0xFF1C767F, 0xFF4BB6AA, 0xFF99E3CC)
            };
            void Dunes(DrawingContext d, double t)
            {
                for (int i = 0; i < folds.Length; ++i)
                {
                    double y = 495 + i * 64 + 22 * Math.Sin(.15 * t + i * .85);
                    double h = 151 * Math.Sin(i * 1.91 + .15 * t + 1);
                    var g = new StreamGeometry();
                    using (var path = g.Open())
                    {
                        path.BeginFigure(new Point(-3, y - h * .5), true, true);
                        path.BezierTo(new Point(.16 * w, y - h * 1.4), new Point(w * .34, y + h * .9),
                            new Point(.55 * w, y + h * .33), true, true);
                        path.BezierTo(new Point(.76 * w, y - h * .24), new Point(.87 * w, y + h * .95),
                            new Point(w + 3, y - h * .6), true, true);
                        path.LineTo(new Point(w + 3, 980), false, false);
                        path.LineTo(new Point(-3, 980), false, false);
                    }
                    g.Freeze();
                    d.DrawGeometry(folds[i], Silk, g);
                    d.PushTransform(new TranslateTransform(0, 7));
                    d.DrawGeometry(null, Rim, g);
                    d.Pop();
                }
                for (int i = 0; i < 34; ++i)
                {
                    double x = w * ((i * .618 + .005 * t) % 1);
                    double y = 250 + 443 * (.5 + .5 * Math.Sin(i * 21 + t * .085));
                    d.DrawEllipse(i % 5 == 0 ? Blush.Brush : Silk.Brush, null, new Point(x, y),
                        2.6 + 2 * Math.Cos(i + .4 * t), 2.2);
                }
            }

            void Night(DrawingContext d)
            {
                d.DrawRectangle(Fade(1.25, 0xFF060B1F, 0xFF10162E, 0xFF1D2451), null, new Rect(0, 0, w, 900));
                double x = w * .63, r = Math.Min(185, w * .23);
                var p = new Point(x, 438);
                d.DrawEllipse(Halo(0xA024E8DC), null, new Point(x - r * .5, 338), 455, 423);
                d.DrawEllipse(Halo(0x95EC497C), null, new Point(x + r * .68, 500), 470, 347);
                Stars(d, (int)(w * .32));
                d.PushTransform(new RotateTransform(-19, x, 438));
                for (int i = 0; i < 3; ++i)
                    d.DrawEllipse(null, i == 2 ? Blush : Ring, p, r * (1.85 + .41 * i), r * (.29 + .051 * i));
                d.Pop();
                var planet = new RadialGradientBrush();
                planet.GradientStops.Add(new GradientStop(C(0xFF060A21), 0));
                planet.GradientStops.Add(new GradientStop(C(0xFF0D1432), .67));
                planet.GradientStops.Add(new GradientStop(C(0xFF174764), .955));
                planet.GradientStops.Add(new GradientStop(C(0xFF69E7E3), 1));
                planet.Freeze();
                d.DrawEllipse(planet, Silk, p, r, r);
                d.PushTransform(new RotateTransform(-19, x, 438));
                d.PushClip(new RectangleGeometry(new Rect(x - 3 * r, 438, r * 6, r)));
                for (int i = 0; i < 3; ++i)
                    d.DrawEllipse(null, i == 2 ? Blush : Wave, p, r * (1.85 + .41 * i), r * (.29 + .051 * i));
                d.Pop();
                d.Pop();
            }

            void Satellites(DrawingContext d, double t)
            {
                double x = w * .63, r = Math.Min(185, w * .23);
                d.PushTransform(new RotateTransform(-19, x, 438));
                for (int i = 0; i < 3; ++i)
                {
                    double a = .32 + i * 2.9 + t * (.081 - .016 * i);
                    double dx = Math.Cos(a) * r * (1.85 + .41 * i), dy = Math.Sin(a) * r * (.29 + .051 * i);
                    if (dy < 0 && dx * dx + dy * dy < r * r) continue;
                    Light(d, x + dx, 438 + dy, i == 2 ? 6.5 : 3.5, i == 2);
                }
                d.Pop();
                for (int i = 0; i < 27; ++i)
                {
                    double sx = w * ((.616 * i + .07) % 1), sy = 460 + 397 * Math.Sin(i * 4.93);
                    if ((sx - x) * (sx - x) + (sy - 438) * (sy - 438) < r * r) continue;
                    Light(d, sx, sy, 1.6 + 1.22 * Math.Sin(.62 * t + i), i % 7 == 0);
                }
            }
        }
    }
}
