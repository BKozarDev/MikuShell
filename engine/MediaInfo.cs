using System;
using System.IO;

namespace MikuEngine
{
    internal static class MediaInfo
    {
        const uint Moov = 0x6D6F6F76, Trak = 0x7472616B, Mdia = 0x6D646961, Hdlr = 0x68646C72;
        const uint Video = 0x76696465, Sound = 0x736F756E;
        static readonly uint[] Route = { Moov, Trak, Mdia, Hdlr };

        // Only inspect local ISO/QuickTime track headers. Unknown formats and
        // incomplete files must not be presented as confirmed silent videos.
        internal static bool? Audio(string path)
        {
            try {
                if (!Catalog.Local(path)) return null;
                switch (Path.GetExtension(path).ToLowerInvariant()) {
                    case ".mp4": case ".mov": case ".m4v": break;
                    default: return null;
                }
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, 512, FileOptions.RandomAccess))
                using (var input = new BinaryReader(file)) {
                    int budget = 1024;
                    bool video = false, audio = false;
                    if (!Scan(input, file.Length, 0, ref budget, ref video, ref audio)) return null;
                    if (audio) return true;
                    if (video) return false;
                }
            } catch (Exception) { }
            return null;
        }

        static uint Read32(BinaryReader input)
        {
            return ((uint)input.ReadByte() << 24) | ((uint)input.ReadByte() << 16)
                | ((uint)input.ReadByte() << 8) | input.ReadByte();
        }

        // Depth is bounded by the four named boxes. Skip every other payload,
        // including the media data, even when it precedes the movie metadata.
        static bool Scan(BinaryReader input, long end, int depth, ref int budget,
            ref bool video, ref bool audio)
        {
            var file = input.BaseStream;
            bool found = false;
            while (file.Position < end) {
                long start = file.Position;
                if (--budget < 0 || end - start < 8) return false;
                long size = Read32(input);
                uint type = Read32(input);
                if (size == 1) {
                    if (end - start < 16) return false;
                    size = ((long)Read32(input) << 32) | Read32(input);
                } else if (size == 0) size = end - start;
                if (size < file.Position - start || size > end - start) return false;
                long next = start + size;
                if (type == Route[depth]) {
                    found = true;
                    if (type == Hdlr) {
                        if (next - file.Position < 12) return false;
                        file.Position += 8; // version, flags, pre-defined
                        uint handler = Read32(input);
                        video |= handler == Video;
                        audio |= handler == Sound;
                    } else if (!Scan(input, next, depth + 1, ref budget, ref video, ref audio)) return false;
                    if (type == Moov) return true;
                }
                if (file.Position != next) file.Position = next;
            }
            return found;
        }
    }
}
