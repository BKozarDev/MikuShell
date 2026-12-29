using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacShell
{
    // Imported artwork only. Keep a bounded, immutable set of WPF bitmaps.
    // No paths, decoders, archive entries or source streams escape Decode.
    internal sealed class MikuFrames
    {
        internal BitmapSource[] Frames;
        internal int[] Durations; // Milliseconds.
        internal bool FacesLeft;
        internal BitmapSource Sitting;
        internal Dictionary<int,BitmapSource> Poses = new Dictionary<int,BitmapSource>();
        const int MaxSide = 1024, MaxFile = 32 * 1024 * 1024;
        const BitmapCreateOptions Options = BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile;

        internal static MikuFrames Decode(byte[] data)
        {
            if (data == null || data.Length < 8 || data.Length > MaxFile) throw new InvalidDataException();
            if (data[0] == 'P' && data[1] == 'K' && data[2] == 3 && data[3] == 4) return Shimeji(data);
            if (data[0] == 'G' && data[1] == 'I' && data[2] == 'F' && data[3] == '8' &&
                (data[4] == '7' || data[4] == '9') && data[5] == 'a') return Gif(data);
            var sheet = Png(data, true);
            int side = sheet.PixelHeight, count = sheet.PixelWidth / side;
            var result = new MikuFrames { Frames = new BitmapSource[count], Durations = new int[count] };
            for (int i = 0; i < count; ++i)
            {
                var frame = new CroppedBitmap(sheet, new Int32Rect(i * side, 0, side, side));
                frame.Freeze();
                result.Frames[i] = frame;
                result.Durations[i] = 100;
            }
            return result;
        }

        static BitmapSource Bitmap(int width, int height, int[] pixels)
        {
            var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
            image.Freeze();
            return image;
        }

        static int[] ReadPixels(BitmapSource image, int w, int h)
        {
            if (image.PixelWidth != w || image.PixelHeight != h) throw new InvalidDataException();
            var pixels = new int[w * h];
            new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0).CopyPixels(pixels, w * 4, 0);
            return pixels;
        }

        static int BigEndian(byte[] bytes, int i)
        {
            return bytes[i] << 24 | bytes[i+1] << 16 | bytes[i+2] << 8 | bytes[i+3];
        }
        static BitmapSource Png(byte[] bytes, bool strip)
        {
            // Validate the IHDR dimensions before calling a native image codec.
            if (bytes.Length < 33 || (uint)BigEndian(bytes,0) != 0x89504E47 || BigEndian(bytes,4) != 0x0D0A1A0A ||
                BigEndian(bytes,8) != 13 || BigEndian(bytes,12) != 0x49484452) throw new InvalidDataException();
            int w = BigEndian(bytes,16), h = BigEndian(bytes,20);
            if (strip) {
                if (h < 16 || h > 512 || w < 2 * h || w > 24 * h || w % h != 0) throw new InvalidDataException();
            } else if (w < 1 || w > MaxSide || h < 1 || h > MaxSide) throw new InvalidDataException();
            using (var input = new MemoryStream(bytes,false))
            {
                var decoder = new PngBitmapDecoder(input, Options, BitmapCacheOption.None);
                return Bitmap(w,h,ReadPixels(decoder.Frames[0], w,h));
            }
        }

        static BitmapSource Sprite(ZipArchiveEntry entry, ref int pixelsLeft)
        {
            if (entry.Length < 33 || entry.Length > 6 * 1024 * 1024) throw new InvalidDataException();
            using (var input = entry.Open())
            using (var reader = new BinaryReader(input))
            {
                var file = reader.ReadBytes((int)entry.Length);
                if (file.Length != entry.Length || input.ReadByte() != -1) throw new InvalidDataException();
                var bitmap = Png(file,false);
                pixelsLeft -= bitmap.PixelWidth * bitmap.PixelHeight;
                if (pixelsLeft < 0) throw new InvalidDataException();
                return bitmap;
            }
        }
        static MikuFrames Shimeji(byte[] bytes)
        {
            // Read numbered PNGs from one set. Ignore scripts, JARs, XML and all other files.
            using (var input = new MemoryStream(bytes,false))
            using (var zip = new ZipArchive(input, ZipArchiveMode.Read))
            {
                if (zip.Entries.Count > 4096) throw new InvalidDataException();
                var entries = new Dictionary<int,ZipArchiveEntry>();
                long totalBytes = 0;
                string folder = null;
                foreach (var item in zip.Entries)
                {
                    string path = item.FullName.Replace('\\','/');
                    int split = path.LastIndexOf('/') + 1;
                    string name = path.Substring(split).ToLowerInvariant();
                    if ((name.Length != 10 && name.Length != 11) || !name.StartsWith("shime",StringComparison.Ordinal) ||
                        !name.EndsWith(".png",StringComparison.Ordinal) || name[5] < '1' || name[5] > '9') continue;
                    int id = name[5] - '0';
                    if (name.Length == 11) {
                        if (name[6] < '0' || name[6] > '9') continue;
                        id = 10 * id + (name[6] - '0');
                    }
                    if (id > 55) continue;
                    string prefix = path.Substring(0,split);
                    if (path.Length > 1024 || path.IndexOf(':') >= 0 || path.IndexOf('\0') >= 0 ||
                        path.StartsWith("/") || path.Contains("//") || ("/" + prefix).Contains("/../") ||
                        (folder != null && !string.Equals(folder,prefix,StringComparison.OrdinalIgnoreCase)) ||
                        entries.ContainsKey(id) || item.Length < 33 || item.Length > 6 * 1024 * 1024 ||
                        (totalBytes += item.Length) > 64 * 1024 * 1024) throw new InvalidDataException();
                    folder = prefix;
                    entries.Add(id,item);
                }
                if (!entries.ContainsKey(1) || !entries.ContainsKey(2) || !entries.ContainsKey(3)) throw new InvalidDataException();
                var result = new MikuFrames { Durations = new [] { 100,100,100,100 }, FacesLeft = true };
                int pixelsLeft = 16 * 1024 * 1024;
                foreach (var pair in entries) result.Poses.Add(pair.Key,Sprite(pair.Value,ref pixelsLeft));
                var poses = result.Poses;
                result.Frames = new [] { poses[1], poses[2], poses[1], poses[3] };
                poses.TryGetValue(11,out result.Sitting);
                return result;
            }
        }

        sealed class Patch
        {
            public int X, Y, W, H, Delay, Disposal;
        }
        // GIF's logical screen can be much larger than the compressed rectangles.
        // Bound total output pixels and frame count before WIC sees the file.
        static void Skip(BinaryReader reader, int length)
        {
            var input = reader.BaseStream;
            if (length > input.Length - input.Position) throw new InvalidDataException();
            input.Position += length;
        }
        static void SkipBlocks(BinaryReader reader)
        {
            int size;
            while ((size = reader.ReadByte()) != 0) Skip(reader,size);
        }
        static MikuFrames Gif(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes, false))
            using (var r = new BinaryReader(stream))
            {
                Skip(r,6);
                int width = r.ReadUInt16(), height = r.ReadUInt16();
                if (width < 1 || height < 1 || width > MaxSide || height > MaxSide) throw new InvalidDataException();
                int flags = r.ReadByte(), index = r.ReadByte(), background = 0;
                Skip(r,1);
                if ((flags & 128) != 0) {
                    int colors = 2 << (flags & 7);
                    for (int i=0; i<colors; i++) {
                        int rgb = r.ReadByte() << 16 | r.ReadByte() << 8 | r.ReadByte();
                        if (i == index) background = rgb | unchecked((int)0xff000000);
                    }
                }
                var patches = new List<Patch>();
                var next = new Patch();
                bool transparent = false;
                int kind;
                while ((kind = r.ReadByte()) != 0x3b)
                {
                    if (kind == 0x21) {
                        if (r.ReadByte() != 0xf9) { SkipBlocks(r); continue; }
                        if (r.ReadByte() != 4) throw new InvalidDataException();
                        int control = r.ReadByte();
                        transparent |= (control & 1) != 0;
                        next.Disposal = (control >> 2) & 7;
                        next.Delay = r.ReadUInt16() * 10;
                        Skip(r,1);
                        if (r.ReadByte() != 0) throw new InvalidDataException();
                        continue;
                    }
                    if (kind != 0x2c || patches.Count >= 180 || (patches.Count+1) * width * height > 16 * 1024 * 1024)
                        throw new InvalidDataException();
                    next.X = r.ReadUInt16(); next.Y = r.ReadUInt16();
                    next.W = r.ReadUInt16(); next.H = r.ReadUInt16();
                    if (next.W < 1 || next.H < 1 || next.X + next.W > width || next.Y + next.H > height)
                        throw new InvalidDataException();
                    int local = r.ReadByte();
                    if ((local & 128) != 0) Skip(r, 3 * (2 << (local & 7)));
                    Skip(r,1); // LZW minimum code size
                    SkipBlocks(r);
                    patches.Add(next);
                    next = new Patch();
                }
                if (patches.Count < 2) throw new InvalidDataException();
                stream.Position = 0;
                var decoder = new GifBitmapDecoder(stream, Options, BitmapCacheOption.None);
                if (decoder.Frames.Count != patches.Count) throw new InvalidDataException();
                var result = new MikuFrames { Frames = new BitmapSource[patches.Count], Durations = new int[patches.Count] };
                if (transparent) background = 0;
                var canvas = new int[width * height];
                if (background != 0) for (int i=0; i<canvas.Length; ++i) canvas[i] = background;
                for (int i=0; i<patches.Count; ++i)
                {
                    var p = patches[i];
                    var source = ReadPixels(decoder.Frames[i], p.W, p.H);
                    // Restore-previous paints to a copy. Restore-background clears only the descriptor rectangle.
                    var display = p.Disposal == 3 ? (int[])canvas.Clone() : canvas;
                    for (int y=0, n=0; y<p.H; ++y) {
                        int offset = (p.Y + y) * width + p.X;
                        for (int x=0; x<p.W; ++x, ++n)
                            if ((source[n] >> 24) != 0) display[offset+x] = source[n];
                    }
                    result.Frames[i] = Bitmap(width,height,display);
                    result.Durations[i] = p.Delay == 0 ? 100 : p.Delay;
                    if (p.Disposal == 2)
                        for (int y=0; y<p.H; ++y) {
                            int offset = (p.Y + y) * width + p.X;
                            for (int x=0; x<p.W; ++x) canvas[offset+x] = background;
                        }
                }
                return result;
            }
        }
    }
}
