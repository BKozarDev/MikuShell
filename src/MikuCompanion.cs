// Optional local companion. Only fixed event codes and a short, deliberately submitted
// phrase travel over the user-scoped pipe. No web listener, transcript tailing or audio capture.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace MacShell
{
    static partial class MikuCompanion
    {
        const int MaxPhrase = 180, MaxBytes = MaxPhrase * 4 + 16;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        static readonly string Exe = typeof(MikuCompanion).Assembly.Location;
        static string Profile { get { return Log.Test ? Path.Combine(Log.Dir, "test-profile") : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } }
        static string HookPath
        {
            get
            {
                var root = Log.Test ? null : Environment.GetEnvironmentVariable("CODEX_HOME");
                return Path.Combine(string.IsNullOrWhiteSpace(root) ? Path.Combine(Profile, ".codex") : root, "hooks.json");
            }
        }
        static string SkillPath { get { return Path.Combine(Profile, ".agents", "skills", "mikushell-say", "SKILL.md"); } }
        static string Option(string key) { return Path.Combine(Log.Dir, "companion-" + key + ".on"); }
        static bool Enabled(string key) { return File.Exists(Option(key)); }
        static void Set(string key, bool enabled)
        {
            if (enabled) Exchange.Write(Option(key), "1", false);
            else File.Delete(Option(key));
        }

        // The shell decides what to show. The CLI can't launch the shell, change its settings or run arbitrary actions.
        internal static bool TryCommand(string[] args, out int code)
        {
            code = 2;
            if(args.Length==1 && args[0]=="--miku-sing") { code=WriteSong(); return true; }
            if (args.Length == 0 || (args[0] != "--miku-say" && args[0] != "--miku-event" && args[0] != "--miku-self-test")) return false;
            try
            {
                if (args[0] == "--miku-self-test") { code = SelfTest(); return true; }
                string message;
                if (args[0] == "--miku-say" && args.Length == 1)
                {
                    using (var input = Console.OpenStandardInput()) message = "say " + Read(input).Trim();
                }
                else if (args[0] == "--miku-event" && args.Length == 2 && States.Contains(args[1]))
                {
                    // Notification hooks are advisory. Neither a muted voice nor an offline shell
                    // should become a failed hook (or affect a pending approval).
                    try { Send(PipeName(), args[1]); } catch (IOException) { } catch (TimeoutException) { }
                    code = 0; return true;
                }
                else return true;
                if (!Valid(message)) return true;
                code = Send(PipeName(), message);
            }
            catch (InvalidDataException) { code = 2; }
            catch (DecoderFallbackException) { code = 2; }
            catch { code = 3; }
            return true;
        }

        static bool Valid(string s)
        {
            return s == "silence" || s=="clip-preview" || s=="clip-ask" || s=="clip-done" || s=="clip-approval" ||
                s == "refresh" || s == "score" || s == "done" || s == "ask" || s == "approval" || s == "preview" ||
                (s.StartsWith("say ", StringComparison.Ordinal) && s.Length <= MaxPhrase + 4 &&
                !string.IsNullOrWhiteSpace(s.Substring(4)) && !s.Any(char.IsControl));
        }

        static string Read(Stream stream)
        {
            var data = new byte[MaxBytes + 1];
            int total = 0, n;
            while ((n = stream.Read(data, total, data.Length - total)) > 0)
            {
                if ((total += n) > MaxBytes) throw new InvalidDataException();
            }
            return Utf8.GetString(data, 0, total);
        }

        static string PipeName()
        {
            using (var user = WindowsIdentity.GetCurrent())
            using (var self = Process.GetCurrentProcess())
                return "MikuShell.Chibi." + user.User.Value + "." + self.SessionId + (Log.Test ? ".test." + new DirectoryInfo(Log.Dir).Name : "");
        }

        static NamedPipeServerStream CreatePipe(string name)
        {
            var acl = new PipeSecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            using (var user = WindowsIdentity.GetCurrent())
                acl.AddAccessRule(new PipeAccessRule(user.User, PipeAccessRights.FullControl, AccessControlType.Allow));
            return new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Message, PipeOptions.Asynchronous, 1024, 1024, acl);
        }

        static int Send(string name, string message)
        {
            using (var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification))
            {
                client.Connect(700);
                var bytes = Utf8.GetBytes(message);
                using (var timeout = new Timer(_ => client.Dispose(), null, 1800, Timeout.Infinite))
                {
                    client.Write(bytes, 0, bytes.Length);
                    int answer = client.ReadByte();
                    return answer >= 0 && answer <= 5 ? answer : 3;
                }
            }
        }

        static int Receive(NamedPipeServerStream pipe, Func<string, int> submit)
        {
            var bytes = new byte[MaxBytes];
            int count = pipe.Read(bytes, 0, bytes.Length);
            if (count == 0 || !pipe.IsMessageComplete) return 2;
            string msg = Utf8.GetString(bytes, 0, count);
            return Valid(msg) ? submit(msg) : 2;
        }

        static Dispatcher ui;
        static volatile bool running;
        static volatile NamedPipeServerStream active;
        static Window popup;
        static dynamic speech;
        static DateTime last;
        static string lastKind;
        static bool lastFromToast;

        internal static void Start()
        {
            if (running) return;
            ui = Dispatcher.CurrentDispatcher;
            running = true;
            Task.Run((Func<Task>)Listen);
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplays;
            Shell.FullscreenChanged += Position;
            Shell.DisplaysChanged += Position;
            ApplyPlay(); Position();
        }

        static async Task Listen()
        {
            while (running)
            {
                try
                {
                    using (var pipe = CreatePipe(PipeName()))
                    {
                        active = pipe;
                        if (!running) break;
                        await pipe.WaitForConnectionAsync().ConfigureAwait(false);
                        using (var timeout = new Timer(_ => pipe.Dispose(), null, 2000, Timeout.Infinite))
                        {
                            int result = Receive(pipe, msg => ui.Invoke(() => Dispatch(msg)));
                            pipe.WriteByte((byte)result);
                            pipe.WaitForPipeDrain();
                        }
                    }
                }
                catch (Exception e)
                {
                    if (!running) break;
                    if (!(e is IOException || e is ObjectDisposedException || e is DecoderFallbackException))
                    {
                        Log.Error("companion", e);
                        await Task.Delay(5000).ConfigureAwait(false);
                    }
                }
                finally { active = null; }
            }
        }

        internal static void Stop()
        {
            MikuPlay.Stop();
            running = false;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplays;
            Shell.FullscreenChanged -= Position;
            Shell.DisplaysChanged -= Position;
            if (pet != null) { pet.Close(); pet = null; }
            var pipe = active;
            if (pipe != null) try { pipe.Dispose(); } catch { }
            if (popup != null) popup.Close();
            Silence();
        }

        static int Dispatch(string msg)
        {
            if (!running) return 3;
            if (msg == "refresh") { ApplyPlay(); Position(); if (!Enabled("voice")) Silence(); return 0; }
            if (msg=="silence") { Silence();return 0; }
            if (msg.StartsWith("clip-",StringComparison.Ordinal))return PlayWave(msg.Substring(5))?0:4;
            if (msg=="score") {
                if(!SingInstalled())return 5;
                return Show("score","Piapro","Японская фраза готова. Нажми, чтобы открыть папку с нотами.",false);
            }
            if (msg == "preview") return Show("preview", "MikuShell", "Привет! Я сообщу, когда ответ будет готов.", false);
            if (msg.StartsWith("say ", StringComparison.Ordinal))
            {
                if (!SkillInstalled()) return 5;
                return Show("say", "Dots", msg.Substring(4), false);
            }
            return Show(msg, "Codex", Phrase(msg), false);
        }

        static string Phrase(string kind)
        {
            switch (kind)
            {
                case "done": return "Ответ готов. Можно посмотреть!";
                case "approval": return "Нужно твоё разрешение. Проверь запрос.";
                case "ask": return "Нужно уточнение. Загляни в чат.";
                default: return "В чате новое уведомление.";
            }
        }

        // The existing Notes module already presents these visible banners. Never speak or copy their text.
        static string Classify(string text)
        {
            var t = text.ToLowerInvariant();
            if (t.Contains("approv") || t.Contains("permission") || t.Contains("разрешен") || t.Contains("одобр") || t.Contains("подтвержд")) return "approval";
            if (t.Contains("input needed") || t.Contains("needs input") || t.Contains("needs your") || t.Contains("question") ||
                t.Contains("уточн") || t.Contains("нужен ответ") || t.Contains("требуется ответ") || t.Contains("ждёт ответа") ||
                t.Contains("ждет ответа") || t.TrimEnd().EndsWith("?")) return "ask";
            if (t.Contains("completed") || t.Contains("task complete") || t.Contains("finished") || t.Contains("is ready") ||
                t.Contains("has responded") || t.Contains("ответ готов") || t.Contains("готово") || t.Contains("завершена") ||
                t.Contains("выполнена") || t.Contains("закончил работу")) return "done";
            return "notice";
        }

        static readonly HashSet<string> seen = new HashSet<string>();
        internal static void Observe(List<Toast> banners)
        {
            if (!running || !Enabled("toasts")) return;
            try
            {
                var relevant = banners.Where(b => b.Sender == "ChatGPT" || b.Sender == "Codex" || b.Sender == "ChatGPT Work").ToList();
                if (seen.Count > 64) seen.Clear();
                foreach (var b in relevant)
                {
                    // Keep only a short-lived, non-persistent identifier for duplicate suppression.
                    if (!seen.Add(b.Number.ToString() + "-" + (b.Key ?? "").GetHashCode())) continue;
                    var kind = Classify(b.Title + "\n" + b.Body);
                    Show(kind, b.Sender, Phrase(kind), true);
                }
            }
            catch (Exception e) { Log.Error("companion toast", e); }
        }

        static BitmapImage image;
        static BitmapImage Picture()
        {
            if (image != null) return image;
            using (var stream = typeof(MikuCompanion).Assembly.GetManifestResourceStream("MikuShell.Chibi"))
            {
                if (stream == null) return null;
                var b = new BitmapImage();
                b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 256; b.StreamSource = stream; b.EndInit();
                b.Freeze(); return image = b;
            }
        }

        static void Silence()
        {
            StopWave();
            if (speech == null) return;
            try { speech.Speak("", 1 | 2 | 16); } catch { }
            try { Marshal.FinalReleaseComObject((object)speech); } catch { }
            speech = null;
        }

        static bool Speak(string text)
        {
            if (!Enabled("voice")) return false;
            try
            {
                if (speech == null) speech = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice", true));
                speech.Speak(text, 1 | 2 | 16); // asynchronous, interrupt previous, never parse XML
                return true;
            }
            catch (Exception e) { Silence(); Log.Error("companion voice", e); return false; }
        }

        static TextBlock Text(string value, double size, Brush ink, bool bold = false)
        {
            return new TextBlock { Text = value, FontFamily = Theme.Font, FontSize = size, Foreground = ink,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
        }

        static Window Overlay(FrameworkElement child)
        {
            var w = new Window { Title = "MikuShell", WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual, Topmost = true, SizeToContent = SizeToContent.WidthAndHeight,
                Content = child, Cursor = Cursors.Hand, Left = 0, Top = 0 };
            w.SourceInitialized += delegate { Native.MakeOverlay(new WindowInteropHelper(w).Handle, false); };
            return w;
        }

        // Absolute device pixels survive mixed-DPI desktops. Pick the nearest work area when a display is removed.
        static Window pet;
        const int Side = 102;
        static string PlaceFile { get { return Path.Combine(Log.Dir, "companion.position"); } }
        static int Clamp(int n, int min, int max) { return Math.Max(min, Math.Min(n, max)); }
        static double Distance(RECT area, int x, int y)
        {
            double dx = (double)x - Clamp(x, area.Left, area.Right), dy = (double)y - Clamp(y, area.Top, area.Bottom);
            return dx * dx + dy * dy;
        }
        static void OnDisplays(object sender, EventArgs e)
        {
            if (running && !ui.HasShutdownStarted) ui.BeginInvoke(new Action(Position));
        }

        static MonitorInfo Target(out RECT bounds)
        {
            var monitors = MonitorInfo.All();
            var m = monitors.FirstOrDefault(a => a.Primary) ?? monitors.First();
            int x = m.Work.Right - (int)((Side + 20) * m.Scale);
            int y = m.Work.Bottom - (int)((Side + 72) * m.Scale);
            string[] saved = (Exchange.Read(PlaceFile) ?? "").Split(',');
            int sx, sy;
            if (saved.Length == 2 && int.TryParse(saved[0], out sx) && int.TryParse(saved[1], out sy))
            {
                x = sx; y = sy;
                m = monitors.OrderBy(a => Distance(a.Work, sx, sy)).First();
            }
            int px = (int)Math.Round(Side * m.Scale);
            x = Clamp(x, m.Work.Left, m.Work.Right - px);
            y = Clamp(y, m.Work.Top, m.Work.Bottom - px);
            bounds = new RECT { Left = x, Top = y, Right = x + px, Bottom = y + px };
            return m;
        }

        static void Place(Window w, RECT bounds)
        {
            var h = new WindowInteropHelper(w).EnsureHandle();
            Native.SetWindowPos(h, Native.HWND_TOPMOST, bounds.Left, bounds.Top, bounds.Width, bounds.Height, Native.SWP_NOACTIVATE);
            if (!w.IsVisible) w.Show();
            Native.SetWindowPos(h, Native.HWND_TOPMOST, bounds.Left, bounds.Top, bounds.Width, bounds.Height, Native.SWP_NOACTIVATE);
        }

        static void Position()
        {
            if (!running) return;
            try
            {
                if (popup != null) popup.Close();
                RECT bounds; var m = Target(out bounds);
                if (Enabled("hidden") || MikuPlay.Custom || Shell.IsFullscreen(m) || Picture() == null)
                {
                    if (pet != null) pet.Hide();
                    return;
                }
                if (pet == null)
                {
                    pet = Overlay(PetView());
                    pet.ToolTip = "Перетащите Мику мышью. Правая кнопка откроет настройки.";
                    pet.MouseRightButtonUp += delegate { Program.Open("--companion"); };
                    pet.MouseLeftButtonDown += delegate
                    {
                        try
                        {
                            if (popup != null) popup.Close();
                            pet.DragMove();
                            RECT r;
                            if (pet != null && Native.GetWindowRect(new WindowInteropHelper(pet).Handle, out r))
                                Exchange.Write(PlaceFile, r.Left + "," + r.Top, false);
                        }
                        catch (Exception e) { Log.Error("companion move", e); }
                        Position();
                    };
                }
                if (seated != Enabled("chair") || rendered!=frames) pet.Content = PetView();
                Place(pet, bounds);
            }
            catch (Exception e) { Log.Error("companion position", e); }
        }

        static FrameworkElement Card(string source, string body, bool question)
        {
            var mint = Theme.Frozen(255, 112, 249, 224);
            var pink = Theme.Frozen(255, 255, 124, 174);
            var words = new StackPanel { Width = 232, Margin = new Thickness(16, 12, 16, 14) };
            words.Children.Add(Text("MIKU   /   " + source, 11, question ? pink : mint, true));
            var content = Text(body, 14, Brushes.White, true); content.Margin = new Thickness(0, 5, 0, 0);
            words.Children.Add(content);
            return new Border { BorderBrush = question ? pink : Theme.Frozen(255, 44, 107, 107), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16),
                Background = Theme.Frozen(250, 13, 27, 34), Child = words };
        }

        static int Show(string kind, string source, string body, bool fromToast)
        {
            var now = DateTime.UtcNow;
            if (lastKind=="score" && (kind=="done" || kind=="notice") && (now-last).TotalSeconds<10) return 0;
            if (fromToast != lastFromToast && (kind == lastKind || (fromToast && kind == "notice")) && (now - last).TotalSeconds < 5) return 0;
            last = now; lastKind = kind; lastFromToast = fromToast;
            if (popup != null) popup.Close();
            RECT anchor; var m = Target(out anchor);
            if (Shell.IsFullscreen(m) && kind != "preview") return 3;
            if (MikuPlay.Custom) {
                if (MikuPlay.Bounds.Width==0)return 3;
                anchor=MikuPlay.Bounds;
                m=MonitorInfo.All().FirstOrDefault(v=>v.Primary)??m;
                if(Shell.IsFullscreen(m))return 3;
            }
            var card = Card(source, body, kind == "approval" || kind == "ask");
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            int width = (int)Math.Ceiling(card.DesiredSize.Width * m.Scale);
            int height = (int)Math.Ceiling(card.DesiredSize.Height * m.Scale);
            int pad = (int)(8 * m.Scale);
            bool visible = MikuPlay.Custom || (pet != null && pet.IsVisible);
            int left = !visible ? anchor.Right - width : anchor.Left - pad - width >= m.Work.Left ? anchor.Left - width - pad : anchor.Right + pad;
            int top = !visible ? anchor.Bottom - height : anchor.Top + (anchor.Height - height) / 2;
            left = Clamp(left, m.Work.Left, m.Work.Right - width);
            top = Clamp(top, m.Work.Top, m.Work.Bottom - height);
            var w = Overlay(card);
            w.ToolTip = kind=="score"?"Открыть папку Piapro":"Нажмите, чтобы закрыть и остановить голос";
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(kind == "say" ? Math.Max(8, body.Length / 9) : kind == "done" ? 6 : 10) };
            timer.Tick += delegate { w.Close(); };
            w.MouseLeftButtonDown += delegate {
                if (kind == "prank") MikuPlay.Undo();
                w.Close(); Silence();
                if (kind=="score") OpenScores();
            };
            w.Closed += delegate { timer.Stop(); if (popup == w) {popup = null; MikuPlay.Paused=false;Silence();} };
            MikuPlay.Paused=MikuPlay.Custom;
            popup = w;
            Place(w, new RECT { Left = left, Top = top, Right = left + width, Bottom = top + height });
            timer.Start();
            if(kind=="score")return 0;
            if(Enabled("sing-wav") && (kind=="done" || kind=="ask" || kind=="approval" || kind=="preview")){
                if(!PlayWave(kind))return 4;
                timer.Interval=TimeSpan.FromSeconds(24); return 0;
            }
            return Speak(body) ? 0 : 4;
        }

        // Installer is run only by explicit settings clicks. Refuse malformed JSON and preserve unrelated hooks.
        static readonly string[] Events = { "Stop", "PermissionRequest", "PreToolUse" };
        static readonly string[] States = { "done", "approval", "ask" };
        static string Command(int i)
        {
            // Works in both PowerShell and cmd.exe. The only parameter is a literal event name.
            if (Exe.IndexOfAny(new[] { '$', '%', (char)96, '!', '\r', '\n' }) >= 0)
                throw new InvalidDataException("Для подключения Codex выберите папку без специальных символов.");
            return "powershell.exe -NoLogo -NoProfile -NonInteractive -Command \"& '" + Exe.Replace("'", "''") +
                "' --miku-event " + States[i] + "\"";
        }

        static Map Group(int i)
        {
            var handler = new Map { { "type", "command" }, { "command", Command(i) }, { "async", true }, { "timeout", 4 } };
            var group = new Map { { "hooks", new object[] { handler } } };
            if (i == 2) group["matcher"] = "^((message_user|functions)[.])?request_user_input(_async)?$";
            return group;
        }

        static bool Ours(object item, int i)
        {
            var group = item as Map; object list, cmd;
            if (group == null || !group.TryGetValue("hooks", out list) || !(list is object[]) || ((object[])list).Length != 1) return false;
            var handler = ((object[])list)[0] as Map;
            return handler != null && handler.TryGetValue("command", out cmd) && cmd as string == Command(i);
        }

        static string Merge(string before, bool enable, out int existing)
        {
            existing = 0;
            var json = new JavaScriptSerializer();
            var doc = before == null ? new Map() : json.DeserializeObject(before) as Map;
            if (doc == null) throw new InvalidDataException();
            object raw;
            var hooks = doc.TryGetValue("hooks", out raw) ? raw as Map : new Map();
            if (hooks == null) throw new InvalidDataException();
            doc["hooks"] = hooks;
            for (int i = 0; i < Events.Length; ++i)
            {
                var values = hooks.TryGetValue(Events[i], out raw) ? raw as object[] : new object[0];
                if (values == null) throw new InvalidDataException();
                var groups = values.ToList();
                int removed = groups.RemoveAll(item => Ours(item, i));
                if (removed != 0) ++existing;
                if (enable) groups.Add(Group(i));
                if (groups.Count > 0) hooks[Events[i]] = groups.ToArray();
                else if (removed != 0) hooks.Remove(Events[i]);
            }
            return json.Serialize(doc);
        }

        static bool HooksInstalled()
        {
            if (!File.Exists(HookPath)) return false;
            int existing; Merge(Exchange.Read(HookPath), false, out existing);
            return existing != 0;
        }
        static void InstallHooks(bool on)
        {
            string path = HookPath, before = Exchange.Read(path);
            int existing; string after = Merge(before, on, out existing);
            if (!on && existing == 0) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (before != null && !File.Exists(path + ".before-mikushell")) File.Copy(path, path + ".before-mikushell");
            if (Exchange.Read(path) != before) throw new IOException();
            Exchange.Write(path, after + Environment.NewLine, false);
        }

        static string Skill()
        {
            using (var stream = typeof(MikuCompanion).Assembly.GetManifestResourceStream("MikuShell.DotSkill"))
            using (var reader = new StreamReader(stream, Utf8))
                return reader.ReadToEnd().Replace("'MikuShell.exe'", "'" + Exe.Replace("'", "''") + "'");
        }
        static bool SkillInstalled() { return File.Exists(SkillPath) && Exchange.Read(SkillPath) == Skill(); }
        static void InstallSkill(bool on)
        {
            string path = SkillPath;
            if (!on)
            {
                if (SkillInstalled()) File.Delete(path);
                else if (File.Exists(path)) throw new IOException();
                return;
            }
            if (SkillInstalled()) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(f, Utf8)) writer.Write(Skill());
        }

        static FrameworkElement Toggle(string title, string note, Func<bool> read, Action<bool> change, TextBlock status, string failure)
        {
            var row = new DockPanel { Margin = new Thickness(0, 9, 0, 9) };
            var control = new Switch { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(control, Dock.Right);
            AutomationProperties.SetName(control, title);
            AutomationProperties.SetHelpText(control, note);
            row.Children.Add(control);
            var words = new StackPanel();
            words.Children.Add(Text(title, 13, Theme.Text, true));
            var details = Text(note, 12, Theme.SubText); details.Margin = new Thickness(0, 3, 0, 0);
            words.Children.Add(details); row.Children.Add(words);
            try { control.Show(read()); }
            catch { status.Text = failure; control.IsEnabled = false; }
            control.Click += delegate
            {
                bool next = control.IsChecked == true;
                try { change(next); control.Show(read()); }
                catch (Exception e) { control.Show(!next); status.Text = failure; Log.Error("companion setting", e); }
            };
            return row;
        }

        internal static FrameworkElement Settings()
        {
            var stack = new StackPanel { Margin = new Thickness(14, 9, 14, 12) };
            var status = Text(Log.Test ? "Тестовая сборка сохраняет интеграции в изолированной папке." : "", 12, Theme.AccentText);
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var portrait = new Image { Source = Picture(), Width = 66, Height = 66, Margin = new Thickness(0, 0, 12, 0) };
            RenderOptions.SetBitmapScalingMode(portrait, BitmapScalingMode.HighQuality);
            header.Children.Add(portrait);
            var intro = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            intro.Children.Add(Text("Мику рядом", 16, Theme.Text, true));
            intro.Children.Add(Text("Перетащите Мику мышью. Правая кнопка откроет настройки.", 12, Theme.SubText));
            header.Children.Add(intro); stack.Children.Add(header);
            stack.Children.Add(PlayControls(status));
            stack.Children.Add(StudioControls(status));
            const string save = "Не удалось сохранить настройку.";
            stack.Children.Add(Toggle("Показывать Мику", "В полноэкранных приложениях Мику прячется. Если убрать её, реплики останутся.",
                () => !Enabled("hidden"), on => { Set("hidden", !on); Reload(status); }, status, save));
            stack.Children.Add(Toggle("Баннеры ChatGPT", "Для видимых уведомлений ChatGPT и Codex. Включите уведомления MikuShell на странице «Верхняя полоса».",
                () => Enabled("toasts"), on => { Set("toasts", on); status.Text = ""; }, status, save));
            stack.Children.Add(Toggle("Локальные задачи Codex", "Добавляет в hooks.json события готовности ответа, вопроса и запроса разрешения. Подтвердите их в Codex → Settings → Hooks.",
                HooksInstalled, on => { InstallHooks(on); status.Text = on ? "Откройте Hooks в Codex и проверьте три новых команды MikuShell." : "Обработчики MikuShell удалены."; },
                status, "Проверьте права и формат hooks.json, а также путь к MikuShell."));
            stack.Children.Add(Toggle("Реплики Dots", "Устанавливает навык mikushell-say. В ChatGPT подключите этот компьютер к своей dot и попросите её сказать фразу через Мику.",
                SkillInstalled, on => { InstallSkill(on); status.Text = on ? "Навык установлен. Если он не появился, откройте новую локальную задачу." : "Навык удалён."; },
                status, "Не удалось изменить навык. Проверьте, не занят ли путь .agents\\skills\\mikushell-say."));
            stack.Children.Add(Toggle("Читать голосом Windows", "Обычная речь для Dots и статусов. Пение из Piapro настраивается отдельно.",
                () => Enabled("voice"), on => { Set("voice", on); Reload(status); }, status, save));
            var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (string cmd in new[] { "preview", "ask", "reset" })
            {
                string label = cmd == "preview" ? "Проверить" : cmd == "ask" ? "Пример вопроса" : "Вернуть на место";
                var button = SettingsWindow.CompanionButton(label, delegate
                {
                    try
                    {
                        if (cmd == "reset") { File.Delete(PlaceFile); Reload(status); return; }
                        Request(cmd, status);
                    }
                    catch { status.Text = save; }
                });
                button.Margin = new Thickness(0, 0, 7, 6);
                actions.Children.Add(button);
            }
            stack.Children.Add(actions); stack.Children.Add(status);
            return stack;
        }

        static void Reload(TextBlock status) { Request("refresh", status); }
        static async void Request(string message, TextBlock status)
        {
            int result;
            try { result = await Task.Run(() => Send(PipeName(), message)); } catch { result = 3; }
            status.Text = result == 3 ? "Запустите MikuShell и повторите проверку." :
                result==4 && (message.StartsWith("clip-",StringComparison.Ordinal) || Enabled("sing-wav")) ? "Выберите локальную запись для этого события в «Голос и реплики»." :
                result == 4 && Enabled("voice") ? "Проверьте установленные голоса Windows." : "";
        }

        // No settings changes, internet, audio, or visible windows during the test.
        static int SelfTest()
        {
            if(!SingSkill().Contains(Exe.Replace("'", "''")) || !Valid("score")) return 18;
            if (Picture() == null || !Skill().Contains(Exe.Replace("'", "''"))) return 10;
            if (!Valid("say Привет!") || Valid("say ") || Valid("say " + new string('x', 181)) || Valid("say a\nb") || Valid("shell")) return 11;
            if (Classify("Требуется уточнение") != "ask" || Classify("Needs input") != "ask" || Classify("Needs approval") != "approval" ||
                Classify("Task completed") != "done" || Classify("Проверьте доступ") != "notice") return 12;
            int found;
            const string input = "{\"hooks\":{\"Stop\":[{\"hooks\":[{\"type\":\"command\",\"command\":\"example\"}]}]},\"custom\":true}";
            string first = Merge(input, true, out found), second = Merge(first, true, out found);
            if (found != 3 || first != second || Merge(second, false, out found) != input) return 13;
            if (Clamp(-100, 0, 100) != 0 || Clamp(10000, -500, -1) != -1) return 14;
            string name = "MikuShell.Test." + Guid.NewGuid().ToString("N");
            using (var pipe = CreatePipe(name))
            {
                var ready = pipe.WaitForConnectionAsync();
                var client = Task.Run(() => Send(name, "say Привет!"));
                if (!ready.Wait(2500)) return 15;
                int result = Receive(pipe, msg => msg == "say Привет!" ? 4 : 2);
                pipe.WriteByte((byte)result);
                if (!client.Wait(2500) || client.Result != 4) return 16;
            }
            return 0;
        }
    }

    public partial class SettingsWindow
    {
        internal static Button CompanionButton(string label, Action click)
        {
            return Flat(Label(label, 12, Theme.Text), Push, new Thickness(12, 5, 12, 5), 7, label, click);
        }
    }
}
