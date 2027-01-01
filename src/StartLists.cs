// What the menu can show besides the pins: files that were opened last, and which programs are new.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace MacShell
{
    // The files that Windows itself remembers, as shortcuts in one folder. Their names stay in the memory of this process.
    static class StartRecent
    {
        // Switched off in Windows (Параметры, Персонализация, Пуск) it keeps no list.
        public static bool Kept
        {
            get
            {
                try { return !Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackDocs", 1), 0); } catch (Exception) { return false; }
            }
        }
        // On a worker thread.
        public static List<AppEntry> Find(string folder, int most)
        {
            var l = new List<AppEntry>(); if (!Directory.Exists(folder)) return l; var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int looked = 0;
            foreach (var f in new DirectoryInfo(folder).GetFiles("*.lnk").OrderByDescending(i => i.LastWriteTimeUtc))
            {
                if (l.Count >= most || ++looked > 150) break; string id, path; try { var e = JumpList.Shortcut(f.FullName, out id); path = e == null ? null : e.Path; } catch (Exception) { continue; }
                if (!Local(path) || !seen.Add(path) || !File.Exists(path)) continue; // a folder, or gone
                l.Add(new AppEntry { Id = "file:" + path, Name = Path.GetFileName(path), Target = path });
            }
            return l;
        }
        // A drive of the network or a slot without a card would hold everything up.
        static bool Local(string path)
        {
            if (path == null || path.Length < 4 || path[1] != ':' || path[2] != '\\') return false;
            try { return new DriveInfo(path.Substring(0, 1)).DriveType == DriveType.Fixed; } catch (Exception) { return false; }
        }
    }

    // A program is new from the moment it appears in the list until it is started for the first time. UI thread.
    static class StartNew
    {
        // One line for each program that has been seen: its ID and its name; "*" before those that are new.
        const string Head = "# MacShell"; static string FileName { get { return Path.Combine(Log.Dir, "start-new.txt"); } }
        static Dictionary<string, string> known; static HashSet<string> names; static readonly HashSet<string> fresh = new HashSet<string>(StringComparer.OrdinalIgnoreCase); static bool failed;
        public static int Count { get { return fresh.Count; } }
        public static event Action Changed;
        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim(); }

        // The whole list, whenever it has changed. The first time nothing is new.
        public static void Update(List<AppEntry> all)
        {
            if (failed || all.Count == 0) return; bool write = false;
            if (known == null)
            {
                string s; try { s = Exchange.Read(FileName); if (s != null && !s.StartsWith(Head)) s = Exchange.Read(FileName + ".bak"); } catch (Exception e) { Log.Error("new programs", e); failed = true; return; }
                Read(s); if (known.Count == 0) { foreach (var a in all) Know(a); write = true; }
            }
            foreach (var a in all) { if (known.ContainsKey(a.Id)) continue; if (!names.Contains(Clean(a.Name))) fresh.Add(a.Id); Know(a); write = true; } // the same name: only its file has moved, as after an update
            foreach (var a in all) a.New = fresh.Contains(a.Id); if (write) Save();
        }
        static void Know(AppEntry a) { known[a.Id] = Clean(a.Name); names.Add(Clean(a.Name)); }
        internal static void Read(string s)
        {
            known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase); fresh.Clear(); if (s == null || !s.StartsWith(Head)) return;
            foreach (string line in s.Split('\n').Skip(1).Select(i => i.TrimEnd('\r')))
            {
                bool mark = line.StartsWith("*"); string t = mark ? line.Substring(1) : line; int tab = t.IndexOf('\t'); if (tab <= 0) continue; string id = t.Substring(0, tab); known[id] = t.Substring(tab + 1); names.Add(known[id]); if (mark) fresh.Add(id);
            }
        }
        static void Save()
        {
            var b = new StringBuilder(Head + "\r\n"); foreach (var p in known) b.Append(fresh.Contains(p.Key) ? "*" : "").Append(p.Key).Append('\t').Append(p.Value).Append("\r\n");
            try { Exchange.Write(FileName, b.ToString(), true); } catch (Exception e) { Log.Error("new programs", e); }
        }
        public static void Seen(string id) { if (id == null || !fresh.Remove(id)) return; foreach (var a in AppIndex.All) if (string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)) a.New = false; Save(); if (Changed != null) Changed(); }
        // A window of a program: it runs, whoever started it.
        public static void Ran(string exe, string program)
        {
            if (fresh.Count == 0) return;
            foreach (var a in AppIndex.All.Where(i => i.New && ((program != null && string.Equals(i.Id, program, StringComparison.OrdinalIgnoreCase)) || (exe != null && string.IsNullOrEmpty(i.Args) && string.Equals(i.Target, exe, StringComparison.OrdinalIgnoreCase)))).ToList()) Seen(a.Id);
        }
    }
}
