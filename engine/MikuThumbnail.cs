using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MikuEngine
{
    public static class MikuThumbnail
    {
        // Work off the UI thread. Only frozen pixels cross the dispatcher boundary.
        public static ImageSource Load(string path, int width, int height)
        {
            return Load(Catalog.Open(path), width, height);
        }

        public static ImageSource Load(SceneProject project, int width, int height)
        {
            if (project == null || width < 1 || height < 1 || width > 4096 || height > 4096) return null;
            return Render(project.Preview, width, height) ?? Render(project.File, width, height);
        }

        static ImageSource Render(string path, int width, int height)
        {
            if (!Catalog.Local(path)) return null;
            try
            {
                BitmapSource frame;
                bool mirror = false;
                switch (Path.GetExtension(path).ToLowerInvariant())
                {
                    case ".png": case ".jpg": case ".jpeg": case ".bmp": case ".gif":
                        frame = Decode(path, width, height, out mirror, "Fill");
                        break;
                    case ".mp4": case ".wmv": case ".mov": case ".mkv": case ".webm":
                    case ".m4v": case ".avi": case ".webp":
                        frame = ShellFrame(path, Math.Min(1024, Math.Max(width, height) * 2));
                        break;
                    default: return null; // Never navigate to HTML to generate thumbnails.
                }
                if (frame == null || frame.PixelWidth == 0 || frame.PixelHeight == 0) return null;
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

        public static BitmapSource Still(string path, int width, int height, out bool mirror, string scale = "Fill")
        {
            mirror = false;
            if (width < 1 || height < 1 || !Catalog.Local(path)) return null;
            try
            {
                switch (Path.GetExtension(path).ToLowerInvariant())
                {
                    case ".png": case ".jpg": case ".jpeg": case ".bmp": case ".gif":
                        return Decode(path, width, height, out mirror, scale);
                    default: return null;
                }
            }
            catch { return null; }
        }

        static BitmapSource Decode(string path, int width, int height, out bool mirror, string scale)
        {
            mirror = false;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation |
                    BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                if (!(decoder is PngBitmapDecoder || decoder is JpegBitmapDecoder ||
                    decoder is BmpBitmapDecoder || decoder is GifBitmapDecoder)) return null;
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
                int cropW = w, cropH = h;
                if (scale == "Fill")
                {
                    // Crop before resizing. A panorama only needs a small decoded surface.
                    cropW = (int)Math.Min(w, Math.Ceiling((double)h * targetW / targetH));
                    cropH = (int)Math.Min(h, Math.Ceiling((double)w * targetH / targetW));
                }
                stream.Position = 0;
                var image = new BitmapImage();
                image.BeginInit();
                image.StreamSource = stream;
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                image.SourceRect = new Int32Rect((w - cropW) / 2, (h - cropH) / 2, cropW, cropH);
                double sx = (double)targetW / cropW, sy = (double)targetH / cropH;
                double ratio = scale == "Fit" ? Math.Min(sx, sy) : Math.Max(sx, sy);
                if (scale == "Pan") ratio = Math.Min(ratio, 8192.0 / Math.Max(cropW,cropH));
                if (ratio < 1) image.DecodePixelWidth = Math.Max(1, (int)Math.Ceiling(cropW * ratio));
                if (orientation == 3 || orientation == 4) image.Rotation = Rotation.Rotate180;
                if (orientation == 5 || orientation == 6) image.Rotation = Rotation.Rotate90;
                if (orientation == 7 || orientation == 8) image.Rotation = Rotation.Rotate270;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Size { public int Width, Height; }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(Size size, int flags, out IntPtr bitmap);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int SHCreateItemFromParsingName(string name, IntPtr context, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr bitmap);

        internal static BitmapSource ShellFrame(string path, int size)
        {
            const int ThumbnailOnly = 8; // SIIGBF_THUMBNAILONLY. No icon fallback.
            Guid iid = typeof(IShellItemImageFactory).GUID;
            IShellItemImageFactory factory = null;
            IntPtr bitmap = IntPtr.Zero;
            try
            {
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory) != 0 || factory == null) return null;
                var bounds = new Size { Width = size, Height = size };
                if (factory.GetImage(bounds, ThumbnailOnly, out bitmap) != 0 || bitmap == IntPtr.Zero) return null;
                var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero,
                    Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                if (factory != null) Marshal.ReleaseComObject(factory);
            }
        }
    }
}
