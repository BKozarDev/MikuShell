using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace MacShell
{
    // One opt-in read for all monitors. No shared app socket, chat notifications,
    // prompts, session files or credentials. Only the numeric windows outlive a read.
    internal sealed class CodexLimits : IModule
    {
        internal sealed class Quota
        {
            public int Left, Minutes;
            public long Reset;
            internal string Describe()
            {
                string period = Minutes == 10080 ? "Неделя" : Minutes == 1440 ? "Сутки" :
                    Minutes <= 0 ? "Лимит" : Minutes % 60 == 0 ? (Minutes / 60) + " ч" : Minutes + " мин";
                string time = Reset > 0 ? "   ·   сброс " + DateTimeOffset.FromUnixTimeSeconds(Reset).LocalDateTime
                    .ToString("d MMM, HH:mm", CultureInfo.GetCultureInfo("ru-RU")) : "";
                return period + "   " + Left + "%" + time;
            }
        }

        static CodexLimits current;
        internal static event Action Changed;
        internal static int? Remaining { get; private set; }
        internal static string Details { get; private set; } = "Лимиты Codex";
        internal static void Refresh() { if (current != null) current.Update(); }

        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        DateTime next;
        bool pending;

        public void Start()
        {
            current = this;
            timer.Tick += Tick;
            // Do not access any account in automated builds or --only probes.
            if (Log.Test || Config.Only != null) return;
            timer.Interval = TimeSpan.FromSeconds(2);
            timer.Start();
        }
        public void Stop()
        {
            timer.Stop();
            timer.Tick -= Tick;
            stop.Cancel();
            if (!pending) stop.Dispose();
            if (current != this) return;
            current = null;
            Publish(null, "Лимиты Codex");
        }
        void Tick(object sender, EventArgs args) { Update(); }

        static void Publish(int? remaining, string details)
        {
            Remaining = remaining;
            Details = details;
            var changed = Changed;
            if (changed != null) changed();
        }

        async void Update()
        {
            if (pending || current != this || Log.Test || Config.Only != null || DateTime.UtcNow < next) return;
            pending = true;
            timer.Stop();
            var token = stop.Token;
            var interval = TimeSpan.FromMinutes(5);
            try {
                Publish(Remaining, "Codex   ·   обновление…");
                var windows = await Task.Run(() => Read(token), token);
                if (current != this || token.IsCancellationRequested) return;
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                var valid = windows.Where(q => q.Reset == 0 || q.Reset > now).ToArray();
                if (valid.Length == 0) {
                    interval = TimeSpan.FromMinutes(1);
                    Publish(null, "Лимиты Codex недоступны. Проверьте вход через ChatGPT в Codex.\nНажмите, чтобы обновить.");
                } else {
                    long due = valid.Where(q => q.Reset > now).Select(q => q.Reset - now).DefaultIfEmpty(300).Min();
                    interval = TimeSpan.FromSeconds(Math.Max(15, Math.Min(300, due + 2)));
                    Publish(valid.Min(q => q.Left), "Codex   ·   осталось\n" +
                        string.Join("\n", valid.Select(q => q.Describe())) +
                        "\nПроверено в " + DateTime.Now.ToString("HH:mm") + "   ·   Нажмите, чтобы обновить.");
                }
            } catch (Exception e) {
                // Raw replies, stderr and exception messages never enter the shell log.
                if (current == this && !token.IsCancellationRequested)
                    Publish(null, (e is FileNotFoundException ? "Не найден подписанный клиент Codex." :
                        "Не удалось получить лимиты Codex. Проверьте подключение и вход через ChatGPT.") +
                        "\nНажмите, чтобы обновить.");
            } finally {
                pending = false;
                if (current == this && !token.IsCancellationRequested) {
                    next = DateTime.UtcNow.AddSeconds(10);
                    timer.Interval = interval;
                    timer.Start();
                } else stop.Dispose();
            }
        }

        static object Get(Map map, string name)
        {
            object value;
            return map != null && map.TryGetValue(name, out value) ? value : null;
        }
        static long? Number(Map map, string key)
        {
            object value = Get(map, key);
            return value is int || value is long ? (long?)Convert.ToInt64(value) : null;
        }

        internal static Quota[] Parse(Map result)
        {
            var buckets = Get(result, "rateLimitsByLimitId") as Map;
            var bucket = Get(buckets, "codex") as Map;
            if (bucket == null) {
                bucket = Get(result, "rateLimits") as Map;
                var id = Get(bucket, "limitId") as string;
                if (!string.IsNullOrEmpty(id) && id != "codex") return new Quota[0];
            }
            var list = new List<Quota>();
            foreach (var name in new[] { "primary", "secondary" }) {
                var window = Get(bucket, name) as Map;
                long? used = Number(window, "usedPercent");
                if (!used.HasValue) continue;
                long minutes = Number(window, "windowDurationMins") ?? 0;
                long reset = Number(window, "resetsAt") ?? 0;
                list.Add(new Quota {
                    Left = 100 - (int)Math.Max(0, Math.Min(100, used.Value)),
                    Minutes = minutes > 0 && minutes <= int.MaxValue ? (int)minutes : 0,
                    Reset = reset > 0 && reset < 253402214400L ? reset : 0
                });
            }
            return list.ToArray();
        }

        // Only accept the signed desktop distribution at its per-user install
        // location. Never resolve a script through PATH or the working directory.
        static FileStream Client()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OpenAI", "Codex", "bin");
            if (Directory.Exists(root)) {
                foreach (var dir in new DirectoryInfo(root).GetDirectories().OrderByDescending(d => d.LastWriteTimeUtc)) {
                    FileStream file = null;
                    try {
                        if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        var path = Path.Combine(dir.FullName, "codex.exe");
                        if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) continue;
                        file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                        if (Publisher.Of(file) == "OpenAI OpCo, LLC") return file;
                    } catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    if (file != null) file.Dispose();
                }
            }
            throw new FileNotFoundException();
        }

        static Map Response(Process child, int id, Stopwatch elapsed, CancellationToken token)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 131072, RecursionLimit = 20 };
            for (int i = 0; i < 32; ++i) {
                token.ThrowIfCancellationRequested();
                int left = 15000 - (int)elapsed.ElapsedMilliseconds;
                if (left <= 0) throw new TimeoutException();
                var read = child.StandardOutput.ReadLineAsync();
                if (!read.Wait(left, token)) throw new TimeoutException();
                if (read.Result == null) throw new EndOfStreamException();
                var reply = json.Deserialize<Map>(read.Result);
                if (reply == null || reply.ContainsKey("method") || Number(reply, "id") != id) continue;
                return Get(reply, "result") as Map ?? throw new InvalidDataException();
            }
            throw new InvalidDataException();
        }

        internal static Quota[] Read(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using (var file = Client())
            using (var child = new Process()) {
                child.StartInfo = new ProcessStartInfo(file.Name,
                    "app-server --listen stdio:// --forced-login-method chatgpt -c analytics.enabled=false") {
                    WorkingDirectory = Path.GetDirectoryName(file.Name), UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
                };
                token.ThrowIfCancellationRequested();
                if (!child.Start()) throw new IOException();
                try {
                    var clock = Stopwatch.StartNew();
                    _ = child.StandardError.BaseStream.CopyToAsync(Stream.Null);
                    child.StandardInput.WriteLine(@"{""method"":""initialize"",""id"":1,""params"":{""clientInfo"":{""name"":""mikushell_limits"",""title"":""MikuShell"",""version"":""1.0""}}}");
                    Response(child, 1, clock, token);
                    token.ThrowIfCancellationRequested();
                    child.StandardInput.WriteLine(@"{""method"":""initialized"",""params"":{}}");
                    child.StandardInput.WriteLine(@"{""method"":""account/rateLimits/read"",""id"":2}");
                    return Parse(Response(child, 2, clock, token));
                } finally {
                    try { child.StandardInput.Close(); } catch { }
                    try { if (!child.WaitForExit(1800)) child.Kill(); } catch { }
                }
            }
        }
    }
}
