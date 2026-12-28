using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacShell
{
    static class ShelfArt
    {
        static Color ColorOf(uint rgb) { return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb); }
        static Brush Solid(uint rgb) { return new SolidColorBrush(ColorOf(rgb)); }
        static Brush Gradient(uint from, uint to, int angle = 90)
        {
            var brush = new LinearGradientBrush(ColorOf(from), ColorOf(to), angle);
            brush.Freeze(); return brush;
        }

        // Draw the small and magnified versions separately on the Dock worker.
        public static BitmapSource[] Icon(bool wallpaper, int rest, int big)
        { return new[] { Icon(wallpaper, rest), Icon(wallpaper, big) }; }
        public static BitmapSource Icon(bool wallpaper, int side)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(side / 100.0, side / 100.0));
                var frame = new RectangleGeometry(new Rect(3.5, 3.5, 93, 93), 21, 21);
                dc.PushClip(frame);
                if (wallpaper)
                {
                    dc.DrawGeometry(Gradient(0x3957C5, 0xF98590), null, frame);
                    dc.DrawEllipse(Gradient(0xFFFABF, 0xFFCE81), null, new Point(66, 35), 14, 14);
                    dc.DrawGeometry(Gradient(0x90FFEC, 0x1F92B4, 105), null,
                        Geometry.Parse("M0 60L28 30Q32 26 36 30L59 58L72 47Q75 44 78 47L100 67V100H0Z"));
                    dc.DrawGeometry(Gradient(0x2E9CDC, 0x232476, 55), null,
                        Geometry.Parse("M0 49Q23 47 42 65Q64 74 100 52V100H0Z"));
                    dc.DrawGeometry(Gradient(0x0F567B, 0x0D244B, 120), null,
                        Geometry.Parse("M0 88Q22 68 50 69Q77 70 100 51V100H0Z"));
                    dc.DrawGeometry(Gradient(0x42FFDA, 0x048AAC, 112), null,
                        Geometry.Parse("M0 66Q35 64 88 100H0Z"));
                    var bird = new Pen(Brushes.White, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawGeometry(null, bird, Geometry.Parse("M24 21Q29 21 32 25Q34 21 41 20"));
                }
                else
                {
                    dc.DrawGeometry(Gradient(0x6196FF, 0x6333DF, 58), null, frame);
                    dc.DrawEllipse(Gradient(0x917CFF, 0x4518AA, 128), null, new Point(83, 78), 61, 44);
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(27, 255, 255, 255)), null, Geometry.Parse("M0 0H100V14Q70 47 0 53Z"));
                    var pad = Geometry.Parse("M14 61C16 47 20 34 29 32Q35 30 42 33H58Q65 30 71 32C80 34 84 47 86 61C90 80 76 81 65 66L61 61H39L35 66C24 81 10 80 14 61Z");
                    dc.PushTransform(new TranslateTransform(0, 3)); dc.DrawGeometry(Solid(0x302284), null, pad); dc.Pop();
                    dc.DrawGeometry(Gradient(0xFFFFFF, 0xD6DCFF), new Pen(Brushes.White, 1), pad);
                    var plus = new Pen(Solid(0x292252), 5.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawLine(plus, new Point(27, 48), new Point(41, 48)); dc.DrawLine(plus, new Point(34, 41), new Point(34, 55));
                    dc.DrawEllipse(Solid(0xE03983), null, new Point(71, 44), 3.9, 3.9);
                    dc.DrawEllipse(Solid(0x2D4BB5), null, new Point(62, 52), 3.9, 3.9);
                    dc.DrawRoundedRectangle(Solid(0xBBBFEF), null, new Rect(46, 37, 8, 3), 1.5, 1.5);
                }
                dc.Pop();
                dc.DrawGeometry(null, new Pen(Theme.Frozen(75, 255, 255, 255), 1.35), frame);
            }
            var result = new RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
            result.Render(visual); result.Freeze(); return result;
        }

        static readonly Brush[] colors = {
            Gradient(0x644DAA, 0x201936, 60), Gradient(0x137F94, 0x112337, 68),
            Gradient(0xBE6350, 0x451B3C, 57), Gradient(0x417ECE, 0x162553, 78),
            Gradient(0xA47334, 0x352132, 66), Gradient(0x318977, 0x182E40, 57)
        };
        public static Brush Backdrop(string id)
        {
            uint n = 0; foreach (var c in id) n = unchecked(n * 31 + c);
            return colors[n % colors.Length];
        }

        // Check offscreen files without allocating or converting their pixels.
        public static bool HasPoster(string file)
        {
            if (!ShelfFiles.Local(file)) return false;
            try
            {
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (stream.Length == 0 || stream.Length > 33554432) return false;
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
                        BitmapCacheOption.OnDemand);
                    return GameCovers.Portrait(decoder.Frames[0]);
                }
            }
            catch { return false; }
        }
        public static BitmapSource Read(string file, string icon, int width, out bool isIcon)
        {
            isIcon = false;
            if (ShelfFiles.Local(file))
            try
            {
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (stream.Length > 0 && stream.Length <= 33554432)
                    {
                        // Decode the first frame only. A library of animated GIFs must
                        // not keep hundreds of animations or file handles alive.
                        var b = new BitmapImage(); b.BeginInit();
                        b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                        b.DecodePixelWidth = Math.Max(96, Math.Min(width, 576)); b.StreamSource = stream; b.EndInit();
                        // Materialise pixels here. A frozen BitmapImage can still do
                        // codec work on first render (notably for GIF previews).
                        if (b.PixelHeight > 4096) return null;
                        var formatted = new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0);
                        var pixels = new WriteableBitmap(formatted);
                        pixels.Freeze(); return pixels;
                    }
                }
            }
            catch { }
            isIcon = true;
            // Some launchers register a standalone .ico whose Shell thumbnail
            // factory returns no icon. Pick its largest embedded image directly.
            if (!string.IsNullOrEmpty(icon) && icon.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
            try
            {
                using (var stream = new FileStream(icon, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (stream.Length <= 8388608)
                    {
                        var frames = new IconBitmapDecoder(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames;
                        var best = frames.OrderByDescending(f => f.PixelWidth).ThenByDescending(f => f.Format.BitsPerPixel).FirstOrDefault();
                        if (best != null) { best.Freeze(); return best; }
                    }
                }
            }
            catch { }
            try { return string.IsNullOrEmpty(icon) ? null : Icons.Load(icon, 128, 4); }
            catch { return null; }
        }
    }
}
