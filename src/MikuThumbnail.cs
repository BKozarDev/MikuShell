using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacShell
{
    internal static class MikuThumbnail
    {
        // Called on a worker. A missing codec or an unavailable file leaves the
        // gallery's placeholder in place. Never open a web page or a media player.
        internal static ImageSource Load(string path, int width, int height)
        {
            if (width < 1 || height < 1 || width > 4096 || height > 4096 || !ShelfFiles.Local(path)) return null;
            try
            {
                path = Path.GetFullPath(path);
                if (!File.Exists(path)) return null;
                BitmapSource frame;
                bool mirror = false;
                switch (Path.GetExtension(path).ToLowerInvariant())
                {
                    case ".png": case ".jpg": case ".jpeg": case ".bmp":
                        frame = Still(path, width, height, out mirror);
                        break;
                    case ".mp4": case ".wmv": case ".mov": case ".mkv": case ".webm":
                        const int thumbnailOnly = 8; // SIIGBF_THUMBNAILONLY, no icon fallback
                        frame = Icons.Load(path, Math.Min(1024, Math.Max(width, height) * 2), thumbnailOnly);
                        break;
                    default: return null;
                }
                if (frame == null || frame.PixelWidth == 0 || frame.PixelHeight == 0) return null;

                // Use pixel dimensions, regardless of any print DPI stored by the camera.
                double scale = Math.Max((double)width / frame.PixelWidth, (double)height / frame.PixelHeight);
                double w = frame.PixelWidth * scale, h = frame.PixelHeight * scale;
                var visual = new DrawingVisual();
                RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
                using (var dc = visual.RenderOpen())
                {
                    if (mirror) dc.PushTransform(new ScaleTransform(-1, 1, width / 2.0, 0));
                    dc.DrawImage(frame, new Rect((width - w) / 2, (height - h) / 2, w, h));
                    if (mirror) dc.Pop();
                }
                var result = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                result.Render(visual);
                result.Freeze();
                return result;
            }
            catch { return null; }
        }

        internal static BitmapSource Still(string path, int width, int height, out bool mirror)
        {
            mirror = false;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation |
                    BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                if (!(decoder is PngBitmapDecoder || decoder is JpegBitmapDecoder || decoder is BmpBitmapDecoder)) return null;
                var frame = decoder.Frames[0];
                int w = frame.PixelWidth, h = frame.PixelHeight;
                if (w < 1 || h < 1 || (long)w * h > 100000000) return null;
                int orientation = 1;
                try
                {
                    var metadata = frame.Metadata as BitmapMetadata;
                    if (metadata != null)
                    {
                        object value = decoder is JpegBitmapDecoder ? metadata.GetQuery("/app1/ifd/{ushort=274}") : null;
                        orientation = Convert.ToInt32(value ?? metadata.GetQuery("System.Photo.Orientation") ?? 1);
                    }
                }
                catch { } // Damaged metadata should not hide a decodable image.
                mirror = orientation == 2 || orientation == 4 || orientation == 5 || orientation == 7;
                bool swap = orientation >= 5 && orientation <= 8;
                int targetW = swap ? height : width, targetH = swap ? width : height;

                // Crop first, so even a wide panorama only needs a small decoded surface.
                int cropW = Math.Min(w, (int)Math.Ceiling((double)h * targetW / targetH));
                int cropH = Math.Min(h, (int)Math.Ceiling((double)w * targetH / targetW));
                stream.Position = 0;
                var image = new BitmapImage();
                image.BeginInit();
                image.StreamSource = stream;
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                image.SourceRect = new Int32Rect((w - cropW) / 2, (h - cropH) / 2, cropW, cropH);
                if (cropW > targetW) image.DecodePixelWidth = targetW;
                if (orientation == 3 || orientation == 4) image.Rotation = Rotation.Rotate180;
                if (orientation == 5 || orientation == 6) image.Rotation = Rotation.Rotate90;
                if (orientation == 7 || orientation == 8) image.Rotation = Rotation.Rotate270;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }
    }
}
