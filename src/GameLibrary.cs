// Discover on demand, on the collection's STA. Launchers keep their own command
// lines: open a registered protocol or an installed shortcut, never an uninstall string.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MacShell
{
    sealed class GameLibrary
    {
        const string Local = "Без лаунчера";
        readonly ShelfCatalog catalog;
        readonly HashSet<string> known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> shortcuts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Regex nonGames = new Regex(@"(?:^|[ _.-])(?:redist|runtime|software development kit|dedicated server|soundtrack|editor|development kit|sdk|mod tools|mod manager|benchmark|server tools|test server|wallpaper engine|steamvr|fps monitor|obs studio|blender|unreal engine|unity hub|пакет ресурсов|редактор)(?:$|[ _.-])", RegexOptions.IgnoreCase);
        static readonly Regex gameFolder = new Regex(@"\\(?:games|игры|gog games|ea games|origin games|my games|ubisoft game launcher\\games|xboxgames|riot games)\\", RegexOptions.IgnoreCase);
        static readonly Regex exclude = new Regex(@"(?:unins|uninst|install(?:er|shield)?|setup|crash|reporter|redist|redistributable|updater|patcher|cheat|antitamper|bootstrap|prereq|diagno|configur|settings|vcredist|directx|repair|dedicated|server(?:64)?$|unitycrash|webhelper|helper|support|unrealeditor|^ue[45]editor|epicgameslauncher|^goggalaxy|^galaxyclient|^dxsetup|^steam(?:service|client)?$|^battle\.net|^riotclient|^start_protected_game|^launcherpatch|^riotclientservices|^vc_redist|^7z(?:fm|g)?$|^obs(?:32|64)?$|^discord(?:ptb|canary)?$|^unlockfps|^modorganizer|^vortex$|^gamebar|^dxdiag|^ueprereq|редактор|удалить|установка)", RegexOptions.IgnoreCase);
        static readonly Regex riot = new Regex(@"^Riot Game ([a-z0-9_]+)\.([a-z0-9_]+)$", RegexOptions.IgnoreCase);
        static readonly Regex epicPart = new Regex(@"^[a-zA-Z0-9._-]{1,160}$");
        public GameLibrary(ShelfCatalog catalog) { this.catalog = catalog; }
        public void Scan(string[] folders, string[] manual)
        {
            Section(() => Steam(SteamFiles.Home()));
            Section(() => Epic(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests")));
            Section(Shortcuts);
            Section(RegistryGames);
            foreach (string dir in folders) Section(() => Standalone(dir, selected: true));
            foreach (string root in Roots())
            {
                if (catalog.Stop()) return;
                foreach (var folder in new[] { "Games", "Игры", "GOG Games", "EA Games", "Origin Games", @"Ubisoft\Ubisoft Game Launcher\games" })
                    Section(() => Standalone(Path.Combine(root, folder)));
                if (root.Length == 3) Section(() => Xbox(Path.Combine(root, "XboxGames")));
            }
            foreach (var path in manual) Section(() => Manual(path));
        }
        static IEnumerable<string> Roots()
        {
            foreach (var d in DriveInfo.GetDrives())
                if (d.DriveType == DriveType.Fixed && d.IsReady) yield return d.RootDirectory.FullName;
            yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            yield return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }
        void Section(Action action)
        {
            if (catalog.Stop()) return;
            try { action(); } catch (Exception e) { Log.Error("game library", e); }
        }
        public static void Launch(ShelfEntry item)
        {
            if (item.Target.StartsWith("steam://rungameid/", StringComparison.Ordinal) ||
                item.Target.StartsWith("com.epicgames.launcher://apps/", StringComparison.Ordinal))
            {
                if (!Directory.Exists(item.Directory)) throw new DirectoryNotFoundException();
                Native.Open(item.Target, null, null);
            }
            else
            {
                if (!Playable(item.Target) || !File.Exists(item.Target)) throw new FileNotFoundException();
                Native.Open(item.Target, null, item.Target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? null : Path.GetDirectoryName(item.Target));
            }
        }
        static bool Playable(string path)
        {
            return ShelfFiles.Local(path) && (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase));
        }
        static string Key(string name) { return Regex.Replace(name.ToLowerInvariant(), @"[\W_]", ""); }
        // Local hints when a store only supplies the name. A user edit wins.
        static string CommonGenre(string title)
        {
            string key = Key(title);
            if (Regex.IsMatch(key, @"^(honkaistarrail|genshinimpact|thewitcher|cyberpunk2077|baldursgate|fallout|darksouls|masseffect|tesvskyrim)")) return "Ролевая игра";
            if (Regex.IsMatch(key, @"^(fortnite|apexlegends|battlefield|callofduty|counterstrike|destiny2|doom|farcry|rainbowsix)")) return "Шутер";
            if (Regex.IsMatch(key, @"^(ageofempires|civilization|commandandconquer|totalwar|warcraftiii)")) return "Стратегия";
            if (Regex.IsMatch(key, @"^(forzahorizon|forzamotorsport|needforspeed|trackmania|thecrew)")) return "Гонки";
            if (Regex.IsMatch(key, @"^(thesims|microsoftflightsimulator|eurotrucksimulator|farmingsimulator)")) return "Симулятор";
            if (Regex.IsMatch(key, @"^(minecraft|roblox|terraria|garrysmod)$")) return "Песочница";
            return null;
        }
        void Add(ShelfEntry item)
        {
            if (string.IsNullOrWhiteSpace(item.Title) || string.IsNullOrWhiteSpace(item.Target) || !known.Add(item.Id)) return;
            item.Title = ShelfFiles.Title(item.Title, "Игра");
            if (item.Genre == null) item.Genre = CommonGenre(item.Title);
            if (item.Directory != null && item.Source != Local) installed.Add(Path.GetFullPath(item.Directory).TrimEnd('\\'));
            if (item.Icon == null && File.Exists(item.Target)) item.Icon = item.Target;
            if (item.Art == null && item.Directory != null)
                item.Art = new[] { "cover.jpg", "cover.png", "poster.jpg", "poster.png", "folder.jpg" }
                    .Select(f => ShelfFiles.Under(item.Directory, f)).FirstOrDefault(p => p != null);
            titles.Add(Key(item.Title)); catalog.Items.Add(item);
        }

        public void Steam(string steam)
        {
            var manifests = new Dictionary<uint, ShelfEntry>();
            foreach (var folder in SteamFiles.Apps(steam))
            {
                if (!catalog.Observe(folder)) continue;
                foreach (var path in ShelfFiles.Files(folder, "appmanifest_*.acf"))
                {
                    if (catalog.Stop()) return;
                    try
                    {
                        string text = ShelfFiles.Text(path);
                        uint id, state;
                        if (!uint.TryParse(SteamFiles.Field(text, "appid"), out id) || id == 0 ||
                            !string.Equals(Path.GetFileName(path), "appmanifest_" + id + ".acf", StringComparison.OrdinalIgnoreCase) ||
                            !uint.TryParse(SteamFiles.Field(text, "StateFlags"), out state) || (state & 4) == 0) continue;
                        string title = SteamFiles.Field(text, "name"), sub = SteamFiles.Field(text, "installdir");
                        if (string.IsNullOrWhiteSpace(sub) || sub == ".." || sub == "." || sub.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                        string dir = Path.Combine(folder, "common", sub);
                        if (!Directory.Exists(dir)) continue;
                        installed.Add(dir);
                        if (id == 431960 || id == 228980 || id == 365670 || id == 1812620 || nonGames.IsMatch(title)) continue;
                        manifests[id] = new ShelfEntry { Id = "steam:" + id, Title = title, Source = "Steam", Directory = dir, Target = "steam://rungameid/" + id };
                    }
                    catch { }
                }
            }
            if (manifests.Count == 0) return;
            var info = SteamFiles.Metadata(steam, new HashSet<uint>(manifests.Keys), catalog.Stop);
            string cache = Path.Combine(steam, @"appcache\librarycache");
            foreach (var pair in manifests)
            {
                if (catalog.Stop()) return;
                var item = pair.Value; SteamFiles.Info data;
                if (info.TryGetValue(pair.Key, out data))
                {
                    if (!data.IsGame) continue;
                    item.Genre = data.Genre; item.Icon = ShelfFiles.Under(item.Directory, data.Exe);
                }
                string id = pair.Key.ToString();
                var folders = new[] { Path.Combine(cache, id) }.Concat(ShelfFiles.Dirs(Path.Combine(cache, id)).Take(48)).ToArray();
                // Recent Steam builds nest assets below a content hash. Older ones
                // keep them at the app root or prefix the numeric id to each file.
                var pictures = folders.SelectMany(d => ShelfFiles.Files(d, "library_*"))
                    .Concat(ShelfFiles.Files(cache, id + "_library_*"))
                    .Where(f => Regex.IsMatch(f, @"\.(jpg|jpeg|png|webp)$", RegexOptions.IgnoreCase)).ToList();
                item.Art = pictures.Where(p => Regex.IsMatch(Path.GetFileName(p), @"library_(600x900|capsule)", RegexOptions.IgnoreCase))
                    .OrderByDescending(p => Path.GetFileName(p).IndexOf("russian", StringComparison.OrdinalIgnoreCase) >= 0)
                    .ThenByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                if (item.Art == null)
                {
                    item.Art = pictures.FirstOrDefault(p => Regex.IsMatch(Path.GetFileName(p), @"library_(hero|header)\.", RegexOptions.IgnoreCase))
                        ?? ShelfFiles.Under(folders[0], "header.jpg") ?? ShelfFiles.Under(cache, id + "_header.jpg");
                    item.Wide = item.Art != null;
                }
                if (item.Icon == null) item.Icon = Best(item.Directory, item.Title);
                // A .acf is also installed for software. A damaged/missing appinfo record
                // should not admit every program, or prevent verified standalone games.
                if ((data == null || string.IsNullOrWhiteSpace(data.Kind)) && !GameFiles(item.Directory, item.Icon)) continue;
                Add(item);
            }
        }

        public void Epic(string folder)
        {
            if (!catalog.Observe(folder)) return;
            foreach (var file in ShelfFiles.Files(folder, "*.item"))
            {
                if (catalog.Stop()) return;
                var data = ShelfFiles.Json(file);
                if (data == null || true.Equals(ShelfFiles.Value(data, "bIsIncompleteInstall"))) continue;
                var cats = ShelfFiles.Value(data, "AppCategories") as object[] ?? new object[0];
                bool game = cats.Any(k => string.Equals(k as string, "games", StringComparison.OrdinalIgnoreCase));
                if (!game && (cats.Length != 0 || !true.Equals(ShelfFiles.Value(data, "bIsApplication")))) continue;
                string dir = ShelfFiles.Get(data, "InstallLocation");
                string app = ShelfFiles.Get(data, "AppName"), ns = ShelfFiles.Get(data, "CatalogNamespace"), sku = ShelfFiles.Get(data, "CatalogItemId");
                if (!ShelfFiles.Local(dir) || !epicPart.IsMatch(app)) continue;
                string exe = ShelfFiles.Under(dir, ShelfFiles.Get(data, "LaunchExecutable"));
                if (exe == null || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (!game && !GameFiles(dir, exe)) continue;
                string code = epicPart.IsMatch(ns) && epicPart.IsMatch(sku) ? ns + ":" + sku + ":" + app : app;
                Add(new ShelfEntry { Id = "epic:" + app, Source = "Epic Games", Title = ShelfFiles.Get(data, "DisplayName"),
                    Directory = dir, Icon = exe,
                    Target = "com.epicgames.launcher://apps/" + Uri.EscapeDataString(code) + "?action=launch&silent=true" });
            }
        }

        public void Xbox(string folder)
        {
            if (!catalog.Observe(folder)) return;
            foreach (var sub in ShelfFiles.Dirs(folder))
            {
                var dir = Path.Combine(sub, "Content");
                var exe = ShelfFiles.Under(dir, "GameLaunchHelper.exe");
                if (exe == null || !File.Exists(Path.Combine(dir, "MicrosoftGame.config"))) continue;
                var logo = ShelfFiles.Under(dir, @"Assets\LargeLogo.png") ?? ShelfFiles.Under(dir, @"Assets\StoreLogo.png");
                Add(new ShelfEntry { Id = "xbox:" + dir, Title = Path.GetFileName(sub), Directory = dir, Source = "Xbox", Target = exe,
                    Art = logo, Wide = logo != null });
            }
        }

        // Only game shortcuts with an existing local executable are considered.
        void Shortcuts()
        {
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try
            {
                foreach (var kind in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms,
                                            Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
                {
                    var dir = Environment.GetFolderPath(kind);
                    int depth = kind == Environment.SpecialFolder.Programs || kind == Environment.SpecialFolder.CommonPrograms ? 3 : 0;
                    if (ShelfFiles.Local(dir) && catalog.Observe(dir, depth != 0)) Links(shell, dir, depth);
                }
            }
            finally { Marshal.ReleaseComObject(shell); }
        }
        void Links(object shell, string folder, int depth)
        {
            foreach (var link in ShelfFiles.Files(folder, "*.lnk"))
            {
                if (catalog.Stop()) return;
                string title = Path.GetFileNameWithoutExtension(link);
                if (exclude.IsMatch(title) || nonGames.IsMatch(title)) continue;
                object shortcut = null;
                try
                {
                    shortcut = ((dynamic)shell).CreateShortcut(link);
                    string target = ((dynamic)shortcut).TargetPath;
                    if (!Playable(target) || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(target)) continue;
                    var name = Path.GetFileName(target); var dir = Path.GetDirectoryName(target);
                    if (name.Equals("RiotClientServices.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        string args = ((dynamic)shortcut).Arguments;
                        var m = Regex.Match(args ?? "", @"--launch-product=([a-zA-Z0-9_]+)\b");
                        if (m.Success) shortcuts["riot:" + m.Groups[1].Value] = link;
                        continue;
                    }
                    if (InsideInstall(dir) || !Candidate(name) || dir.IndexOf(@"\steamapps\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    shortcuts[Key(title)] = link;
                    if (!GameFiles(dir, target)) continue;
                    if (dir.IndexOf(@"\Riot Games\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (dir.IndexOf(@"\XboxGames\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (Source(dir) == Local && !titles.Contains(Key(title))) AddFile(title, target, link, Local, null);
                }
                catch { }
                finally { if (shortcut != null) Marshal.ReleaseComObject(shortcut); }
            }
            if (depth > 0 && !catalog.Stop()) foreach (var sub in ShelfFiles.Dirs(folder)) Links(shell, sub, depth - 1);
        }
        static string Source(string dir)
        {
            if (Regex.IsMatch(dir, @"\\gog games(?:\\|$)", RegexOptions.IgnoreCase)) return "GOG";
            if (Regex.IsMatch(dir, @"\\(?:ea games|origin games)(?:\\|$)", RegexOptions.IgnoreCase)) return "EA";
            if (Regex.IsMatch(dir, @"\\ubisoft(?:\\|$)", RegexOptions.IgnoreCase)) return "Ubisoft Connect";
            return Local;
        }
        bool InsideInstall(string folder)
        {
            if (installed.Count == 0) return false;
            for (string p = folder; !string.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
                if (installed.Contains(p.TrimEnd('\\'))) return true;
            return false;
        }
        void RegistryGames()
        {
            foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            foreach (var key in new[] { @"SOFTWARE\", @"SOFTWARE\WOW6432Node\" })
            {
                using (var gog = hive.OpenSubKey(key + @"GOG.com\Games"))
                    if (gog != null) foreach (var id in gog.GetSubKeyNames())
                        Section(() =>
                        {
                            using (var g = gog.OpenSubKey(id))
                            {
                                var title = g.GetValue("gameName") as string; var exe = g.GetValue("exe") as string;
                                if (Playable(exe) && File.Exists(exe) && !titles.Contains(Key(title ?? ""))) AddFile(title, exe, exe, "GOG", null);
                            }
                        });
                using (var uninstall = hive.OpenSubKey(key + @"Microsoft\Windows\CurrentVersion\Uninstall"))
                    if (uninstall != null) foreach (var id in uninstall.GetSubKeyNames())
                    {
                        if (catalog.Stop()) return;
                        if (id.StartsWith("Steam App ", StringComparison.OrdinalIgnoreCase)) continue;
                        Section(() => { using (var entry = uninstall.OpenSubKey(id)) if (entry != null) Registered(id, entry); });
                    }
            }
        }
        void Registered(string id, RegistryKey entry)
        {
            string title = entry.GetValue("DisplayName") as string, dir = entry.GetValue("InstallLocation") as string;
            if (id.Equals("Uplay", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(title) || nonGames.IsMatch(title) || exclude.IsMatch(title) || titles.Contains(Key(title)) ||
                !ShelfFiles.Local(dir) || !Directory.Exists(dir) || InsideInstall(dir) || dir.Length <= 3) return;
            dir = Path.GetFullPath(dir).TrimEnd('\\');
            var match = riot.Match(id);
            string link, exe = (entry.GetValue("DisplayIcon") as string ?? "").Split(',')[0].Trim().Trim('"');
            if (match.Success)
            {
                string product = match.Groups[1].Value.ToLowerInvariant();
                if (product == "riot_client" || product == "riotclient" || product == "vanguard") return;
                shortcuts.TryGetValue("riot:" + product, out link);
                string client = link == null ? Best(dir, title) : link;
                if (client == null) return;
                Add(new ShelfEntry { Title = title, Source = "Riot Games", Directory = dir, Id = "riot:" + id, Target = client,
                    Icon = ShelfFiles.Local(exe) && File.Exists(exe) ? exe : client,
                    Genre = product == "league_of_legends" ? "MOBA" : product == "valorant" ? "Шутер" : product == "teamfighttactics" ? "Стратегия" : null });
                return;
            }
            if (!Playable(exe) || !File.Exists(exe) || exclude.IsMatch(Path.GetFileNameWithoutExtension(exe))) exe = null;
            var publisher = entry.GetValue("Publisher") as string ?? "";
            string source = Source(dir), genre = null;
            if (publisher.IndexOf("Blizzard", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (exe == null || title.IndexOf("Battle.net", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    !Regex.IsMatch(title, @"^(World of Warcraft|Warcraft|Diablo|StarCraft|Heroes of the Storm|Overwatch|Hearthstone|Blizzard Arcade Collection|Call of Duty)", RegexOptions.IgnoreCase)) return;
                source = "Battle.net";
                if (title.StartsWith("World of Warcraft", StringComparison.OrdinalIgnoreCase)) genre = "ММО";
                else if (title.StartsWith("Diablo", StringComparison.OrdinalIgnoreCase)) genre = "Ролевая игра";
                else if (title.StartsWith("Overwatch", StringComparison.OrdinalIgnoreCase)) genre = "Шутер";
                else if (title.StartsWith("Heroes of the Storm", StringComparison.OrdinalIgnoreCase)) genre = "MOBA";
                else if (title.StartsWith("StarCraft", StringComparison.OrdinalIgnoreCase)) genre = "Стратегия";
            }
            else if (id.StartsWith("Uplay Install ", StringComparison.OrdinalIgnoreCase)) source = "Ubisoft Connect";
            else
            {
                if (exe == null && (source != Local || gameFolder.IsMatch(dir + "\\"))) exe = Best(dir, title);
                if (!GameFiles(dir, exe)) return;
            }
            if (exe == null) exe = Best(dir, title);
            if (exe == null || InsideInstall(Path.GetDirectoryName(exe))) return;
            shortcuts.TryGetValue(Key(title), out link);
            AddFile(title, exe, link ?? exe, source, genre);
        }
        // A folder name, icon, shortcut or generic installer entry alone is not
        // evidence of a game. Match per-executable markers in shared folders.
        static bool GameFiles(string root, string exe, bool shared = false)
        {
            if (!Playable(exe) || !Candidate(exe)) return false;
            string dir = Path.GetDirectoryName(exe);
            if (File.Exists(Path.ChangeExtension(exe, ".pck")) ||
                Directory.Exists(Path.ChangeExtension(exe, null) + "_Data") && File.Exists(Path.Combine(dir, "UnityPlayer.dll"))) return true;
            if (shared) return false;
            if (File.Exists(Path.Combine(root, @"Engine\Binaries\Win64\UnrealEditor.exe"))) return false;
            if (Directory.Exists(Path.Combine(root, @"Engine\Binaries")) ||
                exe.EndsWith("-Shipping.exe", StringComparison.OrdinalIgnoreCase) && dir.IndexOf(@"\Binaries\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                Directory.Exists(Path.Combine(dir, "renpy")) && Directory.Exists(Path.Combine(dir, "game")) ||
                File.Exists(Path.Combine(dir, "data.win")) || File.Exists(Path.Combine(dir, "Game.ini")) && Directory.Exists(Path.Combine(dir, "Data")) ||
                File.Exists(Path.Combine(dir, "FNA.dll")) && Directory.Exists(Path.Combine(dir, "Content"))) return true;
            return File.Exists(Path.Combine(dir, "steam_api64.dll")) || File.Exists(Path.Combine(dir, "steam_api.dll")) ||
                   File.Exists(Path.Combine(dir, "Galaxy64.dll")) || File.Exists(Path.Combine(dir, "Galaxy.dll")) ||
                   File.Exists(Path.Combine(dir, "GameAssembly.dll")) && File.Exists(Path.Combine(dir, "UnityPlayer.dll")) ||
                   File.Exists(Path.Combine(root, "goggame.dll")) || File.Exists(Path.Combine(root, @"__Installer\installerdata.xml")) ||
                   Source(root) == "GOG" && ShelfFiles.Files(root, "goggame-*.info").Length != 0;
        }
        void AddFile(string title, string exe, string target, string source, string genre)
        {
            string dir = Path.GetDirectoryName(exe);
            Add(new ShelfEntry { Id = "file:" + Path.GetFullPath(exe), Title = title, Directory = dir, Source = source,
                Genre = genre, Target = target, Icon = target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? target : exe });
        }
        public void Manual(string path)
        {
            if (!Playable(path) || !File.Exists(path)) return;
            if (catalog.Items.Any(i => string.Equals(i.Target, path, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(i.Icon, path, StringComparison.OrdinalIgnoreCase))) return;
            AddFile(Path.GetFileNameWithoutExtension(path), path, path, Local, null);
        }
        static bool Candidate(string file)
        {
            var name = Path.GetFileNameWithoutExtension(file);
            return !exclude.IsMatch(name) && !nonGames.IsMatch(name) && !name.StartsWith(".", StringComparison.Ordinal);
        }
        public void Standalone(string folder, bool selected = false)
        {
            if (!ShelfFiles.Local(folder)) return;
            folder = Path.GetFullPath(folder).TrimEnd('\\');
            if (folder.Length <= 3 || InsideInstall(folder) || !catalog.Observe(folder, true)) return;
            string source = Source(folder);
            // Resolve shortcut targets exactly as for the desktop. Never import a
            // random shortcut to a browser, tool, or installer from a Games folder.
            if (ShelfFiles.Files(folder, "*.lnk").Any()) Section(() =>
            {
                var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                try { Links(shell, folder, 0); } finally { Marshal.ReleaseComObject(shell); }
            });
            foreach (string path in ShelfFiles.Files(folder, "*.exe"))
            {
                if (catalog.Stop()) return;
                // A user-picked game directory can contain bare portable executables.
                if ((selected ? Candidate(path) : GameFiles(folder, path, true)) &&
                    !titles.Contains(Key(Path.GetFileNameWithoutExtension(path)))) Manual(path);
            }
            foreach (string sub in ShelfFiles.Dirs(folder))
            {
                if (catalog.Stop()) return;
                if (InsideInstall(sub) || !Candidate(sub)) continue;
                string title = Path.GetFileName(sub);
                string path = Best(sub, title);
                if (path == null || titles.Contains(Key(title)) || InsideInstall(Path.GetDirectoryName(path)) || (!selected && !GameFiles(sub, path))) continue;
                if (catalog.Items.Any(i => i.Source == Local && string.Equals(i.Directory, Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase))) continue;
                AddFile(title, path, path, source, null);
            }
        }
        static string Best(string dir, string title)
        {
            var key = Key(title);
            Func<string, int> rank = p =>
            {
                string name = Key(Path.GetFileNameWithoutExtension(p));
                if (name == key) return 5;
                if (name.Length >= 4 && (name.Contains(key) || key.Contains(name))) return 4;
                if (name.EndsWith("shipping")) return 3;
                if (name.Contains("launcher")) return 1;
                return 2;
            };
            var direct = ShelfFiles.Files(dir, "*.exe").Where(Candidate).OrderByDescending(rank).ThenBy(p => p, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            if (direct != null) return direct;
            foreach (var bin in new[] { "bin", "bin64", "x64", @"bin\x64", @"Binaries\Win64", @"Binaries\Win32", @"bin\win_x64", "Game", "Win64" })
            {
                string child = Path.Combine(dir, bin);
                if (!ShelfFiles.Folder(child)) continue;
                var file = ShelfFiles.Files(child, "*.exe").Where(Candidate).OrderByDescending(rank).FirstOrDefault();
                if (file != null) return file;
            }
            foreach (var sub in ShelfFiles.Dirs(dir).Take(32))
            {
                var bin = Path.Combine(sub, @"Binaries\Win64");
                if (!ShelfFiles.Folder(bin)) continue;
                var file = ShelfFiles.Files(bin, "*Shipping.exe").FirstOrDefault(Candidate);
                if (file != null) return file;
            }
            return null;
        }
    }
}
