using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MacShell
{
    // Frozen vectors stay sharp at the Dock's fractional scale. They are also available
    // before the app index has loaded and when the desktop client has been uninstalled.
    static class WidgetArt
    {
        static readonly DrawingImage discord = Make(0);
        static readonly DrawingImage telegram = Make(1);
        static readonly DrawingImage spotify = Make(2);
        static readonly DrawingImage yandex = Make(3);
        internal static Image Discord(double size) { return Tile(discord, size); }
        internal static Image Telegram(double size) { return Tile(telegram, size); }
        internal static Image Spotify(double size) { return Tile(spotify, size); }
        internal static Image Yandex(double size) { return Tile(yandex, size); }
        static Image Tile(DrawingImage source, double size)
        {
            return new Image { Source = source, Width = size, Height = size, Stretch = Stretch.Uniform, IsHitTestVisible = false };
        }
        static Brush Gradient(uint a, uint b)
        {
            return new LinearGradientBrush(Color.FromRgb((byte)(a >> 16), (byte)(a >> 8), (byte)a),
                Color.FromRgb((byte)(b >> 16), (byte)(b >> 8), (byte)b), 85);
        }
        static DrawingImage Make(int app)
        {
            var group = new DrawingGroup();
            using (var d = group.Open())
            {
                var paint = app == 0 ? Gradient(0x6876FF, 0x4E56EB) : app == 1 ? Gradient(0x36B8FF, 0x0985D8) : app == 2 ? Gradient(0x27DE72, 0x18B752) : Gradient(0x1C1A17, 0x0C0A08);
                d.DrawRoundedRectangle(paint, null, new Rect(0, 0, 52, 52), 13, 13);
                if (app == 0)
                {
                    d.DrawGeometry(Brushes.White, null, Geometry.Parse(
                        "M 14.1,15.5 Q 18,13.4 21.3,13 L 22.5,15.6 Q 26,15 29.5,15.6 L 30.7,13 " +
                        "Q 34,13.4 37.9,15.5 Q 44,24.2 43.4,33 Q 39.9,36.4 35.1,37.8 L 32.9,34.5 " +
                        "Q 35,33.7 36.4,32.6 L 35.5,31.9 Q 26,36.6 16.5,31.9 L 15.6,32.6 Q 17,33.7 19.1,34.5 " +
                        "L 16.9,37.8 Q 12.1,36.4 8.6,33 Q 8,24.2 14.1,15.5 Z"));
                    foreach (double x in new[] { 19.8, 32.2 })
                        d.DrawEllipse(new SolidColorBrush(Color.FromRgb(89, 99, 244)), null, new Point(x, 26.1), 3.15, 3.65);
                }
                else if (app == 1)
                {
                    d.DrawGeometry(Brushes.White, null, Geometry.Parse(
                        "M 9.3,24.8 Q 24,18.4 39.2,12.3 Q 42.2,11.3 41.7,14.9 L 37.4,37.4 Q 36.7,41 33.8,39.2 " +
                        "L 23.2,31.7 Q 21.8,30.6 23.2,29.2 L 34,19.3 Q 35,18.1 33.3,18.9 L 18.7,28.2 " +
                        "Q 17.4,29 15.8,28.6 L 9.4,26.7 Q 7,25.9 9.3,24.8 Z"));
                }
                else if (app == 3)
                {
                    d.DrawGeometry(new SolidColorBrush(Color.FromRgb(255, 240, 0)), null, Geometry.Parse(
                        "M 46.9,20.1 L 46.9,21.3 L 41,22.3 L 47.3,27.6 L 46.9,28.8 L 39.8,25.6 L 44.9,35.8 L 44.1,36.8 L 37.4,29 " +
                        "L 39,42.7 L 38,43.3 L 33.7,29.5 L 26.2,47.3 L 24.8,47.3 L 28.4,27.8 L 8.7,39 L 7.5,37.8 L 24.6,24 " +
                        "L 4.5,21.7 L 4.5,20.5 L 23.8,18.9 L 9.5,11 L 10.6,9.8 L 26,15.2 L 18.5,5.7 L 19.7,4.9 L 28.8,14 " +
                        "L 29,4.3 L 30.9,4.7 L 33.7,13.4 L 37,7.3 L 38.2,7.9 L 37.4,15 L 42.9,12.4 L 43.7,13.4 L 39.6,18.7 Z"));
                }
                else
                {
                    var pen = new Pen(Brushes.Black, 4.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    d.DrawGeometry(null, pen.Clone(), Geometry.Parse("M 11,18 Q 28,13 42,21"));
                    pen.Thickness = 3.5; d.DrawGeometry(null, pen.Clone(), Geometry.Parse("M 13,26 Q 26,22 39,28.5"));
                    d.DrawGeometry(null, new Pen(Brushes.Black, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                        Geometry.Parse("M 15,33 Q 26,30 36,35.5"));
                }
            }
            var image = new DrawingImage(group); image.Freeze(); return image;
        }
    }
}
