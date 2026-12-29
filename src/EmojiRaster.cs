using System;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacShell
{
    // WPF's glyph runs are monochrome. Ask DirectWrite to shape one complete emoji
    // sequence and Direct2D to draw its colour layers into a small transparent WIC bitmap.
    // The only font involved is the system font. No emoji pack or network dependency.
    sealed class EmojiRaster : IDisposable
    {
        internal const int Size = 64; internal const float Em = 51;
        [StructLayout(LayoutKind.Sequential)] struct Target
        {
            public int Type, Format, Alpha; public float DpiX, DpiY; public int Usage, Level;
        }
        [StructLayout(LayoutKind.Sequential)] struct Four { public float X, Y, Z, W; }
        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid cls, IntPtr outer, int context, ref Guid id, out IntPtr obj);
        [DllImport("d2d1.dll")] static extern int D2D1CreateFactory(int type, ref Guid id, IntPtr options, out IntPtr factory);
        [DllImport("dwrite.dll")] static extern int DWriteCreateFactory(int type, ref Guid id, out IntPtr factory);

        // Slots follow the Windows SDK interfaces IWICImagingFactory, IWICBitmapSource,
        // ID2D1Factory, ID2D1RenderTarget, IDWriteFactory and IDWriteTextFormat.
        delegate int CreateBitmap(IntPtr self, int w, int h, ref Guid format, int cache, out IntPtr bitmap);
        delegate int CopyPixels(IntPtr self, IntPtr area, int stride, int length, [Out] byte[] data);
        delegate int CreateTarget(IntPtr self, IntPtr bitmap, ref Target props, out IntPtr surface);
        delegate int CreateBrush(IntPtr self, ref Four color, IntPtr props, out IntPtr brush);
        delegate int CreateFormat(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string family, IntPtr collection,
            int weight, int style, int stretch, float em, [MarshalAs(UnmanagedType.LPWStr)] string culture, out IntPtr format);
        delegate int Align(IntPtr self, int value);
        delegate void Begin(IntPtr self);
        delegate void Clear(IntPtr self, IntPtr color);
        delegate void Draw(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string text, int length, IntPtr format,
            ref Four area, IntPtr ink, int options, int measuring);
        delegate int End(IntPtr self, IntPtr tag1, IntPtr tag2);
        static T Method<T>(IntPtr obj, int slot)
        {
            return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size));
        }
        static void Check(int hr) { Marshal.ThrowExceptionForHR(hr); }

        IntPtr wic = IntPtr.Zero, image = IntPtr.Zero, d2d = IntPtr.Zero, target = IntPtr.Zero,
            dw = IntPtr.Zero, format = IntPtr.Zero, ink = IntPtr.Zero;
        readonly byte[] pixels = new byte[Size * Size * 4];
        internal EmojiRaster()
        {
            try
            {
                var cls = new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a");
                var id = new Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70");
                Check(CoCreateInstance(ref cls, IntPtr.Zero, 1, ref id, out wic));
                var bgra = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc910");
                Check(Method<CreateBitmap>(wic, 17)(wic, Size, Size, ref bgra, 1, out image));
                id = new Guid("06152247-6f50-465a-9245-118bfd3b6007");
                Check(D2D1CreateFactory(0, ref id, IntPtr.Zero, out d2d));
                var props = new Target { Format = 87, Alpha = 1, DpiX = 96, DpiY = 96 };
                Check(Method<CreateTarget>(d2d, 13)(d2d, image, ref props, out target));
                id = new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
                Check(DWriteCreateFactory(0, ref id, out dw));
                Check(Method<CreateFormat>(dw, 15)(dw, "Segoe UI Emoji", IntPtr.Zero, 400, 0, 5, Em, "ru-RU", out format));
                Check(Method<Align>(format, 3)(format, 2)); // centre
                Check(Method<Align>(format, 4)(format, 2));
                Check(Method<Align>(format, 5)(format, 1)); // no wrap
                var white = new Four { X = 1, Y = 1, Z = 1, W = 1 };
                Check(Method<CreateBrush>(target, 8)(target, ref white, IntPtr.Zero, out ink));
            }
            catch { Dispose(); throw; }
        }
        internal BitmapSource Render(string sequence)
        {
            var box = new Four { Z = Size, W = Size };
            Method<Begin>(target, 48)(target);
            Method<Clear>(target, 47)(target, IntPtr.Zero);
            Method<Draw>(target, 27)(target, sequence, sequence.Length, format, ref box, ink, 4, 0); // ENABLE_COLOR_FONT
            Check(Method<End>(target, 49)(target, IntPtr.Zero, IntPtr.Zero));
            Check(Method<CopyPixels>(image, 7)(image, IntPtr.Zero, Size * 4, pixels.Length, pixels));
            // Some symbol fonts supply only a white outline. Keep native, theme-aware
            // text for those, and for unsupported sequences.
            for (int i = 0; i < pixels.Length; i += 4)
                if (pixels[i + 3] > 80 && (pixels[i] != pixels[i + 2] || pixels[i] != pixels[i + 1]))
                {
                    var source = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Pbgra32, null, pixels, Size * 4);
                    source.Freeze(); return source;
                }
            return null;
        }
        static void Release(ref IntPtr p)
        {
            if (p == IntPtr.Zero) return;
            Marshal.Release(p); p = IntPtr.Zero;
        }
        public void Dispose()
        {
            Release(ref ink); Release(ref format); Release(ref dw); Release(ref target); Release(ref d2d); Release(ref image); Release(ref wic);
        }
    }
}
