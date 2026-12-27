using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacShell
{
    // Avatar and server downloads never run on the RPC thread. Keep a small memory cache,
    // coalesce identical requests and let voice participants jump ahead of the server rail.
    static class DiscordFaces
    {
        const int Limit = 192, Parallel = 4;
        sealed class Entry
        {
            public ImageSource Picture;
            public DateTime Until;
        }
        static readonly Dictionary<string, Entry> known = new Dictionary<string, Entry>();
        static readonly Queue<string> order = new Queue<string>();
        static readonly Dictionary<string, List<WeakReference<Border>>> waiting = new Dictionary<string, List<WeakReference<Border>>>();
        static readonly Queue<string> people = new Queue<string>(), servers = new Queue<string>();
        static int running;
        static readonly Regex allowed = new Regex(@"\A/(?:icons/[0-9]{1,22}/[a-zA-Z0-9_-]{1,80}|avatars/[0-9]{1,22}/[a-zA-Z0-9_-]{1,80}|guilds/[0-9]{1,22}/users/[0-9]{1,22}/avatars/[a-zA-Z0-9_-]{1,80}|embed/avatars/[0-5])\.(?:png|gif|webp|jpe?g|avif)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        internal static string Address(string value)
        {
            Uri uri;
            if (string.IsNullOrEmpty(value) || value.Length > 2048 || !Uri.TryCreate(value, UriKind.Absolute, out uri) ||
                uri.Scheme != "https" || uri.UserInfo.Length != 0 || !uri.IsDefaultPort ||
                (uri.Host != "cdn.discordapp.com" && uri.Host != "media.discordapp.net") || !allowed.IsMatch(uri.AbsolutePath)) return null;
            return "https://cdn.discordapp.com" + uri.AbsolutePath.Substring(0, uri.AbsolutePath.LastIndexOf('.')) + ".png?size=128";
        }
        static ImageSource Read(string address)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var q = (HttpWebRequest)WebRequest.Create(address);
            q.UserAgent = "MacShell/1.3"; q.Timeout = q.ReadWriteTimeout = 5000;
            q.AllowAutoRedirect = false;
            q.ServicePoint.ConnectionLimit = Math.Max(q.ServicePoint.ConnectionLimit, Parallel);
            using (var a = (HttpWebResponse)q.GetResponse())
            using (var s = a.GetResponseStream())
            using (var m = new MemoryStream())
            {
                const int limit = 2000000;
                if (a.StatusCode != HttpStatusCode.OK || a.ContentLength > limit) return null;
                var b = new byte[16384]; int n;
                while ((n = s.Read(b, 0, b.Length)) > 0)
                {
                    if (m.Length + n > limit) return null;
                    m.Write(b, 0, n);
                }
                m.Position = 0;
                var p = new BitmapImage();
                p.BeginInit(); p.CacheOption = BitmapCacheOption.OnLoad; p.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                p.DecodePixelWidth = 128; p.StreamSource = m; p.EndInit(); p.Freeze(); return p;
            }
        }
        static bool Cached(Border tile, string key)
        {
            Entry hit;
            if (!known.TryGetValue(key, out hit) || hit.Until < DateTime.UtcNow) return false;
            Paint(tile, hit.Picture); return true;
        }
        static void Ask(Border tile, string key)
        {
            if (Cached(tile, key)) return;
            var owner = new WeakReference<Border>(tile); List<WeakReference<Border>> all;
            if (waiting.TryGetValue(key, out all)) { all.Add(owner); return; }
            if (waiting.Count >= 512) return;
            waiting.Add(key, new List<WeakReference<Border>> { owner });
            (key.Contains("/icons/") ? servers : people).Enqueue(key);
            Next(tile.Dispatcher);
        }
        static void Next(Dispatcher ui)
        {
            while (running < Parallel && (people.Count != 0 || servers.Count != 0))
            {
                string key = (people.Count > 0 ? people : servers).Dequeue();
                if (!waiting[key].Any(r => { Border b; return r.TryGetTarget(out b) && b.IsLoaded; })) { waiting.Remove(key); continue; }
                running++;
                Task.Run(delegate
                {
                    ImageSource photo = null; int pause = 30;
                    try { photo = Read(key); }
                    catch (WebException e)
                    {
                        using (var response = e.Response as HttpWebResponse)
                        {
                            if (response != null && response.StatusCode == HttpStatusCode.NotFound) pause = 300;
                        }
                    }
                    catch (Exception e) { Log.Write("discord picture: " + e.GetType().Name); }
                    ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                    {
                        running--; Remember(key, photo, pause);
                        var slots = waiting[key]; waiting.Remove(key);
                        if (photo != null) foreach (var r in slots) { Border b; if (r.TryGetTarget(out b)) Paint(b, photo); }
                        Next(ui);
                    }));
                });
            }
        }
        internal static void Remember(string key, ImageSource pic, int retry = 30)
        {
            if (!known.ContainsKey(key))
            {
                if (order.Count >= Limit) known.Remove(order.Dequeue());
                order.Enqueue(key);
            }
            known[key] = new Entry { Picture = pic, Until = pic == null ? DateTime.UtcNow.AddSeconds(retry) : DateTime.MaxValue };
        }
        static void Paint(Border b, ImageSource pic)
        {
            if (pic == null) return;
            var brush = new ImageBrush(pic) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            brush.Freeze(); b.Child = null; b.Background = brush;
        }
        static readonly Brush[] colors =
        {
            Theme.Frozen(255, 85, 97, 213), Theme.Frozen(255, 158, 75, 176), Theme.Frozen(255, 15, 123, 145),
            Theme.Frozen(255, 178, 83, 54), Theme.Frozen(255, 36, 116, 90), Theme.Frozen(255, 150, 61, 97)
        };
        internal static Border Tile(string name, string url, double size, double radius)
        {
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius) };
            var key = Address(url);
            if (key != null && Cached(b, key) && b.Background != null) return b;
            var title = (name ?? "").Trim();
            string initials = string.Concat(title.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries)
                .Take(size >= 30 ? 2 : 1).Select(w => StringInfo.GetNextTextElement(w))).ToUpperInvariant();
            var t = new ChatLabel(initials.Length == 0 ? "?" : initials, Math.Round(size * .4), FontWeights.SemiBold, Brushes.White)
                { HorizontalAlignment = HorizontalAlignment.Center };
            b.Background = colors[(title.GetHashCode() & int.MaxValue) % colors.Length]; b.Child = t;
            if (key != null) b.Loaded += delegate { Ask(b, key); };
            return b;
        }
    }
}
