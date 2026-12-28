using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace MacShell
{
    // Frozen thumbnails can be shared by all Docks. The UI only does a dictionary
    // lookup. File stamps, icon extraction and bitmap decoding belong to an STA worker.
    sealed class ShelfPictures
    {
        public sealed class Picture
        {
            public BitmapSource Image;
            public bool Symbol, Search;
            public long Used, Stamp;
            public long Bytes { get { return Image == null ? 0 : (long)Image.PixelWidth * Image.PixelHeight * 4; } }
        }
        readonly Dictionary<string, Picture> images = new Dictionary<string, Picture>(StringComparer.OrdinalIgnoreCase);
        long bytes, tick;
        public int Count { get { lock (images) return images.Count; } }
        public void Remove(string key)
        {
            lock (images)
            {
                Picture p;
                if (images.TryGetValue(key, out p)) { bytes -= p.Bytes; images.Remove(key); }
            }
        }
        public void Clear() { lock (images) { images.Clear(); bytes = 0; } }
        public static string Key(ShelfEntry item, string file, bool square, bool custom)
        {
            return (square ? "icon|" : custom ? "custom|" : "cover|") + file + "|" + item.Icon + "|" + item.Id;
        }
        public Picture Get(string key)
        {
            lock (images)
            {
                Picture picture;
                if (!images.TryGetValue(key, out picture)) return null;
                picture.Used = ++tick;
                return picture;
            }
        }
        public void Remember(string key, Picture picture, bool background = false)
        {
            if (picture.Image == null) return;
            lock (images)
            {
                Picture old;
                if (images.TryGetValue(key, out old))
                {
                    if (picture.Search && GameCovers.Portrait(old.Image) && old.Stamp == picture.Stamp) return;
                    bytes -= old.Bytes;
                }
                else if (background && (images.Count >= 96 || bytes + picture.Bytes > 36 * 1024 * 1024)) return;
                picture.Used = ++tick; images[key] = picture; bytes += picture.Bytes;
                while (images.Count > 128 || bytes > 40 * 1024 * 1024)
                {
                    var oldest = images.OrderBy(x => x.Value.Used).First();
                    images.Remove(oldest.Key); bytes -= oldest.Value.Bytes;
                }
            }
        }
        static long Stamp(string file)
        {
            if (string.IsNullOrEmpty(file)) return 0;
            try { return File.GetLastWriteTimeUtc(file).Ticks; }
            catch { return 0; }
        }
        public Picture Read(ShelfEntry item, string file, bool square, bool custom, GameCovers covers, int width, bool validate = false)
        {
            var key = Key(item, file, square, custom);
            var previous = Get(key);
            if (previous != null && !validate) return previous;
            long stamp = Stamp(file);
            if (previous != null && previous.Stamp == stamp) return previous;
            if (previous != null) Remove(key);
            var p = new Picture { Stamp = stamp };
            var icon = item.Icon;
            if (square && !string.IsNullOrEmpty(icon))
                p.Image = ShelfArt.Read(null, icon, width, out p.Symbol);
            if (p.Image == null && !string.IsNullOrEmpty(file))
                p.Image = ShelfArt.Read(file, null, width, out p.Symbol);
            if (!square && !custom && covers != null && !GameCovers.Portrait(p.Image))
            {
                var stored = covers.Cached(item, out p.Search);
                if (GameCovers.Portrait(stored) || (stored != null && p.Image == null))
                {
                    p.Image = stored; p.Symbol = false;
                }
            }
            if (p.Image == null && !square && !string.IsNullOrEmpty(icon))
                p.Image = ShelfArt.Read(null, icon, width, out p.Symbol);
            Remember(key, p);
            return Get(key) ?? p;
        }
        // The caller owns the prefs snapshot. Only read local files here, including
        // the disk cache. Keep room for subsequent rows rather than paging through
        // an unbounded collection on each refresh.
        public void Warm(ShelfCatalog catalog, ShelfPrefs prefs, bool square, GameCovers covers, int limit)
        {
            foreach (var item in prefs.Select(catalog.Items, "", false).Take(limit))
            {
                if (catalog.Stop()) return;
                Read(item, item.Cover(prefs), square, prefs.Get(item.Id).Cover != null, covers, 288, true);
            }
        }
    }
}
