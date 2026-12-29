// Standalone .NET Framework 4.8 / x64 renderer. No shell dependency or browser profile sharing.
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace MikuEngine
{
    /// <summary>One local wallpaper. All methods belong to the parent's WPF dispatcher.</summary>
    public sealed class MikuWeb : IDisposable
    {
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly IntPtr parent;
        readonly string file;
        readonly Action<string> report;
        int width = 1, height = 1, fps, volume;
        int widthPercent = 100, heightPercent = 100, offsetX, offsetY;
        string fit = "cover";
        bool paused, disposed;
        IPage page;
        public bool IsReady { get; private set; }
        public string LastError { get; private set; }

        [StructLayout(LayoutKind.Sequential)] struct Bounds { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out Bounds rect);

        public MikuWeb(IntPtr parent, string file, int fps, Action<string> onError)
        {
            if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA) throw new InvalidOperationException("WebView2 needs an STA dispatcher.");
            this.parent = parent; this.file = file; report = onError;
            SetFps(fps);
            Bounds r;
            if (GetClientRect(parent, out r)) Resize(r.Right, r.Bottom);
            ui.BeginInvoke(new Action(Open));
        }

        async void Open()
        {
            if (disposed) return;
            try
            {
                Bounds r;
                if (parent == IntPtr.Zero || !GetClientRect(parent, out r)) throw new ArgumentException("Invalid parent.");
                var source = new Source(file);
                string loader = Loader.Prepare();
                if (disposed) return;
                page = CreatePage(this, source, loader);
                await page.Open();
            }
            catch (Exception e) { Fail("Не удалось запустить WebView2. Проверьте локальный файл и установленную среду Edge WebView2.", e); }
        }

        // Delay binding the optional managed SDK until its embedded assembly resolver is ready.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static IPage CreatePage(MikuWeb host, Source source, string loader) { return new Page(host, source, loader); }

        void Fail(string error, Exception reason = null)
        {
            if (disposed || LastError != null) return;
            IsReady = false;
            LastError = error + (reason == null ? "" : " 0x" + reason.GetBaseException().HResult.ToString("X8"));
            // Don't close the controller inside a COM callback.
            ui.BeginInvoke(new Action(delegate
            {
                if (disposed) return;
                Dispose();
                if (report != null) report(LastError);
            }));
        }

        public void Resize(int width, int height)
        {
            ui.VerifyAccess();
            this.width = Math.Max(width, 1); this.height = Math.Max(height, 1);
            if (page != null) page.Resize();
        }
        public void SetFit(string value)
        {
            ui.VerifyAccess();
            fit = value == "Stretch" ? "fill" : value == "Fit" ? "contain" : "cover";
            if (IsReady) page.Apply();
        }
        public void SetTransform(int widthPercent, int heightPercent, int offsetX, int offsetY)
        {
            ui.VerifyAccess();
            this.widthPercent = Math.Max(10, Math.Min(300, widthPercent));
            this.heightPercent = Math.Max(10, Math.Min(300, heightPercent));
            this.offsetX = Math.Max(-100, Math.Min(100, offsetX));
            this.offsetY = Math.Max(-100, Math.Min(100, offsetY));
            if (IsReady) page.Apply();
        }
        public void SetVolume(int percent)
        {
            ui.VerifyAccess();
            volume = Math.Max(0, Math.Min(100, percent));
            if (IsReady) page.Apply();
        }
        public void SetFps(int fps)
        {
            ui.VerifyAccess();
            this.fps = Math.Max(1, Math.Min(240, fps));
            if (IsReady) page.Apply();
        }
        public void Pause(bool paused)
        {
            ui.VerifyAccess();
            this.paused = paused;
            if (IsReady) page.Apply();
        }
        public void Dispose()
        {
            ui.VerifyAccess();
            if (disposed) return;
            disposed = true; IsReady = false;
            if (page != null) { page.Dispose(); page = null; }
        }

        interface IPage : IDisposable
        {
            Task Open();
            void Resize();
            void Apply();
#if MIKU_WEB_TEST
            Task<string> Inspect(string expression);
#endif
        }
#if MIKU_WEB_TEST
        internal Task<string> Inspect(string expression) { return page.Inspect(expression); }
#endif

        static class Loader
        {
            const string CoreHash = "E0D7CE1A7CD11F5BA3CA15986EEF8FEE405B40B72AA69D0FA98030BAA910B9E7";
            const string LoaderHash = "AAB9CEDC175F7C4173A864E4D8B5708CCDE7A2BD5FD07EA7365E85944E6AAFF3";
            const string NativeName = "WebView2Loader.dll";
            static readonly object gate = new object();
            static string ready;
            static Assembly managed;

            internal static byte[] Resource(string file)
            {
                using (var data = typeof(MikuWeb).Assembly.GetManifestResourceStream("MikuWeb." + file))
                using (var buffer = new MemoryStream())
                {
                    if (data == null) throw new FileNotFoundException(file);
                    data.CopyTo(buffer); return buffer.ToArray();
                }
            }
            static byte[] Verify(byte[] bytes, string expected)
            {
                using (var hash = SHA256.Create())
                    if (BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "") != expected) throw new InvalidDataException();
                return bytes;
            }
            internal static string Prepare()
            {
                lock (gate)
                {
                    if (ready != null) return ready;
                    if (!Environment.Is64BitProcess) throw new PlatformNotSupportedException();
                    var cache = Path.Combine(Path.GetTempPath(), "MikuEngine", "WebView2-1.0.4402.50-x64");
                    Directory.CreateDirectory(cache);
                    var dll = Path.Combine(cache, NativeName);
                    if (!File.Exists(dll))
                    {
                        var temp = Path.Combine(cache, Guid.NewGuid().ToString("N") + ".tmp");
                        try
                        {
                            File.WriteAllBytes(temp, Verify(Resource(NativeName), LoaderHash));
                            try { File.Move(temp, dll); } catch (IOException) { if (!File.Exists(dll)) throw; }
                        }
                        finally { if (File.Exists(temp)) File.Delete(temp); }
                    }
                    Verify(File.ReadAllBytes(dll), LoaderHash);
                    managed = Assembly.Load(Verify(Resource("Microsoft.Web.WebView2.Core.dll"), CoreHash));
                    AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                    return ready = cache;
                }
            }
            static Assembly Resolve(object sender, ResolveEventArgs e)
            {
                return string.Equals(e.Name, managed.FullName, StringComparison.OrdinalIgnoreCase) ? managed : null;
            }
        }

        // An isolated synthetic HTTPS origin, served entirely by WebResourceRequested. No loopback listener,
        // file:// navigation, virtual mapping of the whole drive, or fall-through to the network.
        sealed class Source
        {
            const string Policy = "default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
                "img-src 'self' data: blob:; media-src 'self' data: blob:; font-src 'self' data:; connect-src 'self'; " +
                "object-src 'none'; frame-src 'none'; worker-src 'none'; frame-ancestors 'none'; form-action 'none'; base-uri 'none'; " +
                "sandbox allow-scripts allow-same-origin";
            const string Headers = "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n" +
                "X-DNS-Prefetch-Control: off\r\nContent-Security-Policy: " + Policy;
            readonly string origin = "https://" + Guid.NewGuid().ToString("N") + ".miku.invalid/";
            readonly string root, entry, file;
            public readonly bool Html, Video;
            public string Url { get { return origin + entry; } }

            public Source(string path)
            {
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) throw new InvalidDataException();
                file = Path.GetFullPath(path);
                if (file.StartsWith(@"\\") || file.IndexOf(':', 2) != -1 || new DriveInfo(Path.GetPathRoot(file)).DriveType == DriveType.Network)
                    throw new InvalidDataException();
                root = Path.GetDirectoryName(file).TrimEnd('\\') + "\\";
                string type = Mime(file);
                Html = type == "text/html";
                Video = type != null && type.StartsWith("video/", StringComparison.Ordinal);
                if (!Html && !Video && (type == null || !type.StartsWith("image/", StringComparison.Ordinal))) throw new InvalidDataException();
                entry = Html ? Uri.EscapeDataString(Path.GetFileName(file)) : "index.html";
                if (!SafePath(file)) throw new InvalidDataException();
            }

            bool SafePath(string path)
            {
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return false;
                for (string p = path; p != null; p = Path.GetDirectoryName(p))
                    if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return false;
                return true;
            }

            public bool IsEntry(string uri)
            {
                return uri != null && string.Equals(uri.Split('#')[0], Url, StringComparison.OrdinalIgnoreCase);
            }

            public CoreWebView2WebResourceResponse Respond(CoreWebView2Environment env, CoreWebView2WebResourceRequest request)
            {
                Uri url;
                if (request.Method != "GET" || !request.Uri.StartsWith(origin, StringComparison.OrdinalIgnoreCase) ||
                    !Uri.TryCreate(request.Uri, UriKind.Absolute, out url))
                    return env.CreateWebResourceResponse(null, 403, "Forbidden", Headers);
                var relative = Uri.UnescapeDataString(url.AbsolutePath.Substring(1));
                if (!Html && relative == entry)
                {
                    string element = Video ? "<video id=file muted autoplay playsinline loop preload=auto src=asset></video>" : "<img id=file src=asset>";
                    var data = Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><style>body{margin:0;background:black;overflow:hidden}" +
                        "#file,#still{position:absolute;inset:0;width:100%;height:100%;object-fit:cover}</style>" + element + "<canvas hidden id=still></canvas>");
                    return env.CreateWebResourceResponse(new MemoryStream(data), 200, "OK", Headers + "\r\nContent-Type: text/html; charset=utf-8");
                }
                string local = null;
                if (!Html) { if (relative == "asset") local = file; }
                else if (!relative.Contains("\\") && !relative.Contains(":") && !relative.Split('/').Any(s => s == "" || s.StartsWith(".") || s.EndsWith(" ") || s.EndsWith(".")))
                    local = Path.GetFullPath(Path.Combine(root, relative.Replace('/', '\\')));
                string mime = local == null ? null : Mime(local);
                if (mime == null || !SafePath(local)) return env.CreateWebResourceResponse(null, 404, "Not Found", Headers);
                var length = new FileInfo(local).Length;
                long start = 0, end = length - 1;
                var headers = Headers + "\r\nContent-Type: " + mime + "\r\nAccept-Ranges: bytes";
                bool partial = request.Headers.Contains("Range");
                if (partial)
                {
                    if (!Range(request.Headers.GetHeader("Range"), length, out start, out end))
                        return env.CreateWebResourceResponse(null, 416, "Range Not Satisfiable", headers + "\r\nContent-Range: bytes */" + length);
                    headers += "\r\nContent-Range: bytes " + start + "-" + end + "/" + length;
                }
                var size = end - start + 1;
                return env.CreateWebResourceResponse(new Part(local, start, size), partial ? 206 : 200, partial ? "Partial Content" : "OK",
                    headers + "\r\nContent-Length: " + size);
            }

            internal static bool Range(string raw, long length, out long start, out long end)
            {
                start = 0; end = length - 1;
                if (raw == null || !raw.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)) return false;
                string[] pair = raw.Substring(6).Split('-');
                if (pair.Length != 2) return false;
                if (pair[0].Length == 0)
                {
                    long n;
                    if (!long.TryParse(pair[1], out n) || n <= 0) return false;
                    start = Math.Max(0, length - n);
                }
                else if (!long.TryParse(pair[0], out start) || (pair[1].Length > 0 && !long.TryParse(pair[1], out end))) return false;
                end = Math.Min(end, length - 1);
                return start >= 0 && start <= end;
            }

            static string Mime(string path)
            {
                switch (Path.GetExtension(path).ToLowerInvariant())
                {
                    case ".htm": case ".html": return "text/html";
                    case ".css": return "text/css";
                    case ".js": case ".mjs": return "text/javascript";
                    case ".json": return "application/json";
                    case ".glsl": case ".vert": case ".frag": return "text/plain";
                    case ".png": return "image/png";
                    case ".jpg": case ".jpeg": return "image/jpeg";
                    case ".avif": return "image/avif";
                    case ".svg": return "image/svg+xml";
                    case ".webp": return "image/webp";
                    case ".gif": return "image/gif";
                    case ".woff": return "font/woff";
                    case ".woff2": return "font/woff2";
                    case ".ttf": return "font/ttf";
                    case ".otf": return "font/otf";
                    case ".m4v": case ".mp4": return "video/mp4";
                    case ".webm": return "video/webm";
                    case ".mov": return "video/quicktime";
                    case ".mkv": return "video/x-matroska";
                    case ".avi": return "video/x-msvideo";
                    default: return null;
                }
            }

            // The Chromium media pipeline may seek and abandon a range at any time. Release file handles
            // on every read instead of relying on a COM stream being collected after the wallpaper changes.
            sealed class Part : Stream
            {
                readonly string path;
                readonly long offset, length;
                long cursor;
                public Part(string path, long offset, long length) { this.path = path; this.offset = offset; this.length = length; }
                public override bool CanRead { get { return true; } }
                public override bool CanWrite { get { return false; } }
                public override bool CanSeek { get { return true; } }
                public override long Length { get { return length; } }
                public override long Position { get { return cursor; } set { Seek(value, SeekOrigin.Begin); } }
                public override long Seek(long n, SeekOrigin origin)
                {
                    var position = checked(n + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? cursor : length));
                    if (position < 0) throw new IOException();
                    return cursor = position;
                }
                public override int Read(byte[] data, int index, int count)
                {
                    if (cursor >= length) return 0;
                    using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                    {
                        input.Position = offset + cursor;
                        int n = input.Read(data, index, (int)Math.Min(count, length - cursor));
                        cursor += n; return n;
                    }
                }
                public override void Flush() { }
                public override void SetLength(long value) { throw new NotSupportedException(); }
                public override void Write(byte[] data, int index, int count) { throw new NotSupportedException(); }
            }
        }

        sealed class Page : IPage
        {
            // A viewport-sized object-fit:cover element would discard pixels before
            // panning. Size the box to the full fitted source instead. Viewport
            // units keep both live media and paused frames correct on resize.
            const string Placement = @"
(() => {
    const media = __MEDIA__;
    let rule;
    Object.defineProperty(window, '__mikuPlace', { value: (fit, w, h, x, y) => {
        const dx = x + 'vw', dy = y + 'vh', sx = w / 100, sy = h / 100;
        if (!media) {
            // Keep the author's own transforms and remove our overrides on reset.
            if (w === 100 && h === 100 && !x && !y) {
                if (rule) rule.remove();
                return;
            }
            if (!rule) rule = document.createElement('style');
            rule.textContent = ':root{overflow:hidden!important;transform-origin:50vw 50vh!important;' +
                'translate:' + dx + ' ' + dy + '!important;scale:' + sx + ' ' + sy + '!important}';
            if (!rule.isConnected) (document.head || document.documentElement).append(rule);
            return;
        }
        const file = document.getElementById('file');
        const ratio = (file.videoWidth || file.naturalWidth) / (file.videoHeight || file.naturalHeight);
        const op = fit === 'cover' ? 'max' : 'min';
        const stretch = fit === 'fill' || !Number.isFinite(ratio) || ratio <= 0;
        for (const element of [file, document.getElementById('still')]) {
            const style = element.style;
            style.width = stretch ? '100vw' : op + '(100vw,' + 100 * ratio + 'vh)';
            style.height = stretch ? '100vh' : op + '(100vh,' + 100 / ratio + 'vw)';
            style.left = style.top = '50%';
            style.transform = 'translate(-50%,-50%) translate(' + dx + ',' + dy + ') scale(' + sx + ',' + sy + ')';
        }
    }});
})();";
            static bool configured;
            static readonly string profile = Path.Combine(Path.GetTempPath(), "MikuEngine", "PrivateWeb");
            readonly MikuWeb host;
            readonly Source source;
            CoreWebView2Environment env;
            CoreWebView2Controller controller;
            CoreWebView2 web;
            bool closed, applying, dirty, frozen;

            public Page(MikuWeb owner, Source data, string loader)
            {
                host = owner; source = data;
                if (!configured)
                {
                    CoreWebView2Environment.SetLoaderDllFolderPath(loader);
                    configured = true;
                }
            }

            public async Task Open()
            {
                var options = new CoreWebView2EnvironmentOptions
                {
                    AdditionalBrowserArguments = "--disable-background-networking --disable-sync --no-pings --disable-quic " +
                        "--host-resolver-rules=\"MAP * ~NOTFOUND\" --autoplay-policy=no-user-gesture-required " +
                        "--force-webrtc-ip-handling-policy=disable_non_proxied_udp",
                    AllowSingleSignOnUsingOSPrimaryAccount = false,
                    AreBrowserExtensionsEnabled = false
                };
                env = await CoreWebView2Environment.CreateAsync(null, profile, options);
                if (closed) return;
                if (!string.Equals(Path.GetFullPath(env.UserDataFolder).TrimEnd('\\'), Path.GetFullPath(profile).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Unexpected browser profile.");
                var settings = env.CreateCoreWebView2ControllerOptions();
                settings.IsInPrivateModeEnabled = true;
                var created = await env.CreateCoreWebView2ControllerAsync(host.parent, settings);
                if (closed) { created.Close(); return; }
                controller = created;
                web = controller.CoreWebView2;
                controller.AllowExternalDrop = false;
                controller.DefaultBackgroundColor = Color.FromArgb(7, 20, 27);
                web.IsMuted = true;
                Resize();
                var s = web.Settings;
                s.AreHostObjectsAllowed = s.IsWebMessageEnabled = s.AreDefaultScriptDialogsEnabled = false;
                s.AreDefaultContextMenusEnabled = s.AreDevToolsEnabled = s.AreBrowserAcceleratorKeysEnabled = false;
                s.IsGeneralAutofillEnabled = s.IsPasswordAutosaveEnabled = s.IsPinchZoomEnabled = false;
                s.IsSwipeNavigationEnabled = s.IsBuiltInErrorPageEnabled = s.IsStatusBarEnabled = s.IsZoomControlEnabled = false;
                web.NavigationStarting += (sender, e) => { if (!source.IsEntry(e.Uri)) e.Cancel = true; };
                web.FrameNavigationStarting += (sender, e) => e.Cancel = true;
                web.NewWindowRequested += (sender, e) => e.Handled = true;
                web.LaunchingExternalUriScheme += (sender, e) => e.Cancel = true;
                web.DownloadStarting += (sender, e) => { e.Cancel = true; e.Handled = true; };
                web.PermissionRequested += (sender, e) =>
                {
                    e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; e.Handled = true;
                };
                web.ClientCertificateRequested += (sender, e) => { e.Cancel = true; e.Handled = true; };
                web.BasicAuthenticationRequested += (sender, e) => e.Cancel = true;
                web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
                web.WebResourceRequested += Resource;
                web.ProcessFailed += (sender, e) =>
                {
                    if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited ||
                        e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                        host.Fail("Процесс WebView2 остановился.");
                };
                web.NavigationCompleted += Complete;
                string script = (Encoding.UTF8.GetString(Loader.Resource("player.js")) + Placement)
                    .Replace("__FPS__", host.fps.ToString(CultureInfo.InvariantCulture)).Replace("__MEDIA__", source.Html ? "false" : "true");
                await web.AddScriptToExecuteOnDocumentCreatedAsync(script);
                if (closed) return;
                controller.IsVisible = true;
                web.Navigate(source.Url);
            }

            void Resource(object sender, CoreWebView2WebResourceRequestedEventArgs e)
            {
                try { e.Response = source.Respond(env, e.Request); }
                catch { e.Response = env.CreateWebResourceResponse(null, 403, "Forbidden", "Cache-Control: no-store"); }
            }

            void Complete(object sender, CoreWebView2NavigationCompletedEventArgs e)
            {
                if (closed || host.LastError != null) return;
                if (!e.IsSuccess)
                {
                    if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                        host.Fail("Не удалось открыть страницу обоев.");
                    return;
                }
                // A native callback can arrive on the STA without a synchronization context.
                host.ui.BeginInvoke(new Action(VerifyPage));
            }

            async void VerifyPage()
            {
                try
                {
                    if (closed || host.LastError != null) return;
                    if (!source.IsEntry(web.Source)) return;
                    if (!source.Html)
                    {
                        string check = source.Video ? "f.error?-1:f.readyState>=2&&f.videoWidth>0?1:0" : "f.complete?(f.naturalWidth?1:-1):0";
                        bool decoded = false;
                        for (int i = 0; i < 120 && !closed; ++i)
                        {
                            string result = await web.ExecuteScriptAsync("(()=>{const f=document.getElementById('file');return " + check + "})()");
                            if (closed) return;
                            if (result == "1") { decoded = true; break; }
                            if (result == "-1") break;
                            await Task.Delay(100);
                        }
                        if (closed) return;
                        if (!decoded) { host.Fail("WebView2 не смог декодировать этот файл. Проверьте контейнер и кодек."); return; }
                    }
                    host.IsReady = true;
                    Apply();
                }
                catch (Exception error) { if (!closed) host.Fail("Не удалось загрузить обои.", error); }
            }

            public void Resize()
            {
                if (controller == null || closed) return;
                try { controller.Bounds = new Rectangle(0, 0, host.width, host.height); controller.NotifyParentWindowPositionChanged(); }
                catch (Exception e) { host.Fail("Не удалось изменить размер фона.", e); }
            }

            public void Apply()
            {
                if (closed || dirty) return;
                dirty = true;
                if (!applying) host.ui.BeginInvoke(new Action(ApplyOnDispatcher));
            }

            async void ApplyOnDispatcher()
            {
                if (closed || applying) return;
                applying = true;
                try
                {
                    while (dirty && !closed)
                    {
                        dirty = false;
                        bool paused = host.paused;
                        int volume = source.Video ? host.volume : 0;
                        web.IsMuted = true;
                        if (frozen)
                        {
                            await web.CallDevToolsProtocolMethodAsync("Page.setWebLifecycleState", "{\"state\":\"active\"}");
                            if (closed) return;
                            // Chromium thaws into a hidden lifecycle state until the host republishes visibility.
                            controller.IsVisible = false;
                            controller.IsVisible = true;
                            frozen = false;
                        }
                        string script = string.Format(CultureInfo.InvariantCulture,
                            "window.__mikuApply({0},{1},'{2}',{3});window.__mikuPlace('{2}',{4},{5},{6},{7})",
                            paused ? "true" : "false", host.fps, host.fit, volume,
                            host.widthPercent, host.heightPercent, host.offsetX, host.offsetY);
                        await web.ExecuteScriptAsync(script);
                        if (closed) return;
                        web.IsMuted = paused || volume == 0;
                        if (paused && !dirty)
                        {
                            // The visible last frame stays on the monitor. rAF/media/CSS are already paused
                            // even if a future runtime declines the extra lifecycle optimization.
                            try
                            {
                                await web.CallDevToolsProtocolMethodAsync("Page.setWebLifecycleState", "{\"state\":\"frozen\"}");
                                frozen = true;
                            }
                            catch (COMException) { }
                        }
                    }
                }
                catch (Exception e) { if (!closed) host.Fail("Не удалось применить параметры фона.", e); }
                finally { applying = false; }
            }

#if MIKU_WEB_TEST
            public Task<string> Inspect(string expression) { return web.ExecuteScriptAsync(expression); }
#endif
            public void Dispose()
            {
                if (closed) return;
                closed = true;
                var view = controller;
                try { if (web != null) { web.IsMuted = true; web.Stop(); } } catch { }
                try { if (view != null) view.Close(); } catch { }
                controller = null; web = null;
            }
        }
    }
}
