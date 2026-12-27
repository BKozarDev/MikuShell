// "Windows as on a Mac", the part outside the Dock: the hints of Windows while a window is dragged. The Dock looks at Active("wins") itself.
// These are the user's own switches from Settings > System > Multitasking; the values from before are kept in windows.json next to
// the program and come back when the function is switched off or the macOS look is turned off.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MacShell
{
    public class WindowsModule : IModule
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        // The bar with layouts at the top of the screen, layouts over the maximise button, suggestions after snapping, shake to minimise.
        static readonly KeyValuePair<string, int>[] Want = { P("EnableSnapBar", 0), P("EnableSnapAssistFlyout", 0), P("SnapAssist", 0), P("DisallowShaking", 1) };
        static KeyValuePair<string, int> P(string n, int v) { return new KeyValuePair<string, int>(n, v); }
        const string Done = "\"set\": true";
        static string Backup { get { return Path.Combine(Log.Dir, "windows.json"); } }

        public void Start() { if (Startup.Installed && Config.Only == null) Apply(); }
        public void Stop() { if (Startup.Installed && Config.Only == null && !Config.Load().Wanted("wins")) Restore(); } // quitting for an update keeps them, like the cursors

        // Also when the function was switched off while the program was not running, or when it did not work out the last time.
        public static void Check(bool wanted) { if (!wanted && Startup.Installed && Config.Only == null && File.Exists(Backup)) Restore(); }
        static void Apply()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
            {
                // In a damaged file the values are lost; ours are then not taken for the user's.
                // Saved and set once. A later start must not take our own values for the user's, nor undo what the user has changed in Windows since.
                string s = Exchange.Read(Backup); bool damaged = s != null && !Want.All(w => s.Contains("\"" + w.Key + "\"")); if (damaged) s = null; if (s != null && s.Contains(Done)) return;
                if (s == null) { s = "{\r\n" + string.Join(",\r\n", Want.Select(w => { object v = k.GetValue(w.Key); return "  \"" + w.Key + "\": " + (v is int && !(damaged && (int)v == w.Value) ? v.ToString() : "null"); })) + "\r\n}\r\n"; Exchange.Write(Backup, s, false); }
                try
                {
                    bool changed = false; foreach (var w in Want) if (!(k.GetValue(w.Key) is int) || (int)k.GetValue(w.Key) != w.Value) { k.SetValue(w.Key, w.Value, RegistryValueKind.DWord); changed = true; }
                    Exchange.Write(Backup, s.TrimEnd().TrimEnd('}').TrimEnd() + ",\r\n  " + Done + "\r\n}\r\n", false); if (changed) Tell();
                }
                catch
                {
                    // The switch is still on, so Stop will not undo a partial installation.
                    try { Restore(s); } catch (Exception e) { Log.Error("wins rollback", e); }
                    throw;
                }
            }
        }
        // Only what is still ours goes back: a switch that the user has changed in Windows since stays.
        public static void Restore() { Restore(Exchange.Read(Backup)); }
        static void Restore(string s)
        {
            if (s == null) return;
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
                foreach (var w in Want)
                {
                    object now = k.GetValue(w.Key); if (!(now is int) || (int)now != w.Value) continue;
                    var m = System.Text.RegularExpressions.Regex.Match(s, "\"" + w.Key + "\"\\s*:\\s*(-?\\d+|null)"); // Without a value from before, the one that Windows uses by itself.
                    if (!m.Success || m.Groups[1].Value == "null") k.DeleteValue(w.Key, false); else k.SetValue(w.Key, int.Parse(m.Groups[1].Value), RegistryValueKind.DWord);
                }
            Tell(); File.Delete(Backup);
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, string l, int flags, int ms, out IntPtr r);
        static void Tell() { System.Threading.ThreadPool.QueueUserWorkItem(delegate { IntPtr r; SendMessageTimeout(new IntPtr(0xFFFF), 0x1A, IntPtr.Zero, "TraySettings", 2, 1000, out r); }); } // WM_SETTINGCHANGE
    }
}
