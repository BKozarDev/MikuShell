using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MikuEngine
{
    // A uniform 900-unit canvas preserves circles at any aspect ratio.
    // The static layer is retained. Only the small paths are redrawn.
    internal sealed class Scene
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

        internal Scene(string mode, double width, double height, double t, string scale = "Fill")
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
                    case "Portrait": Portrait(dc, scale); break;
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

        internal void Media(BitmapSource image, MediaPlayer video, int width, int height, string fit, bool mirror = false)
        {
            var rect = Destination(w, 900, width, height, fit);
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

        internal static Rect Destination(double width, double height, double srcWidth, double srcHeight,
            string fit, double focusX = .5, double focusY = .5)
        {
            if (fit == "Stretch") return new Rect(0, 0, width, height);
            bool contain = fit == "Fit";
            double sx = width / srcWidth, sy = height / srcHeight;
            double scale = contain ? Math.Min(sx, sy) : Math.Max(sx, sy);
            double x = srcWidth * scale, y = srcHeight * scale;
            return new Rect((width - x) * (contain ? .5 : focusX), (height - y) * (contain ? .5 : focusY), x, y);
        }

        internal static BitmapSource PortraitImage { get { return portrait.Value; } }
        static readonly Lazy<BitmapSource> portrait = new Lazy<BitmapSource>(() =>
        {
            using (var stream = typeof(Scene).Assembly.GetManifestResourceStream("MikuShell.Portrait"))
            {
                if (stream == null) throw new InvalidOperationException("Missing portrait resource.");
                var image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                image.Freeze();
                return image;
            }
        });

        void Portrait(DrawingContext d, string scale)
        {
            var image = portrait.Value;
            d.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w, 900));
            d.DrawImage(image, Destination(w, 900, image.PixelWidth, image.PixelHeight, scale, .68, .35));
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
