// The release feed discovers a version. Only a manifest signed with the
// publisher's pinned key can authorize a download or a restart.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MacShell
{
    sealed class UpdateNotice : Exception
    {
        internal UpdateNotice(string text) : base(text) { }
    }

    sealed class UpdateRelease
    {
        internal const string Web = "https://github.com/fallenqwe/MacShell/releases";
        internal const string Latest = "https://api.github.com/repos/fallenqwe/MacShell/releases/latest";
        internal const int MaxZip = 32 * 1024 * 1024, MaxManifest = 48000;
        internal static readonly Version Installed = typeof(UpdateRelease).Assembly.GetName().Version;
        internal static string NameOf(Version v) { return v.ToString(v.Build > 0 ? 3 : 2); }
        internal readonly Version Version;
        internal readonly int Bytes;
        internal readonly string Sha, Changes;
        internal string Number { get { return NameOf(Version); } }
        internal string ZipName { get { return "MacShell-" + Number + ".zip"; } }
        internal string TagUrl { get { return Web + "/tag/v" + Number; } }
        internal string ZipUrl { get { return Download(Number, ZipName); } }

        internal UpdateRelease(Version version, int bytes, string sha, string changes)
        { Version = version; Bytes = bytes; Sha = sha; Changes = changes; }

        internal static Version ParseVersion(string number)
        {
            Version parsed;
            if (number == null || !Regex.IsMatch(number, @"\A[1-9][0-9]{0,4}\.(?:0|[1-9][0-9]{0,4})(?:\.[1-9][0-9]{0,4})?\z")
                || !Version.TryParse(number, out parsed) || parsed.Major > 65534 || parsed.Minor > 65534 || parsed.Build > 65534)
                throw Invalid();
            return new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), 0);
        }

        internal static string Resource(string name)
        {
            using (var r = new StreamReader(typeof(UpdateRelease).Assembly.GetManifestResourceStream(name), Encoding.UTF8))
                return r.ReadToEnd().Replace("\r\n", "\n");
        }

        internal static readonly string LocalNotes = ReadNotes();
        static string ReadNotes()
        {
            string history = Resource("MacShell.Changes");
            var match = Regex.Match(history, @"(?ms)^## " + Regex.Escape(NameOf(Installed)) + @" [^\n]*\n(.*?)(?=^## |\z)");
            return match.Success ? match.Groups[1].Value.Trim() : "История версий доступна на GitHub.";
        }

        internal static string Hash(byte[] data)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        static Dictionary<string, object> Object(string text)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 256 * 1024, RecursionLimit = 16 };
            var data = json.DeserializeObject(text) as Dictionary<string, object>;
            if (data == null) throw Invalid();
            return data;
        }
        static T Get<T>(Dictionary<string, object> d, string key)
        {
            object value;
            if (d == null || !d.TryGetValue(key, out value) || !(value is T)) throw Invalid();
            return (T)value;
        }
        internal static UpdateNotice Invalid() { return new UpdateNotice("Проверка выпуска не пройдена. Установка отменена."); }

        internal static UpdateRelease Verify(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > MaxManifest) throw Invalid();
            var data = Object(json);
            string number = Get<string>(data, "version"), sha = Get<string>(data, "sha256"), notes = Get<string>(data, "changes");
            int size = Get<int>(data, "bytes");
            Version version = ParseVersion(number);
            if (size < 1 || size > MaxZip || !Regex.IsMatch(sha, @"\A[0-9a-f]{64}\z")
                || notes.Length == 0 || notes.Length > 6000 || notes.Any(c => char.IsControl(c) && c != '\n')) throw Invalid();
            var signature = Convert.FromBase64String(Get<string>(data, "signature"));
            var body = Encoding.UTF8.GetBytes(string.Join("\n", "MacShell/1", number, size.ToString(CultureInfo.InvariantCulture), sha, notes));
            using (var rsa = new RSACryptoServiceProvider(new CspParameters(24) { Flags = CspProviderFlags.CreateEphemeralKey }))
            {
                rsa.ImportCspBlob(Convert.FromBase64String(Resource("MacShell.UpdateKey")));
                if (!rsa.PublicOnly || rsa.KeySize != 3072 || !rsa.VerifyData(body, "SHA256", signature)) throw Invalid();
            }
            return new UpdateRelease(version, size, sha, notes);
        }

        internal void CheckBytes(byte[] archive)
        {
            if (archive == null || archive.Length != Bytes || Hash(archive) != Sha)
                throw new UpdateNotice("Архив повреждён. Загрузите обновление заново.");
        }

        static string Download(string version, string file) { return Web + "/download/v" + version + "/" + file; }

        // Do not use target_commitish, URLs or HTML from the response as commands.
        // Reconstruct the two exact asset URLs under the original repository.
        internal static string FindManifest(string json, Version installed, out Version target, out string digest, out int size)
        {
            var feed = Object(json);
            string tag = Get<string>(feed, "tag_name");
            if (!tag.StartsWith("v", StringComparison.Ordinal) || Get<bool>(feed, "draft") || Get<bool>(feed, "prerelease")) throw Invalid();
            string number = tag.Substring(1);
            target = ParseVersion(number);
            digest = null; size = 0;
            if (target <= installed) return null;
            if (Get<string>(feed, "html_url") != Web + "/tag/" + tag) throw Invalid();
            string zip = "MacShell-" + number + ".zip", manifest = "MacShell-" + number + ".update.json";
            int archives = 0, signatures = 0;
            foreach (object value in Get<object[]>(feed, "assets"))
            {
                var asset = value as Dictionary<string, object>;
                string name = Get<string>(asset, "name");
                if (name != zip && name != manifest) continue;
                if (Get<string>(asset, "browser_download_url") != Download(number, name) || Get<string>(asset, "state") != "uploaded") throw Invalid();
                int count = Get<int>(asset, "size");
                if (name == zip)
                {
                    size = count; archives++;
                    string hash = Get<string>(asset, "digest");
                    if (size < 1 || size > MaxZip || !Regex.IsMatch(hash, @"\Asha256:[a-f0-9]{64}\z")) throw Invalid();
                    digest = hash.Substring(7);
                }
                else { if (count < 1 || count > MaxManifest) throw Invalid(); signatures++; }
            }
            if (archives != 1 || signatures != 1)
                throw new UpdateNotice("В выпуске нет подписанного пакета. Откройте страницу выпусков на GitHub.");
            return Download(number, manifest);
        }

        internal static bool Cdn(Uri location)
        {
            if (location == null || !location.IsAbsoluteUri || location.Scheme != Uri.UriSchemeHttps ||
                !location.IsDefaultPort || !string.IsNullOrEmpty(location.UserInfo)) return false;
            return location.Host == "release-assets.githubusercontent.com" || location.Host == "objects.githubusercontent.com"
                || location.Host == "github-releases.githubusercontent.com";
        }
    }

    sealed class UpdateClient : IDisposable
    {
        readonly HttpClient client;
        internal UpdateClient() : this(new HttpClientHandler {
            AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
            SslProtocols = System.Security.Authentication.SslProtocols.Tls12
        }) { }
        internal UpdateClient(HttpMessageHandler handler)
        {
            client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MacShell/" + UpdateRelease.NameOf(UpdateRelease.Installed));
        }
        public void Dispose() { client.Dispose(); }

        async Task<byte[]> Read(string address, int limit, Action<int> progress, CancellationToken cancel)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(limit > 1024 * 1024 ? 120 : 22));
                var token = timeout.Token;
                try
                {
                    for (int hop = 0; hop < 3; hop++)
                    {
                        using (var reply = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                        {
                            int code = (int)reply.StatusCode;
                            if (code >= 300 && code < 400)
                            {
                                var next = reply.Headers.Location;
                                if (address == UpdateRelease.Latest || !UpdateRelease.Cdn(next)) throw UpdateRelease.Invalid();
                                address = next.AbsoluteUri;
                                continue;
                            }
                            if (code == 429 || code == 403) throw new UpdateNotice("GitHub ограничил запросы. Повторите проверку позже.");
                            if (code != 200) throw new UpdateNotice("Выпуск сейчас недоступен. Попробуйте позже.");
                            if (reply.Content.Headers.ContentLength > limit) throw UpdateRelease.Invalid();
                            using (var source = await reply.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            using (token.Register(() => source.Dispose()))
                            using (var data = new MemoryStream())
                            {
                                var buffer = new byte[65536]; int read, last = -1;
                                while ((read = await source.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) > 0)
                                {
                                    if (data.Length + read > limit) throw UpdateRelease.Invalid();
                                    data.Write(buffer, 0, read);
                                    int percent = (int)(100 * data.Length / limit);
                                    if (percent != last) { last = percent; progress?.Invoke(percent); }
                                }
                                token.ThrowIfCancellationRequested();
                                return data.ToArray();
                            }
                        }
                    }
                    throw UpdateRelease.Invalid();
                }
                catch (Exception) when (timeout.IsCancellationRequested)
                {
                    cancel.ThrowIfCancellationRequested();
                    throw new UpdateNotice("GitHub долго не отвечает. Попробуйте ещё раз.");
                }
            }
        }

        internal async Task<string> Check(Version installed, CancellationToken cancel)
        {
            string json = Encoding.UTF8.GetString(await Read(UpdateRelease.Latest, 256 * 1024, null, cancel).ConfigureAwait(false));
            Version next; string digest; int size;
            string link = UpdateRelease.FindManifest(json, installed, out next, out digest, out size);
            if (link == null) return "";
            string text = Encoding.UTF8.GetString(await Read(link, UpdateRelease.MaxManifest, null, cancel).ConfigureAwait(false));
            var release = UpdateRelease.Verify(text);
            if (next != release.Version || digest != release.Sha || size != release.Bytes) throw UpdateRelease.Invalid();
            return text;
        }

        internal async Task<byte[]> Download(UpdateRelease release, Action<int> progress, CancellationToken cancel)
        {
            var bytes = await Read(release.ZipUrl, release.Bytes, progress, cancel).ConfigureAwait(false);
            release.CheckBytes(bytes);
            return bytes;
        }
    }
}
