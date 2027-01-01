// "Windows as on a Mac", the part outside the Dock: the hints of Windows while a window is dragged. The Dock looks at Active("wins") itself.
// These are the user's own switches from Settings > System > Multitasking; the values from before are kept in windows.json next to
// the program and come back when the function is switched off or the macOS look is turned off.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MacShell
{
    public class WindowsModule : IModule
    {
        static string Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        // The bar with layouts at the top of the screen, layouts over the maximise button, suggestions after snapping, shake to minimise.
        static readonly KeyValuePair<string, int>[] Ours = { P("EnableSnapBar", 0), P("EnableSnapAssistFlyout", 0), P("SnapAssist", 0), P("DisallowShaking", 1) };
        static KeyValuePair<string, int> P(string n, int v) { return new KeyValuePair<string, int>(n, v); }
        static string Backup { get { return Path.Combine(Log.Dir, "windows.json"); } }

        // Which of them are switched off here: the layouts only when the user does not want them ("snap").
        internal static string[] Wanted(bool wins, bool snap) { return !wins ? new string[0] : Ours.Select(w => w.Key).Where(k => k == "DisallowShaking" || !snap).ToArray(); }
        static string[] Wanted(Config c) { return Wanted(c.Wanted("wins"), c.On("snap")); }

        public void Start() { if (Startup.Installed && Config.Only == null) Sync(Wanted(Config.Load())); }
        public void Stop() { if (Startup.Installed && Config.Only == null && !Config.Load().Wanted("wins")) Restore(); } // quitting for an update keeps them, like the cursors
        // Also when something was switched while the program was not running, or when it did not work out the last time.
        public static void Check(Config c) { if (Startup.Installed && Config.Only == null) { var w = Wanted(c); if (w.Length > 0 || File.Exists(Backup)) Sync(w); } }
        // Only what is still ours goes back: a switch that the user has changed in Windows since stays.
        public static void Restore() { Sync(new string[0]); }

        // The file: the value of each switch from before, and "set", the ones that are ours now. Before 1.14 "set" was true for all of them.
        // "doing" stays in it when setting them was interrupted. Returns whether that is so, or null for a damaged file.
        internal static bool? Read(string s, Dictionary<string, int?> old, HashSet<string> set)
        {
            if (s == null) return false;
            foreach (var w in Ours)
            {
                var m = Regex.Match(s, "\"" + w.Key + "\"\\s*:\\s*(-?\\d+|null)(?=\\s*[,}])");
                if (!m.Success) continue;
                int value;
                if (m.Groups[1].Value == "null") old[w.Key] = null;
                else if (int.TryParse(m.Groups[1].Value, out value)) old[w.Key] = value;
            }
            var saved = Regex.Match(s, "\"set\"\\s*:\\s*(true|\"([A-Za-z,]*)\")(?=\\s*[,}])");
            if (saved.Success)
            {
                string names = saved.Groups[2].Value;
                if (saved.Groups[1].Value == "true") set.UnionWith(Ours.Select(w => w.Key));
                else if (names.Length > 0) set.UnionWith(names.Split(','));
                if (set.All(old.ContainsKey)) return s.Contains("\"doing\"");
            }
            else if (!Regex.IsMatch(s, "\"set\"\\s*:") && old.Count == Ours.Length)
            {
                set.UnionWith(old.Keys); return true; // interrupted before 1.14
            }
            // An incomplete "set" is not an empty list. Recover only switches with saved values
            // when any are readable. With no usable values retain the old damaged-file fallback.
            set.Clear();
            set.UnionWith(old.Count > 0 ? (IEnumerable<string>)old.Keys : Ours.Select(w => w.Key));
            return null;
        }
        internal static string Text(Dictionary<string, int?> old, HashSet<string> set, bool doing = false) { return "{\r\n" + string.Join("", Ours.Where(w => old.ContainsKey(w.Key)).Select(w => "  \"" + w.Key + "\": " + (old[w.Key].HasValue ? old[w.Key].ToString() : "null") + ",\r\n")) + (doing ? "  \"doing\": 1,\r\n" : "") + "  \"set\": \"" + string.Join(",", Ours.Select(w => w.Key).Where(set.Contains)) + "\"\r\n}\r\n"; }

        // Each one is saved and set once. A later start must not take our own value for the user's, nor undo what the user has changed in Windows since.
        static void Sync(string[] want)
        {
            string s = Exchange.Read(Backup); var old = new Dictionary<string, int?>(); var set = new HashSet<string>(); bool? state = Read(s, old, set); bool damaged = state == null, again = state != false, changed = false;
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
            {
                try
                {
                    foreach (var w in Ours.Where(i => set.Contains(i.Key) && !want.Contains(i.Key)).ToList())
                    {
                        object now = k.GetValue(w.Key); int? was; old.TryGetValue(w.Key, out was);
                        if (now is int && (int)now == w.Value && was != w.Value) { if (was == null) k.DeleteValue(w.Key, false); else k.SetValue(w.Key, was.Value, RegistryValueKind.DWord); changed = true; } // without a value from before, the one that Windows uses by itself
                        set.Remove(w.Key); old.Remove(w.Key);
                    }
                    var next = Ours.Where(i => want.Contains(i.Key) && (again || !set.Contains(i.Key))).ToList();
                    if (next.Count > 0)
                    {
                        // Written before anything is set. In a damaged file the values are lost; ours are then not taken for the user's.
                        foreach (var w in next) { object v = k.GetValue(w.Key); if (!old.ContainsKey(w.Key)) old[w.Key] = v is int && !(damaged && (int)v == w.Value) ? (int?)(int)v : null; }
                        foreach (var w in next) set.Add(w.Key); Exchange.Write(Backup, Text(old, set, true), false);
                        foreach (var w in next) { object v = k.GetValue(w.Key); if (!(v is int) || (int)v != w.Value) { k.SetValue(w.Key, w.Value, RegistryValueKind.DWord); changed = true; } }
                    }
                    // Keep "doing" on disk if any registry write fails, so the next pass retries.
                    if (set.Count > 0) { string t = Text(old, set); if (t != s || next.Count > 0) Exchange.Write(Backup, t, false); }
                    else if (File.Exists(Backup)) File.Delete(Backup);
                }
                finally { if (changed) Tell(); }
            }
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, string l, int flags, int ms, out IntPtr r);
        static void Tell() { System.Threading.ThreadPool.QueueUserWorkItem(delegate { IntPtr r; SendMessageTimeout(new IntPtr(0xFFFF), 0x1A, IntPtr.Zero, "TraySettings", 2, 1000, out r); }); } // WM_SETTINGCHANGE
    }
}
