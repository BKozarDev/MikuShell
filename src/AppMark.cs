using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacShell
{
    // The executable icon is the single source for both processes, the Dock worker and the bars.
    static class AppMark
    {
        internal static readonly BitmapSource Source = Read();
        static BitmapSource Read()
        {
            IntPtr handle = IntPtr.Zero;
            try
            {
                uint id;
                if (DockNative.PrivateExtractIcons(Startup.Exe, 0, 256, 256, out handle, out id, 1, 0) != 1 || handle == IntPtr.Zero)
                    throw new InvalidOperationException("No executable icon");
                return Copy(handle);
            }
            catch (Exception e)
            {
                Log.Error("app icon", e);
                return Copy(System.Drawing.SystemIcons.Application.Handle);
            }
            finally { if (handle != IntPtr.Zero) DockNative.DestroyIcon(handle); }
        }
        static BitmapSource Copy(IntPtr handle)
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var bitmap = new CachedBitmap(source, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            bitmap.Freeze();
            return bitmap;
        }
        internal static Image Image(double size)
        {
            var icon = new Image { Width = size, Height = size, Source = Source, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            return icon;
        }
    }
}
