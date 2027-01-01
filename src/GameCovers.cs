// Optional cover lookup. Only an installed game title or Steam ID leaves the PC.
// No account, user overrides, executable paths or launch command are part of a request.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JsonObject = System.Collections.Generic.Dictionary<string, object>;

namespace MacShell
{
    sealed class GameCovers
    {
        readonly string folder;
        readonly Func<Uri, CancellationToken, Task<byte[]>> download;
        static readonly SemaphoreSlim lanes = new SemaphoreSlim(2);
        // Serialise aliases of one game through its disk lookup and first save.
        // A fixed set of locks keeps no references to installed titles.
        static readonly SemaphoreSlim[] locks = Enumerable.Range(0, 32).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
        const int MaxBytes = 3 * 1024 * 1024;
        const string Store = "https://storeedgefd.dsx.mp.microsoft.com/v9.0/search?market=US&locale=en-us&deviceFamily=Windows.Desktop&query=";
        const string Steam = "https://store.steampowered.com/api/storesearch/?l=english&cc=US&term=";
        const string Box = "https://static-cdn.jtvnw.net/ttv-boxart/";
        const string Wiki = "https://en.wikipedia.org/api/rest_v1/page/summary/";
        static readonly Lazy<HttpClient> client = new Lazy<HttpClient>(delegate
        {
            var c = new HttpClient(new HttpClientHandler {
                AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
                SslProtocols = System.Security.Authentication.SslProtocols.Tls12,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            }) { Timeout = TimeSpan.FromSeconds(6), MaxResponseContentBufferSize = MaxBytes };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("MacShell/" + UpdateRelease.NameOf(UpdateRelease.Installed) + " (https://github.com/fallenqwe/MacShell)");
            return c;
        });
        public GameCovers(string folder, Func<Uri, CancellationToken, Task<byte[]>> download = null)
        {
            this.folder = folder;
            this.download = download ?? Fetch;
        }
        static async Task<byte[]> Fetch(Uri uri, CancellationToken token)
        {
            using (var reply = await client.Value.GetAsync(uri, token).ConfigureAwait(false))
            {
                if (reply.StatusCode == HttpStatusCode.NotFound || ((int)reply.StatusCode >= 300 && (int)reply.StatusCode < 400)) return null;
                reply.EnsureSuccessStatusCode();
                return await reply.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            }
        }
        async Task<JsonObject> Read(string address, CancellationToken token)
        {
            var data = await download(new Uri(address), token).ConfigureAwait(false);
            if (data == null || data.Length > 1024 * 1024) return null;
            var json = new JavaScriptSerializer { RecursionLimit = 48, MaxJsonLength = 1024 * 1024 };
            return json.DeserializeObject(Encoding.UTF8.GetString(data)) as JsonObject;
        }
        static IEnumerable<JsonObject> Rows(JsonObject data, string name)
        {
            return (ShelfFiles.Value(data, name) as object[] ?? Array.Empty<object>()).OfType<JsonObject>();
        }
        static string MatchKey(string name)
        {
            // Keep numerals, subtitles and edition names. "Portal 2" must never get "Portal".
            return Regex.Replace(name.ToLowerInvariant(), @"[^\p{L}\p{Nd}]+", " ").Trim();
        }
        static string SteamImage(uint id)
        {
            return "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/" + id + "/library_600x900.jpg";
        }
        static string TwitchPoster(string title)
        {
            // Newer categories may have no name alias on the public image CDN.
            string id = MatchKey(title) == "honkai star rail" ? "213930085_IGDB" : Uri.EscapeDataString(title);
            return Box + id + "-450x600.jpg";
        }
        static bool SafeImage(string address, string host, string path)
        {
            Uri u;
            return Uri.TryCreate(address, UriKind.Absolute, out u) && u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort &&
                u.UserInfo.Length == 0 && u.Host == host && u.AbsolutePath.StartsWith(path, StringComparison.Ordinal);
        }
        async Task<string> StorePoster(string title, CancellationToken token)
        {
            var response = await Read(Store + Uri.EscapeDataString(title), token).ConfigureAwait(false);
            var data = ShelfFiles.Value(response, "Payload") as JsonObject;
            string key = MatchKey(title);
            foreach (var game in Rows(data, "SearchResults"))
            {
                if (!ShelfFiles.Get(game, "ProductFamilyName").Equals("games", StringComparison.OrdinalIgnoreCase)) continue;
                string name = MatchKey(ShelfFiles.Get(game, "Title"));
                if (name != key && name != key + " pc") continue;
                foreach (var art in Rows(game, "Images"))
                {
                    var address = ShelfFiles.Get(art, "Url");
                    if (ShelfFiles.Get(art, "ImageType") != "Poster" || !SafeImage(address, "store-images.s-microsoft.com", "/image/")) continue;
                    return new Uri(address).GetLeftPart(UriPartial.Path) + "?w=480&h=720&format=jpg";
                }
            }
            return null;
        }
        async Task<string> SteamPoster(string title, CancellationToken token)
        {
            var data = await Read(Steam + Uri.EscapeDataString(title), token).ConfigureAwait(false);
            string key = MatchKey(title);
            foreach (var game in Rows(data, "items"))
            {
                uint id;
                if (ShelfFiles.Get(game, "type") == "app" && MatchKey(ShelfFiles.Get(game, "name")) == key &&
                    uint.TryParse(Convert.ToString(ShelfFiles.Value(game, "id")), out id) && id > 0) return SteamImage(id);
            }
            return null;
        }
        async Task<string> BoxArt(string title, CancellationToken token)
        {
            var data = await Read(Wiki + Uri.EscapeDataString(title.Replace(' ', '_')), token).ConfigureAwait(false);
            if (MatchKey(ShelfFiles.Get(data, "title")) != MatchKey(title) ||
                !Regex.IsMatch(ShelfFiles.Get(data, "description"), @"\bvideo game\b", RegexOptions.IgnoreCase)) return null;
            var link = ShelfFiles.Get(ShelfFiles.Value(data, "thumbnail") as JsonObject, "source");
            if (!SafeImage(link, "upload.wikimedia.org", "/wikipedia/") && !SafeImage(link, "thumb.wikimedia.org", "/wikipedia/")) return null;
            return new Uri(link).GetLeftPart(UriPartial.Path);
        }
        static BitmapSource Decode(byte[] data)
        {
            if (data == null || data.Length < 32 || data.Length > MaxBytes) return null;
            try
            {
                using (var stream = new MemoryStream(data, false))
                {
                    const BitmapCreateOptions options = BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.DelayCreation;
                    BitmapDecoder decoder;
                    if (data[0] == 0xff && data[1] == 0xd8) decoder = new JpegBitmapDecoder(stream, options, BitmapCacheOption.OnDemand);
                    else if (data[0] == 137 && data[1] == 80) decoder = new PngBitmapDecoder(stream, options, BitmapCacheOption.OnDemand);
                    else return null;
                    var frame = decoder.Frames[0];
                    int w = frame.PixelWidth, h = frame.PixelHeight;
                    if (w < 128 || w > 1500 || h < 92 || w > 3 * h || h > 2 * w || h > 2400) return null;
                    BitmapSource source = frame;
                    if (w > 320) source = new TransformedBitmap(source, new ScaleTransform(320.0 / w, 320.0 / w));
                    var pixels = new WriteableBitmap(new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0));
                    pixels.Freeze(); return pixels;
                }
            }
            catch { return null; }
        }

        string CacheFile(string key)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
                return Path.Combine(folder, BitConverter.ToString(hash).Replace("-", "") + ".cover");
            }
        }
        void Save(string path, byte[] data)
        {
            // Only touch files this cache owns. A zero-length result suppresses repeated
            // searches for a missing poster across scrolls, rescans and restarts.
            // Keep the temporary file on the same volume without extending
            // an already long profile path beyond the Win32 path limit.
            var temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(temp, data ?? Array.Empty<byte>());
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
                long bytes = 0; int count = 0;
                foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*.cover")
                    .Where(f => Regex.IsMatch(f.Name, @"^[A-F0-9]{64}\.cover$")).OrderByDescending(f => f.LastWriteTimeUtc))
                {
                    bytes += f.Length;
                    if (++count > 512 || bytes > 64 * 1024 * 1024) f.Delete();
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            finally { try { File.Delete(temp); } catch { } }
        }
        public static bool Portrait(BitmapSource image)
        {
            return image != null && image.PixelHeight >= 1.12 * image.PixelWidth;
        }
        static string Key(ShelfEntry item, out uint steamId, out string title)
        {
            steamId = 0;
            if (item.Id.StartsWith("steam:", StringComparison.Ordinal)) uint.TryParse(item.Id.Substring(6), out steamId);
            title = (item.Title ?? "").Trim();
            if (Regex.IsMatch(title, @"^World of Warcraft (Public Test( Realm)?|PTR)( \d+)?$", RegexOptions.IgnoreCase))
                title = "World of Warcraft";
            if (steamId == 0 && (title.Length > 120 || title.Any(char.IsControl) || MatchKey(title).Length < 2 ||
                title.IndexOfAny(new[] { '\\', '/', '@', '?', '=' }) >= 0 || Regex.IsMatch(title, @"^[A-Za-z]:"))) return null;
            return steamId == 0 ? "title:" + MatchKey(title) : "steam:" + steamId;
        }
        // Local reads never queue behind a network request. A previous version
        // could save a landscape logo as the final result. Keep using it offline
        // and allow one fresh search for an actual poster when online.
        BitmapSource ReadCache(string key, out bool search)
        {
            search = true;
            foreach (var name in new[] { "poster:" + key, key })
            try
            {
                var file = new FileInfo(CacheFile(name));
                if (!file.Exists || file.Length > MaxBytes) continue;
                var image = file.Length == 0 ? null : Decode(File.ReadAllBytes(file.FullName));
                if (file.Length != 0 && image == null) continue;
                search = !Portrait(image) && (name == key || file.LastWriteTimeUtc <= DateTime.UtcNow.AddDays(-1));
                return image;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }
        public BitmapSource Cached(ShelfEntry item, out bool search)
        {
            search = false;
            var key = Key(item, out _, out _);
            return key == null ? null : ReadCache(key, out search);
        }
        public async Task<BitmapSource> Find(ShelfEntry item, bool online, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            uint steamId; string title;
            var key = Key(item, out steamId, out title);
            if (key == null) return null;
            if (!online) return ReadCache(key, out _);
            var gate = locks[key.GetHashCode() & (locks.Length - 1)];
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await lanes.WaitAsync(token).ConfigureAwait(false);
                try { return await Lookup(key, steamId, title, token).ConfigureAwait(false); }
                finally { lanes.Release(); }
            }
            finally { gate.Release(); }
        }
        async Task<BitmapSource> Lookup(string key, uint steamId, string title, CancellationToken token)
        {
            bool search;
            var best = ReadCache(key, out search);
            if (!search) return best;
            string path = CacheFile("poster:" + key);
            bool failed = false;
            byte[] fallback = null;
            for (int i = 0; i < (steamId != 0 ? 1 : 4); i++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    // No redirects. A missing Twitch category points at a generic 404 image.
                    string url = steamId != 0 ? SteamImage(steamId) :
                        i == 0 ? await StorePoster(title, token).ConfigureAwait(false) :
                        i == 1 ? await SteamPoster(title, token).ConfigureAwait(false) :
                        i == 2 ? TwitchPoster(title) :
                        await BoxArt(title, token).ConfigureAwait(false);
                    if (url == null) continue;
                    token.ThrowIfCancellationRequested();
                    byte[] data = await download(new Uri(url), token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    var picture = Decode(data);
                    if (Portrait(picture)) { Save(path, data); return picture; }
                    if (picture != null && fallback == null) { best = picture; fallback = data; }
                }
                catch (Exception) { token.ThrowIfCancellationRequested(); failed = true; }
            }
            if (fallback != null || (!failed && best == null)) Save(path, fallback);
            return best;
        }
    }
}
