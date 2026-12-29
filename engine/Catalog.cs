using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MikuEngine
{
    public enum WallpaperKind { Image, Video, Web }

    public sealed class SceneProject
    {
        public string Title { get; private set; }
        public string File { get; private set; }
        public string Preview { get; private set; }
        public string Directory { get; private set; }
        public string Manifest { get; private set; }
        public WallpaperKind Kind { get; private set; }

        internal SceneProject(string title, string file, string preview, string directory, string manifest, WallpaperKind kind)
        {
            Title = title; File = file; Preview = preview;
            Directory = directory; Manifest = manifest; Kind = kind;
        }
    }

    // Discovery only. Never navigate to a document, open an external program or download a preview.
    public static class Catalog
    {
        static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;
        static readonly string[] Covers = { "preview", "thumbnail", "cover", "poster", "thumb" };
        static readonly string[] Images = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };
        static readonly char[] Invalid = Path.GetInvalidFileNameChars();
        static readonly Regex Device = new Regex(@"^(?:CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])\s*(?:\.|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static WallpaperKind? KindOf(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (Images.Contains(ext)) return WallpaperKind.Image;
            switch (ext)
            {
                case ".mp4": case ".wmv": case ".mov": case ".mkv": case ".webm":
                case ".m4v": case ".avi": return WallpaperKind.Video;
                case ".htm": case ".html": return WallpaperKind.Web;
                default: return null;
            }
        }

        static bool IsManifest(string file)
        {
            return Same.Equals(file, "miku.json") || Same.Equals(file, "project.json");
        }

        // Extension-only filter for preferences. Revalidate with Open before use.
        public static bool Accepts(string path)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(path) && path.Length <= 32767 &&
                    (IsManifest(Path.GetFileName(path)) || KindOf(path).HasValue);
            }
            catch (ArgumentException) { return false; }
        }

        // Inspect from the drive downwards so even a reparse point in a parent
        // directory is rejected before it can redirect a read to a remote share.
        public static bool Local(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || path.Length < 3 || path.Length > 32767 ||
                    path[1] != ':' || (path[2] != '\\' && path[2] != '/') ||
                    !(path[0] >= 'A' && path[0] <= 'Z' || path[0] >= 'a' && path[0] <= 'z')) return false;
                string current = path.Substring(0, 2) + "\\";
                var type = new DriveInfo(current).DriveType;
                if (type != DriveType.Fixed && type != DriveType.Removable) return false;
                foreach (string part in path.Substring(3).Split('\\', '/'))
                {
                    if (part == "" || part == ".") continue;
                    if (part.Length > 255 || part.EndsWith(".", StringComparison.Ordinal) ||
                        part.EndsWith(" ", StringComparison.Ordinal) || part.IndexOfAny(Invalid) >= 0 ||
                        Device.IsMatch(part)) return false;
                    current = Path.Combine(current, part);
                    if ((File.GetAttributes(current) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) return false;
                }
                return true;
            }
            catch { return false; }
        }

        static string Inside(string root, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 4096 || name.IndexOf(':') >= 0 ||
                name.IndexOf('\0') >= 0 || Path.IsPathRooted(name)) return null;
            string path = Path.Combine(root, name);
            if (!Local(path) || !File.Exists(path)) return null;
            path = Path.GetFullPath(path);
            return path.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ? path : null;
        }

        // Read only the initial, bounded file length, even if Steam replaces the
        // file while we are reading it. Do not expand environment variables.
        static string Read(string path)
        {
            if (!Local(path)) return null;
            try
            {
                using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long length = s.Length;
                    if (length < 1 || length > 1024 * 1024) return null;
                    var bytes = new byte[(int)length];
                    for (int i = 0; i < bytes.Length; )
                    {
                        int n = s.Read(bytes, i, bytes.Length - i);
                        if (n == 0) return null;
                        i += n;
                    }
                    return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
                }
            }
            catch { return null; }
        }

        static string Text(Dictionary<string, object> data, string key)
        {
            object value;
            return data.TryGetValue(key, out value) ? value as string : null;
        }

        static string Label(string text, string fallback)
        {
            foreach (var source in new[] { text, fallback })
            {
                var name = new StringBuilder();
                if (source == null) continue;
                for (int i = 0; i < source.Length && name.Length < 120; ++i)
                {
                    char c = source[i];
                    if (char.IsSurrogatePair(source, i)) { name.Append(c).Append(source[++i]); continue; }
                    if (char.IsSurrogate(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format) continue;
                    name.Append(char.IsControl(c) || char.IsWhiteSpace(c) ? ' ' : c);
                }
                var result = name.ToString().Trim();
                if (result.Length != 0) return result;
            }
            return "Wallpaper";
        }

        static string Cover(string root, string preferred)
        {
            if (!string.IsNullOrEmpty(preferred))
            {
                try
                {
                    if (KindOf(preferred) == WallpaperKind.Image)
                    {
                        var named = Inside(root, preferred);
                        if (named != null) return named;
                    }
                }
                catch (ArgumentException) { }
            }
            // One directory pass instead of probing every extension for every cover name.
            string best = null;
            int score = int.MaxValue;
            foreach (var path in Entries(root))
            {
                int stem = Array.FindIndex(Covers, x => Same.Equals(x, Path.GetFileNameWithoutExtension(path)));
                if (stem < 0) continue;
                int ext = Array.FindIndex(Images, x => Same.Equals(x, Path.GetExtension(path)));
                int candidate = stem * Images.Length + ext;
                if (ext >= 0 && candidate < score && Local(path) && File.Exists(path))
                {
                    best = path; score = candidate;
                    if (score == 0) return best;
                }
            }
            return best;
        }

        static SceneProject Package(string manifest)
        {
            var json = Read(manifest);
            if (json == null) return null;
            var parser = new JavaScriptSerializer { RecursionLimit = 32, MaxJsonLength = 1024 * 1024 };
            var fields = parser.DeserializeObject(json) as Dictionary<string, object>;
            if (fields == null || fields.ContainsKey("__type")) return null;
            string root = Path.GetDirectoryName(manifest);
            string file = Inside(root, Text(fields, "file"));
            if (file == null) return null;
            var kind = KindOf(file);
            if (!kind.HasValue) return null;
            // In particular, reject application and scene.pkg projects even if
            // an accompanying file happens to have a supported media extension.
            if (fields.ContainsKey("type") && !Same.Equals(Text(fields, "type"), kind.Value.ToString())) return null;
            string title = Label(Text(fields, "title"), Path.GetFileName(root));
            return new SceneProject(title, file, Cover(root, Text(fields, "preview")), root, manifest, kind.Value);
        }

        static string[] Entries(string path)
        {
            try { return Directory.EnumerateFileSystemEntries(path).Take(4096).ToArray(); }
            catch { return new string[0]; }
        }

        static string ManifestIn(string root)
        {
            foreach (var name in new[] { "miku.json", "project.json" })
            {
                var file = Path.Combine(root, name);
                if (File.Exists(file)) return file;
            }
            return null;
        }

        public static SceneProject Open(string path)
        {
            if (!Local(path)) return null;
            try
            {
                path = Path.GetFullPath(path);
                if (Directory.Exists(path))
                {
                    string manifest = ManifestIn(path);
                    if (manifest != null) return Package(manifest);
                    var contents = Entries(path).Where(p => KindOf(p).HasValue &&
                        !Covers.Contains(Path.GetFileNameWithoutExtension(p), Same) && Local(p) && File.Exists(p)).ToArray();
                    string entry = contents.FirstOrDefault(p => Same.Equals(Path.GetFileName(p), "index.html")) ??
                        (contents.Length == 1 ? contents[0] : null);
                    if (entry == null) return null;
                    return new SceneProject(Label(null, Path.GetFileName(path.TrimEnd('\\'))), entry,
                        Cover(path, null), path, null, KindOf(entry).Value);
                }
                if (!File.Exists(path)) return null;
                if (IsManifest(Path.GetFileName(path))) return Package(path);
                var kind = KindOf(path);
                if (!kind.HasValue) return null;
                return new SceneProject(Label(null, Path.GetFileNameWithoutExtension(path)), path,
                    null, Path.GetDirectoryName(path), null, kind.Value);
            }
            catch { return null; } // Missing, malformed or still downloading.
        }

        // One level only. A package with a bad manifest is not a folder of
        // loose media and must not be reinterpreted as one.
        public static IEnumerable<SceneProject> Scan(string directory)
        {
            if (!Local(directory) || !Directory.Exists(directory)) yield break;
            if (ManifestIn(directory) != null)
            {
                var project = Open(directory);
                if (project != null) yield return project;
                yield break;
            }
            foreach (var path in Entries(directory))
            {
                if (!Local(path) || (!Directory.Exists(path) &&
                    (!Accepts(path) || Covers.Contains(Path.GetFileNameWithoutExtension(path), Same)))) continue;
                var project = Open(path);
                if (project != null) yield return project;
            }
        }

        static string SteamPath(string key, string value)
        {
            try { return Registry.GetValue(key, value, null) as string; }
            catch { return null; }
        }

        public static IEnumerable<SceneProject> Workshop()
        {
            var homes = new[] {
                SteamPath(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath"),
                SteamPath(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")
            };
            var seen = new HashSet<string>(Same);
            foreach (var home in homes)
                if (Local(home) && seen.Add(Path.GetFullPath(home).TrimEnd('\\')))
                    foreach (var project in Workshop(home))
                        if (seen.Add(project.File)) yield return project;
        }

        static readonly Regex Library = new Regex(@"""(?:path|\d+)""\s*""(?<path>[a-z]:[\\/][^""\r\n]{0,1024})""",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

        public static IEnumerable<SceneProject> Workshop(string steamHome)
        {
            if (!Local(steamHome) || !Directory.Exists(steamHome)) yield break;
            var roots = new HashSet<string>(Same) { Path.GetFullPath(steamHome).TrimEnd('\\') };
            var vdf = Read(Path.Combine(steamHome, @"steamapps\libraryfolders.vdf")) ??
                Read(Path.Combine(steamHome, @"config\libraryfolders.vdf"));
            if (vdf != null)
            {
                try
                {
                    foreach (Match m in Library.Matches(vdf))
                    {
                        var path = m.Groups["path"].Value.Replace(@"\\", @"\");
                        if (Local(path)) roots.Add(Path.GetFullPath(path).TrimEnd('\\'));
                        if (roots.Count >= 64) break;
                    }
                }
                catch (RegexMatchTimeoutException) { }
            }
            foreach (var root in roots)
            {
                string workshop = Path.Combine(root, @"steamapps\workshop\content\431960");
                if (!Local(workshop) || !Directory.Exists(workshop)) continue;
                foreach (string folder in Entries(workshop))
                {
                    ulong id;
                    if (!ulong.TryParse(Path.GetFileName(folder), NumberStyles.None, CultureInfo.InvariantCulture, out id) ||
                        !Local(folder) || !Directory.Exists(folder)) continue;
                    string manifest = ManifestIn(folder);
                    if (manifest == null) continue;
                    var project = Open(manifest);
                    if (project != null) yield return project;
                }
            }
        }
    }
}
