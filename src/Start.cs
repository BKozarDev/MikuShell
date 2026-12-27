// The menu that opens with the Windows key, instead of Start: search, pinned programs with folders, what is used most, all programs
// and the power button.
//   WinKey      notices the Windows key pressed alone. Combinations such as Win+E go on to Windows untouched.
//   StartPins   what is pinned, in start.txt; taken over from Start once.
//   StartWindow the panel.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MacShell
{
    public class StartModule : IModule
    {
        static StartModule current; StartWindow window; WinKey key; DispatcherTimer prewarm; bool stopped; Launcher launcher;

        // ---------------------------------------------------------------- for the other modules, UI thread only
        public static bool IsOpen { get { return current != null && current.window != null && current.window.IsOpen; } }
        public static void Toggle() { var m = current; if (m != null) m.Guard(m.ToggleNow); }
        public static void Windows_() { WinKey.Allow(); Native.KeyCombo(0x11, 0x1B); } // Ctrl+Esc: Start of Windows itself
        public static void Dismiss() { var m = current; if (m != null && m.window != null) m.Guard(delegate { m.window.Close(false); }); }

        public void Start()
        {
            current = this; AppIndex.Acquire(); AppIndex.Changed += OnApps; Shell.DisplaysChanged += OnDisplays; Shell.FullscreenChanged += OnFullscreen; Features.Changed += OnFeatures;
            // Making the panel takes longer than it may need to appear.
            prewarm = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(2) }; prewarm.Tick += delegate { prewarm.Stop(); Guard(delegate { Make(); if (!window.IsOpen) window.Fill(); }); }; prewarm.Start();
            var ui = Dispatcher.CurrentDispatcher; key = new WinKey(delegate
            {
                int at = Environment.TickCount; ui.BeginInvoke(DispatcherPriority.Send, new Action(delegate
                {
                    key.Taken(); if (stopped || unchecked(Environment.TickCount - at) > 1500) return; // the user has long given up
                    Shell.Claim(); failed = false; Guard(ToggleNow); if (failed) Windows_();
                }));
            }); key.Arm(true); listen = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) }; listen.Tick += delegate { Listen(); }; Shell.ExplorerRestarted += Listen; Listen();
        }
        public void Stop()
        {
            if (stopped) return; stopped = true; if (current == this) current = null; key.Dispose(); // first: the key is Windows' own again
            listen.Stop(); Shell.ExplorerRestarted -= Listen; if (launcher != null) launcher.Dispose();
            prewarm.Stop(); Features.Changed -= OnFeatures; AppIndex.Changed -= OnApps; Shell.DisplaysChanged -= OnDisplays; Shell.FullscreenChanged -= OnFullscreen;
            Drop(); AppIndex.Release();
        }
        bool failed;
        void Guard(Action a) { try { a(); } catch (Exception e) { Log.Error("start menu", e); failed = true; Drop(); } }
        void Drop() { var w = window; window = null; if (w != null) try { w.Dispose(); } catch (Exception e) { Log.Error("start menu stop", e); } }
        void Make() { if (window == null) window = new StartWindow(); }
        void Later() { prewarm.Stop(); prewarm.Start(); }
        void ToggleNow()
        {
            Make(); if (window.IsOpen) { window.Close(true); return; } if (IslandWindow.BackToGame()) return;
            if (MissionModule.IsOpen) { MissionModule.Toggle(); if (MissionModule.IsOpen) return; } // it is only just opening
            LaunchpadModule.Dismiss(); SpotlightModule.Dismiss(); NotesModule.Dismiss(); MenuBarModule.Dismiss(); window.Open(); if (!window.IsOpen) failed = true; AppIndex.Refresh();
        }
        void OnApps() { if (window == null) { Later(); return; } window.Old = true; if (IsOpen) Guard(window.Again); else Later(); }
        void OnFeatures() { if (window == null || window.Light == Theme.Light) return; Guard(Drop); Later(); }
        // Over a game the panel itself may have caused the change: the game gave up the focus and with it its own resolution.
        void OnDisplays()
        {
            bool again = IsOpen && window.Above; if (window != null) Guard(delegate { window.Close(false); }); if (window != null) window.Old = true; Later();
            if (again) { Shell.Claim(); Guard(ToggleNow); }
        }
        // A program that has become full-screen under the panel closes it; over one that already was, the panel was asked for.
        void OnFullscreen() { if (IsOpen && !window.Above && Shell.IsFullscreen(window.Monitor)) Guard(delegate { window.Close(false); }); }
        // Start of Windows has opened although nobody asked for it: the key press did not come to us. That happens when a program that
        // runs as administrator is in front, or when Windows has taken the hook away. Our panel comes instead; Start closes by itself.
        bool granted; DispatcherTimer listen;
        void OnLauncher(bool visible)
        {
            if (stopped) return;
            if (visible)
            {
                if (granted || WinKey.Take()) { granted = true; return; } if (!launcher.Visible) return; // gone again
                // While Start is open, Windows gives the focus to nobody else. Esc closes it; our panel opens when it is gone.
                replace = Environment.TickCount; Native.KeyCombo(0x1B); return;
            }
            granted = false; if (unchecked(Environment.TickCount - replace) > 1500) return; replace = Environment.TickCount - 100000;
            Shell.Claim(); failed = false; Guard(delegate { if (!IsOpen) ToggleNow(); if (IsOpen) window.Insist(); });
        }
        int replace = Environment.TickCount - 100000;
        // Right after logon Windows may not be ready for this yet, and a new Explorer does not know us.
        void Listen() { if (stopped) return; if (launcher != null) launcher.Dispose(); granted = false; launcher = new Launcher(OnLauncher); if (launcher.Works) listen.Stop(); else listen.Start(); }
    }

    // ==================================================================== Start of Windows opens
    // IAppVisibility, documented: tells when Start becomes visible, whatever has opened it.
    class Launcher : Launcher.IEvents, IDisposable
    {
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher; readonly Action<bool> changed; IVisibility source; uint cookie; bool done;
        public bool Works { get { return source != null && cookie != 0; } }
        public bool Visible { get { int v; return source != null && source.IsLauncherVisible(out v) == 0 && v != 0; } }
        static bool told;
        public Launcher(Action<bool> changed)
        {
            this.changed = changed;
            try { source = (IVisibility)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7E5FE3D9-985F-4908-91F9-EE19F9FD1514"))); int e = source.Advise(this, out cookie); if (e != 0 && !told) { told = true; Log.Write("start menu: no word of Start, " + e.ToString("X")); } }
            catch (Exception e) { if (!told) Log.Error("start menu", e); told = true; source = null; }
        }
        int IEvents.AppVisibilityOnMonitorChanged(IntPtr monitor, int before, int now) { return 0; }
        int IEvents.LauncherVisibilityChange(int visible) { ui.BeginInvoke(DispatcherPriority.Send, new Action(delegate { if (!done) changed(visible != 0); })); return 0; }
        public void Dispose() { if (done) return; done = true; if (source != null) try { if (cookie != 0) source.Unadvise(cookie); Marshal.ReleaseComObject(source); } catch (Exception e) { Log.Error("start menu stop", e); } source = null; }

        [ComImport, Guid("2246EA2D-CAEA-4444-A3C4-6DE827E44313"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IVisibility
        {
            [PreserveSig] int GetAppVisibilityOnMonitor(IntPtr monitor, out int mode);
            [PreserveSig] int IsLauncherVisible(out int visible);
            [PreserveSig] int Advise(IEvents to, out uint cookie);
            [PreserveSig] int Unadvise(uint cookie);
        }
        [ComImport, ComVisible(true), Guid("6584CE6B-7D82-49C2-89C9-C6BC02BA8C38"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IEvents
        {
            [PreserveSig] int AppVisibilityOnMonitorChanged(IntPtr monitor, int before, int now);
            [PreserveSig] int LauncherVisibilityChange(int visible);
        }
    }

    // ==================================================================== the Windows key
    // A keyboard hook of the system (nothing is loaded into other programs), on its own thread that does nothing else, so keys are
    // never held up. It looks only at whether a key is the Windows key; nothing is kept or written down.
    // Windows opens Start when the key is let go and no other key came in between. So the release is held back and sent again after an
    // empty key press, which Windows then takes for a combination.
    class WinKey : IDisposable
    {
        public const int Mark = 0x4D534B; const ushort Empty = 0xE8; // a key code that nothing uses
        // Win+Tab was taken by Switch.cs, so this hook did not see that another key came in between.
        public static volatile bool Used;
        public static bool Blank() { var i = new INPUT[2]; for (int n = 0; n < 2; n++) { i[n].Type = 1; i[n].Extra = new IntPtr(Mark); i[n].Key = Empty; i[n].Flags = n == 0 ? 0u : 2u; } return SendInput(2, i, Marshal.SizeOf(typeof(INPUT))) == 2; }
        readonly Action pressed; readonly LookNative.HookProc proc; readonly Thread thread; Dispatcher disp; DispatcherTimer again; IntPtr handle; bool on, alone; readonly int size = Marshal.SizeOf(typeof(INPUT));

        public WinKey(Action pressed)
        {
            this.pressed = pressed; proc = Proc; var ready = new ManualResetEvent(false);
            thread = new Thread(delegate ()
            {
                disp = Dispatcher.CurrentDispatcher;
                // Windows takes a hook away without a word when it was once too slow, for example after sleep.
                again = new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Normal, delegate { if (on && !Down()) { Off(); Set(); } }, disp); again.Stop();
                ready.Set(); Dispatcher.Run(); Off();
            }) { IsBackground = true, Name = "WinKey", Priority = ThreadPriority.Highest };
            thread.SetApartmentState(ApartmentState.STA); thread.Start(); ready.WaitOne();
        }
        public void Arm(bool want) { disp.BeginInvoke(DispatcherPriority.Send, new Action(delegate { if (on == want) return; on = want; if (on) { Set(); again.Start(); } else { again.Stop(); Off(); } })); }
        void Set() { alone = false; handle = LookNative.SetWindowsHookEx(13, proc, LookNative.GetModuleHandle(null), 0); if (handle == IntPtr.Zero) Log.Write("start menu: no hook, error " + Marshal.GetLastWin32Error()); }
        void Off() { if (handle != IntPtr.Zero) LookNative.UnhookWindowsHookEx(handle); handle = IntPtr.Zero; }
        public void Dispose() { on = false; disp.BeginInvokeShutdown(DispatcherPriority.Send); thread.Join(1500); }
        // The UI thread has taken the press. While it does not, further presses go to Windows: the key is never dead.
        public void Taken() { waiting = false; }
        // Ctrl+Esc, or our own request: Start of Windows may open now.
        static int allowed = Environment.TickCount - 100000; public static void Allow() { allowed = Environment.TickCount; }
        public static bool Take() { bool a = unchecked(Environment.TickCount - allowed) < 5000; allowed = Environment.TickCount - 100000; return a; } // good for one time
        volatile bool waiting; int lastDown = Environment.TickCount - 100000;
        static bool Is(int k) { return (DockNative.GetAsyncKeyState(k) & 0x8000) != 0; }
        static bool Down() { return Is(0x5B) || Is(0x5C); }

        IntPtr Proc(int code, IntPtr w, IntPtr l)
        {
            if (code == 0) try { if (Marshal.ReadIntPtr(l, 16).ToInt64() != Mark && Handle(w.ToInt32(), Marshal.ReadInt32(l))) return new IntPtr(1); } catch { }
            return LookNative.CallNextHookEx(IntPtr.Zero, code, w, l);
        }
        bool Handle(int msg, int vk)
        {
            bool win = vk == 0x5B || vk == 0x5C, down = msg == 0x100 || msg == 0x104;
            if (!win) { if (down) { alone = false; if (vk == 0x1B && Is(0x11)) Allow(); } return false; }
            // Held down it repeats; that changes nothing. After Win+L Windows may still take it for held down, so the time counts too.
            if (down) { int now = Environment.TickCount; bool repeat = Down() && unchecked(now - lastDown) < 1200; lastDown = now; if (!repeat) { alone = !Is(0x10) && !Is(0x11) && !Is(0x12); Used = false; } return false; }
            if (Used) { Used = false; alone = false; }
            if (!alone) return false; alone = false; if (waiting) return false;
            var i = new INPUT[3]; for (int n = 0; n < 3; n++) { i[n].Type = 1; i[n].Extra = new IntPtr(Mark); i[n].Key = n < 2 ? Empty : (ushort)vk; i[n].Flags = n == 0 ? 0u : n == 1 ? 2u : 3u; } // the Windows keys are "extended" ones
            if (SendInput(3, i, size) != 3) return false; // then Start opens as always
            waiting = true; pressed(); return true;
        }
        [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public ushort Key; [FieldOffset(10)] public ushort Scan; [FieldOffset(12)] public uint Flags; [FieldOffset(16)] public uint Time; [FieldOffset(24)] public IntPtr Extra; }
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);
    }

    // ==================================================================== pinned programs
    class StartPin { public string Id, Folder; public List<string> Items; public bool IsFolder { get { return Items != null; } } } // Id: as in AppEntry
    static class StartPins
    {
        // One line for each: a program, "+name" begins a folder and "-" ends it.
        static string FileName { get { return Path.Combine(Log.Dir, "start.txt"); } }
        public static List<StartPin> List; // null until read or taken over
        public static bool Failed;         // the file is there but cannot be read just now; tried again at the next opening
        static bool importing; static readonly List<Action> waiting = new List<Action>();
        const string Head = "# MacShell";  // so that an empty list differs from a file that was lost

        static string Whole(string s) { return s != null && s.IndexOf('\0') < 0 && s.Trim().Length > 0 ? s : null; }
        public static void Load(Action done)
        {
            if (List != null) return;
            try
            {
                string s = Exchange.Read(FileName); Failed = false; string w = Whole(s); if (s != null && w == null) { Log.Write("start pins damaged, taking the copy"); try { w = Whole(Exchange.Read(FileName + ".bak")); } catch (IOException) { } }
                if (w != null) { List = Parse(w); return; }
            }
            catch (Exception e) { Log.Error("start pins", e); Failed = true; return; }
            if (!AppIndex.Loaded) return; waiting.Add(done); if (importing) return; importing = true; var ui = Dispatcher.CurrentDispatcher; var apps = AppIndex.All;
            var t = new Thread(delegate ()
            {
                List<string> l = null; try { l = Import(apps); } catch (Exception e) { Log.Error("start menu import", e); }
                bool real = l != null && l.Count > 0; if (!real) try { l = StartUsed.Find(apps).Take(16).Select(a => a.Id).ToList(); } catch (Exception) { l = new List<string>(); }
                ui.BeginInvoke(new Action(delegate { importing = false; var w = waiting.ToList(); waiting.Clear(); if (List == null) { List = l.Select(i => new StartPin { Id = i }).ToList(); if (real) Save(); } foreach (var a in w) a(); })); // not real: Windows is asked again at the next start
            });
            t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
        }
        internal static List<StartPin> Parse(string s)
        {
            var l = new List<StartPin>(); StartPin f = null;
            foreach (string x in s.Split('\n').Select(i => i.TrimEnd('\r')).Where(i => i.Length > 0 && i[0] != '#'))
                if (x[0] == '+') { f = new StartPin { Folder = x.Substring(1), Items = new List<string>() }; l.Add(f); } else if (x == "-") f = null; else if (f != null) f.Items.Add(x); else l.Add(new StartPin { Id = x });
            return l;
        }
        internal static string Write(List<StartPin> l) { var b = new StringBuilder(Head + "\r\n"); foreach (var p in l) if (p.IsFolder) { b.Append("+" + Regex.Replace(p.Folder, @"[\r\n]", " ") + "\r\n"); foreach (string i in p.Items) b.Append(i + "\r\n"); b.Append("-\r\n"); } else b.Append(p.Id + "\r\n"); return b.ToString(); }
        public static void Save() { if (List == null) return; try { Exchange.Write(FileName, Write(List), true); } catch (Exception e) { Log.Error("start pins", e); } }

        // The list that Windows itself gives out. It has no folders: what was in one stands in its place.
        static List<string> Import(List<AppEntry> apps)
        {
            string f = Path.Combine(Log.Dir, "start-import.json"); try { File.Delete(f); } catch { }
            using (var p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command \"Export-StartLayout -Path '" + f.Replace("'", "''") + "'\"") { UseShellExecute = false, CreateNoWindow = true })) if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } return null; }
            if (!File.Exists(f)) return null; string s = File.ReadAllText(f, Encoding.UTF8); File.Delete(f); var l = new List<string>(); dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (Match m in Regex.Matches(s, "\"(packagedAppId|desktopAppId|desktopAppLink)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
            {
                string v = Regex.Replace(m.Groups[2].Value, @"\\(u[0-9a-fA-F]{4}|.)", x => x.Groups[1].Length == 5 ? ((char)Convert.ToInt32(x.Groups[1].Value.Substring(1), 16)).ToString() : x.Groups[1].Value); AppEntry a;
                if (m.Groups[1].Value != "desktopAppLink") a = apps.FirstOrDefault(i => string.Equals(i.Id, v, StringComparison.OrdinalIgnoreCase));
                else
                {
                    v = Environment.ExpandEnvironmentVariables(v); string name = Path.GetFileNameWithoutExtension(v), target = null; try { if (File.Exists(v)) target = (string)shell.CreateShortcut(v).TargetPath; } catch (Exception) { }
                    var same = apps.Where(i => string.Equals(i.Name, name, StringComparison.CurrentCultureIgnoreCase)).ToList();
                    a = same.FirstOrDefault(i => string.Equals(i.Target, target, StringComparison.OrdinalIgnoreCase)) ?? same.FirstOrDefault() ?? (string.IsNullOrEmpty(target) ? null : apps.FirstOrDefault(i => string.Equals(i.Target, target, StringComparison.OrdinalIgnoreCase)));
                }
                if (a != null && !l.Contains(a.Id)) l.Add(a.Id);
            }
            return l;
        }
    }

    // What the user starts most, from the counters that Windows keeps for its own Start menu.
    static class StartUsed
    {
        public static List<AppEntry> Find(List<AppEntry> apps)
        {
            var by = new Dictionary<AppEntry, double>(); var ids = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase); foreach (var a in apps) { ids[a.Id] = a; if (a.IsFile && !ids.ContainsKey(a.Target)) ids[a.Target] = a; }
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count"))
                if (k != null) foreach (string n in k.GetValueNames())
                    {
                        var b = k.GetValue(n) as byte[]; if (b == null || b.Length < 68) continue; string s = Turn(n); AppEntry a; if (!ids.TryGetValue(s, out a) && !ids.TryGetValue(Full(s), out a)) continue;
                        long t = BitConverter.ToInt64(b, 60); if (t <= 0) continue; double days; try { days = Math.Max(0, (DateTime.UtcNow - DateTime.FromFileTimeUtc(t)).TotalDays); } catch (ArgumentOutOfRangeException) { continue; }
                        double v = (BitConverter.ToInt32(b, 4) * 3 + Math.Min(600, BitConverter.ToUInt32(b, 12) / 60000.0)) * Math.Exp(-days / 10), o; by[a] = by.TryGetValue(a, out o) ? o + v : v;
                    }
            return by.Where(x => x.Value > 0.5).OrderByDescending(x => x.Value).Select(x => x.Key).ToList();
        }
        static string Turn(string s) { return new string(s.Select(c => c >= 'a' && c <= 'z' ? (char)('a' + (c - 'a' + 13) % 26) : c >= 'A' && c <= 'Z' ? (char)('A' + (c - 'A' + 13) % 26) : c).ToArray()); }
        // {folder}\rest as a path
        static string Full(string s)
        {
            Guid g; if (s.Length < 39 || s[0] != '{' || s[37] != '}' || !Guid.TryParse(s.Substring(0, 38), out g)) return s; IntPtr p; if (SHGetKnownFolderPath(ref g, 0x4000, IntPtr.Zero, out p) != 0) return s;
            try { return Marshal.PtrToStringUni(p) + s.Substring(38); } finally { Marshal.FreeCoTaskMem(p); }
        }
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    }

    // ==================================================================== the panel
    // As in the search: SpotPlate (blur, clicks go through) and above it a WPF window. Both are kept, hidden.
    class StartWindow : IDisposable
    {
        const double Tall = 760, Radius = Theme.PanelRadius, Pad = 44, Side = 22, CellW = 88, CellH = 94, Pic = 48, Field = 56, Foot = 56; const int Cols = 8; const double Wide = Cols * CellW + 2 * Side + 2;
        class Cell { public AppEntry App; public StartPin Pin; public string Where; public Border View; public Image Icon; public List<KeyValuePair<AppEntry, Image>> Minis; }

        readonly Window win; readonly IntPtr hwnd; readonly SpotPlate plate; readonly DockGlass glass; readonly ScaleTransform zoom = new ScaleTransform(1, 1); readonly SpotShadow shadow; readonly Border panel;
        readonly TextBox box; readonly MacText hint; readonly ScrollViewer scroll, results; readonly StackPanel home = new StackPanel { Margin = new Thickness(Side, 0, Side, 14) }, list = new StackPanel { Margin = new Thickness(10, 2, 10, 10) };
        readonly Grid middle = new Grid { ClipToBounds = true }; readonly Canvas layer = new Canvas { IsHitTestVisible = false }; readonly Border mark; readonly Grid cover; Border card; WrapPanel inside; StartPin open; TextBox title;
        readonly DispatcherTimer watch; readonly SpotFiles files = new SpotFiles(); readonly DockWorker worker = new DockWorker(); readonly Dispatcher ui = Dispatcher.CurrentDispatcher; WrapPanel pinned;
        List<Cell> cells = new List<Cell>(), inner = new List<Cell>(); Cell chosen; Dictionary<string, AppEntry> known = new Dictionary<string, AppEntry>();
        List<SpotHit> hits = new List<SpotHit>(), found = new List<SpotHit>(); int selected = -1, serial, shownAt, away, frames; bool moved, focused, hidden = true, disposed, searching, noIndex, held; IntPtr before; POINT origin, rest; double tall = Tall; DockMenu menu;
        readonly Dictionary<AppEntry, KeyValuePair<BitmapSource, BitmapSource>> icons = new Dictionary<AppEntry, KeyValuePair<BitmapSource, BitmapSource>>(); int px; volatile int run;
        public bool Old = true; // the programs have changed since the panel was filled
        public bool IsOpen { get; private set; } public MonitorInfo Monitor { get; private set; }
        internal readonly bool Light = Theme.Light; internal static double LastOpen; readonly Stopwatch opening = new Stopwatch(); // for the tests

        public StartWindow()
        {
            plate = new SpotPlate(); glass = DockGlass.Create(plate.Handle);
            box = new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Theme.Text, CaretBrush = Theme.Accent, SelectionBrush = Theme.Accent, FontFamily = Theme.Font, FontSize = 18, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 200, ContextMenu = null, Padding = new Thickness(0), FocusVisualStyle = null };
            AutomationProperties.SetName(box, "Поиск"); hint = new MacText { Text = "Поиск программ, файлов и параметров", FontFamily = Theme.Font, FontSize = 18, Foreground = Theme.SubText, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0), IsHitTestVisible = false };
            var field = new Grid { Margin = new Thickness(Side + 4, 0, Side, 0) }; field.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) }); field.ColumnDefinitions.Add(new ColumnDefinition());
            field.Children.Add(new MacText { Text = "\uE721", FontFamily = Theme.Icons, FontSize = 17, Foreground = Theme.SubText, VerticalAlignment = VerticalAlignment.Center }); Grid.SetColumn(hint, 1); Grid.SetColumn(box, 1); field.Children.Add(hint); field.Children.Add(box);
            scroll = new ScrollViewer { Content = home, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }; results = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, Visibility = Visibility.Collapsed };
            scroll.PreviewMouseWheel += delegate (object s, MouseWheelEventArgs e) { e.Handled = true; scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta * 0.8); };
            cover = new Grid { Visibility = Visibility.Collapsed, Background = Theme.Duo(0x8C000000, 0x40000000) }; cover.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e) { if (e.OriginalSource == cover) Shut(); };
            mark = new Border { Width = 3, Height = 52, CornerRadius = new CornerRadius(1.5), Background = Theme.Accent, Visibility = Visibility.Collapsed }; layer.Children.Add(mark);
            middle.Children.Add(scroll); middle.Children.Add(results); middle.Children.Add(cover); middle.Children.Add(layer);
            Func<Border> rule = () => new Border { Height = 1, Background = Theme.Rule };
            var all = new Grid(); foreach (double h in new[] { Field, 1, 0, 1, Foot }) all.RowDefinitions.Add(new RowDefinition { Height = h == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(h) });
            FrameworkElement[] rows = { field, rule(), middle, rule(), Footer() }; for (int i = 0; i < rows.Length; i++) { Grid.SetRow(rows[i], i); all.Children.Add(rows[i]); }
            panel = new Border { Child = all, Width = Wide, Height = Tall, CornerRadius = new CornerRadius(Radius), Background = glass != null ? Theme.Glass : Theme.Solid, BorderBrush = Theme.Rim, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top };
            shadow = new SpotShadow(Radius) { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
            var root = new Grid { Margin = new Thickness(Pad), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; root.Children.Add(shadow); root.Children.Add(panel); var outer = new Grid { LayoutTransform = zoom }; outer.Children.Add(root);
            win = new Window { Title = "Меню MacShell", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Content = outer, UseLayoutRounding = true, Width = 10, Height = 10, Left = -32000, Top = -32000 };
            TextOptions.SetTextRenderingMode(win, TextRenderingMode.Grayscale); hwnd = new WindowInteropHelper(win).EnsureHandle();
            Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64() | Native.WS_EX_TOOLWINDOW)); int on = 1; foreach (var h in new[] { hwnd, plate.Handle }) Native.DwmSetWindowAttribute(h, 3, ref on, 4); // no transitions
            HwndSource.FromHwnd(hwnd).AddHook(Proc);
            box.TextChanged += delegate { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; if (IsOpen) { moved = false; Find(); } };
            win.PreviewKeyDown += OnKey; watch = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) }; watch.Tick += delegate { Watch(); }; files.Warm(); Person();
        }
        IntPtr Proc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) { if (msg == 0x10 && !disposed) { handled = true; Close(true); } return IntPtr.Zero; } // WM_CLOSE, also Alt+F4: the window is used again

        // ---------------------------------------------------------------- open and close
        public bool Above;                                          // opened over a full-screen program
        public void Front() { Native.SetForegroundWindow(hwnd); box.Focus(); }
        // Opened in place of Start, which may take the focus only a moment later.
        int insist = Environment.TickCount - 100000; public void Insist() { insist = Environment.TickCount; }
        public void Open()
        {
            opening.Restart(); var all = MonitorInfo.All(); POINT p; Native.GetCursorPos(out p);
            var mon = all.FirstOrDefault(m => p.X >= m.Bounds.Left && p.X < m.Bounds.Right && p.Y >= m.Bounds.Top && p.Y < m.Bounds.Bottom) ?? all.FirstOrDefault(m => m.Primary) ?? all.FirstOrDefault(); if (mon == null) return;
            Monitor = mon; Above = Shell.IsFullscreen(mon); before = Native.GetForegroundWindow(); if (Native.Class(before) == "Windows.UI.Core.CoreWindow") before = Shell.Behind; IsOpen = true; focused = moved = leaving = false; away = 0; shownAt = Environment.TickCount; rest = p;
            MissionStage.Cloak(hwnd, true); MissionStage.Cloak(plate.Handle, true); // it would show the picture from the last time
            box.Text = ""; Home(); if (Old || StartPins.List == null) Fill(); else Used(); scroll.ScrollToTop();
            var r = mon.Inner; r.Bottom = Math.Min(r.Bottom, mon.Bounds.Bottom - DockModule.Room(mon)); double k = mon.Scale; int gap = (int)Math.Round(10 * k); tall = Math.Min(Tall, Math.Floor((r.Height - 2 * gap) / k)); panel.Height = tall;
            int w = (int)Math.Ceiling((Wide + 2 * Pad) * k), h = (int)Math.Ceiling((tall + 2 * Pad) * k), x = r.Left + (int)Math.Round((r.Width - Wide * k) / 2), y = r.Bottom - gap - (int)Math.Round(tall * k), pad = (int)Math.Round(Pad * k); origin = new POINT { X = x, Y = y };
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x - pad, y - pad, w, h, Native.SWP_NOACTIVATE);
            double unit = k / HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice.M11; zoom.ScaleX = zoom.ScaleY = unit; // WPF may already count in the pixels of that monitor
            win.Show(); shadow.Fit(Wide, tall); win.UpdateLayout(); int pw = (int)Math.Round(Wide * k), ph = (int)Math.Round(tall * k); Native.SetWindowPos(plate.Handle, IntPtr.Zero, x, y, pw, ph, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER); if (glass != null) glass.Shape(0, pw, ph, Radius * k);
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x - pad, y - pad, w, h, Native.SWP_NOACTIVATE); Native.SetWindowPos(plate.Handle, hwnd, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            Native.SetForegroundWindow(hwnd); box.Focus(); foreach (int key in Buttons) DockNative.GetAsyncKeyState(key); // forget earlier presses
            hidden = true; frames = 0; CompositionTarget.Rendering -= Drawn; CompositionTarget.Rendering += Drawn; watch.Start(); files.Warm(); DockModule.Call(mon);
        }
        static readonly int[] Buttons = { 1, 2, 4 };
        void Drawn(object s, EventArgs e) { if (++frames >= 2) Reveal(); }
        void Reveal()
        {
            CompositionTarget.Rendering -= Drawn; if (!hidden || !IsOpen) return; hidden = false;
            MissionStage.Cloak(plate.Handle, false); MissionStage.Cloak(hwnd, false); LastOpen = opening.Elapsed.TotalMilliseconds; Keyboard.Focus(box);
        }
        public void Close(bool giveBack)
        {
            if (!IsOpen) return; DockModule.Leave_(); Rename(); IsOpen = false; serial++; CompositionTarget.Rendering -= Drawn; watch.Stop(); Release(false); if (menu != null) menu.Dismiss();
            if (giveBack && Native.GetForegroundWindow() == hwnd && Native.IsWindow(before) && Native.IsWindowVisible(before) && !Native.IsIconic(before)) Native.SetForegroundWindow(before);
            win.Hide(); Native.ShowWindow(plate.Handle, Native.SW_HIDE); box.Text = ""; Home(); files.Rest();
        }
        // A press on our own Dock, bar or an island: the panel goes at the release. Closing gives the focus back to the game, and that
        // would take the mouse away from the button that is just being pressed.
        bool leaving; static readonly uint Me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        static bool Ours(POINT p) { uint pid; Native.GetWindowThreadProcessId(DockNative.WindowFromPoint(p), out pid); return pid == Me; }
        void Watch()
        {
            if (!IsOpen) return; if (hidden && unchecked(Environment.TickCount - shownAt) > 120) Reveal();
            bool now = false; foreach (int k in Buttons) now |= (DockNative.GetAsyncKeyState(k) & 0x8001) != 0; if (!now) held = false; // the low bit: a tap shorter than the interval
            if (leaving) { if (!now) Close(false); return; }
            if (Old) Again();
            if (now && !held)
            {
                held = true; POINT p; Native.GetCursorPos(out p); double k = Monitor.Scale;
                if (menu == null && (p.X < origin.X || p.Y < origin.Y || p.X >= origin.X + Wide * k || p.Y >= origin.Y + tall * k)) { if (Ours(p)) { leaving = true; return; } Close(false); return; } // the bar and the Dock never take the focus, so this is the only sign
            }
            if (dragging) Edge(); if (MissionModule.IsOpen || LaunchpadModule.IsOpen || SpotlightModule.IsOpen) { Close(false); return; }
            IntPtr f = Native.GetForegroundWindow(); if (f == hwnd) { focused = true; away = 0; return; } if (!focused && unchecked(Environment.TickCount - shownAt) >= 1500) { Close(false); return; }
            bool waiting = !focused && (f == before || f == IntPtr.Zero);
            if (unchecked(Environment.TickCount - insist) < 1200 && (waiting || Native.Class(f) == "Windows.UI.Core.CoreWindow")) { away = 0; Shell.Claim(); Front(); return; }
            if (waiting) { away = 0; if (!hidden && unchecked(Environment.TickCount - shownAt) < 1200) { Shell.Claim(); Front(); } return; } // a game does not always let go at the first word
            if (++away >= (f == IntPtr.Zero ? 24 : 4)) Close(false);
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true; run++; try { Close(false); } catch (Exception e) { Log.Error("start menu", e); }
            watch.Stop(); CompositionTarget.Rendering -= Drawn; files.Stop(); worker.Stop(); if (glass != null) glass.Dispose(); plate.DestroyHandle(); win.Close();
        }

        // ---------------------------------------------------------------- the programs
        static MacText Caption(string s, double top) { return new MacText { Text = s, FontFamily = Theme.Font, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text, Margin = new Thickness(12, top, 0, 6) }; }
        // The list or some icons have changed while the panel is open. Nothing is made anew under the user's hands: Watch tries again.
        List<AppEntry> shown;
        public void Again()
        {
            if (shown == AppIndex.All) { Old = false; LoadIcons(); return; } if (pressed != null || menu != null || (title != null && title.IsKeyboardFocused)) return;
            var c = chosen; Fill(); if (box.Text.Trim().Length > 0) Find(); else if (c != null && open == null) Choose(cells.FirstOrDefault(i => i.Where == c.Where && (c.App != null ? i.App != null && i.App.Id == c.App.Id : i.Pin == c.Pin)), false);
        }
        public void Fill()
        {
            Old = false; shown = AppIndex.All; known.Clear(); foreach (var a in AppIndex.All) known[a.Id] = a; StartPins.Load(delegate { if (!disposed) Fill(); });
            var was = open; double at = scroll.VerticalOffset; Release(false); home.Children.Clear(); cells = new List<Cell>(); chosen = null;
            if (!AppIndex.Loaded) { home.Children.Add(Caption("Загрузка программ…", 14)); return; }
            home.Children.Add(Caption("Закреплено", 14)); pinned = new WrapPanel { ItemWidth = CellW, ItemHeight = CellH }; home.Children.Add(pinned); bool any = false;
            foreach (var p in StartPins.List ?? new List<StartPin>()) { AppEntry a = null; if (p.IsFolder ? !p.Items.Any(known.ContainsKey) : !known.TryGetValue(p.Id, out a)) continue; any = true; Put(pinned, cells, new Cell { App = a, Pin = p, Where = "pin" }); }
            if (!any) { pinned.MinHeight = CellH; pinned.ItemWidth = double.NaN; pinned.Children.Add(new MacText { Text = StartPins.List == null ? StartPins.Failed ? "Не удалось прочитать список. Откройте меню ещё раз" : "Импорт из меню «Пуск»…" : "Перетащите сюда программу или выберите «Закрепить» в её меню", FontFamily = Theme.Font, FontSize = 13, Foreground = Theme.SubText, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }); }
            used = new WrapPanel { ItemWidth = CellW, ItemHeight = CellH }; usedHead = Caption("Часто используемые", 10); home.Children.Add(usedHead); home.Children.Add(used); usedList = null;
            int first = cells.Count; home.Children.Add(Caption("Все программы", 10)); var every = new WrapPanel { ItemWidth = CellW, ItemHeight = CellH }; home.Children.Add(every); foreach (var a in AppIndex.All) Put(every, cells, new Cell { App = a, Where = "all" });
            usedAt = first; Used(); scroll.ScrollToVerticalOffset(at); if (was != null && StartPins.List != null && StartPins.List.Contains(was) && was.Items.Any(known.ContainsKey)) Folder(was); else Shut(); LoadIcons();
        }
        WrapPanel used; MacText usedHead; List<AppEntry> usedList; int usedAt;
        // Read again at every opening; made anew only when it has changed.
        void Used()
        {
            if (used == null || !AppIndex.Loaded) return; List<AppEntry> l; try { l = StartUsed.Find(AppIndex.All).Take(Cols).ToList(); } catch (Exception e) { Log.Error("start menu", e); l = new List<AppEntry>(); }
            if (usedList != null && usedList.SequenceEqual(l)) return; int old = usedList == null ? 0 : usedList.Count; usedList = l; cells.RemoveRange(usedAt, old); used.Children.Clear();
            var n = new List<Cell>(); foreach (var a in l) Put(used, n, new Cell { App = a, Where = "used" }); cells.InsertRange(usedAt, n); usedHead.Visibility = l.Count == 0 ? Visibility.Collapsed : Visibility.Visible; Paint(n);
        }
        void Put(Panel to, List<Cell> l, Cell c)
        {
            FrameworkElement pic;
            if (c.App != null) pic = c.Icon = Picture(Pic);
            else
            {
                var four = new WrapPanel { ItemWidth = 18, ItemHeight = 18, Width = 36, Height = 36 }; c.Minis = new List<KeyValuePair<AppEntry, Image>>();
                foreach (var a in c.Pin.Items.Where(known.ContainsKey).Take(4).Select(i => known[i])) { var i = Picture(16); four.Children.Add(i); c.Minis.Add(new KeyValuePair<AppEntry, Image>(a, i)); }
                pic = new Border { Width = 45, Height = 45, CornerRadius = new CornerRadius(10.5), Background = Theme.Duo(0x38FFFFFF, 0x1F000000), Child = four, Margin = new Thickness(1.5) };
            }
            string name = c.App != null ? c.App.Name : c.Pin.Folder;
            var text = new MacText { Text = name, TipWhenTrimmed = c.App == null || c.App.Note == null, FontFamily = Theme.Font, FontSize = Theme.CaptionSize, Foreground = Theme.Text, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, LineHeight = 14.5, MaxHeight = 29, Width = CellW - 8, Margin = new Thickness(0, 3, 0, 0) };
            c.View = new Border { Width = CellW - 4, Height = CellH - 4, CornerRadius = new CornerRadius(Theme.CardRadius), Background = Brushes.Transparent, Child = new StackPanel { Margin = new Thickness(0, 6, 0, 0), Children = { pic, text } } }; pic.HorizontalAlignment = HorizontalAlignment.Center;
            AutomationProperties.SetName(c.View, name); if (c.App != null && c.App.Note != null) c.View.ToolTip = c.App.Name + " (" + c.App.Note + ")"; to.Children.Add(c.View); l.Add(c);
            c.View.MouseMove += delegate (object s, MouseEventArgs e) { if (pressed == c) { Drag(e.GetPosition(layer)); return; } POINT p; Native.GetCursorPos(out p); if (p.X == rest.X && p.Y == rest.Y) return; rest = p; Choose(c, false); };
            c.View.MouseLeave += delegate { if (chosen == c && pressed == null && menu == null) Choose(null, false); };
            c.View.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e) { e.Handled = true; pressed = c; pressAt = e.GetPosition(layer); if (c.View.CaptureMouse()) pic.Opacity = Theme.PressOpacity; };
            c.View.MouseLeftButtonUp += delegate (object s, MouseButtonEventArgs e) { e.Handled = true; if (pressed != c) return; bool was = dragging, over = c.View.IsMouseOver; Release(true); if (!was && over) Run(c); };
            c.View.LostMouseCapture += delegate { pic.Opacity = 1; if (pressed == c) Release(false); };
            c.View.MouseRightButtonUp += delegate (object s, MouseButtonEventArgs e) { e.Handled = true; Choose(c, false); Menu(c); };
        }
        static Image Picture(double size) { var i = new Image { Width = size, Height = size }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); return i; }
        void Choose(Cell c, bool show)
        {
            if (chosen == c) return; if (chosen != null) chosen.View.Background = Brushes.Transparent; chosen = c; if (c == null) return; c.View.Background = show ? Theme.FocusFill : Theme.Hover; if (show) c.View.BringIntoView();
        }
        void Run(Cell c) { if (c.App == null) { Folder(c.Pin); return; } AppIndex.Launch(c.App); Close(false); }

        // The Launchpad picture, made smaller once with a good filter: WPF would blur it.
        void LoadIcons()
        {
            Paint(cells); Paint(inner); int size = (int)Math.Round(Pic * MonitorInfo.All().Max(m => m.Scale)), r = ++run; if (size != px) { icons.Clear(); px = size; }
            KeyValuePair<BitmapSource, BitmapSource> x; var todo = AppIndex.All.Where(a => a.Big != null && !(icons.TryGetValue(a, out x) && x.Key == a.Big)).Select(a => new KeyValuePair<AppEntry, BitmapSource>(a, a.Big)).ToList(); foreach (var a in icons.Keys.Where(k => !known.ContainsValue(k)).ToList()) icons.Remove(a); if (todo.Count == 0) return;
            worker.Post(delegate
            {
                var done = new List<Tuple<AppEntry, BitmapSource, BitmapSource>>(); foreach (var a in todo) { if (r != run) return; done.Add(Tuple.Create(a.Key, a.Value, DockIcons.Resize(a.Value, size, size))); }
                ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate { if (r != run) return; foreach (var d in done) icons[d.Item1] = new KeyValuePair<BitmapSource, BitmapSource>(d.Item2, d.Item3); Paint(cells); Paint(inner); }));
            });
        }
        BitmapSource IconOf(AppEntry a) { KeyValuePair<BitmapSource, BitmapSource> x; return icons.TryGetValue(a, out x) ? x.Value : null; }
        void Paint(List<Cell> l) { foreach (var c in l) if (c.Icon != null) c.Icon.Source = IconOf(c.App); else foreach (var m in c.Minis) m.Value.Source = IconOf(m.Key); }

        // ---------------------------------------------------------------- a folder
        void Folder(StartPin f)
        {
            Shut(); open = f; inner = new List<Cell>(); Choose(null, false); int n = f.Items.Count(known.ContainsKey), cols = Math.Max(3, Math.Min(6, n > 12 ? 6 : 4));
            title = new TextBox { Text = f.Folder, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Theme.Text, CaretBrush = Theme.Accent, SelectionBrush = Theme.Accent, FontFamily = Theme.Font, FontSize = 17, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, MaxLength = 40, ContextMenu = null, FocusVisualStyle = null, MinWidth = 120, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
            AutomationProperties.SetName(title, "Название папки"); title.LostKeyboardFocus += delegate { Rename(); };
            inside = new WrapPanel { ItemWidth = CellW, ItemHeight = CellH, Width = cols * CellW }; foreach (var a in f.Items.Where(known.ContainsKey).Select(i => known[i]).ToList()) Put(inside, inner, new Cell { App = a, Pin = f, Where = "folder" });
            card = new Border { CornerRadius = new CornerRadius(Theme.PanelRadius), Background = Theme.Duo(0xFF2E2E31, 0xFFF7F7F9), BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), Padding = new Thickness(16, 14, 16, 12), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxHeight = 520,
                Child = new DockPanel { Children = { title, new ScrollViewer { Content = inside, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false } } } }; DockPanel.SetDock(title, Dock.Top);
            cover.Children.Add(card); cover.Visibility = Visibility.Visible; Paint(inner);
        }
        void Rename()
        {
            if (open == null || title == null) return; string s = title.Text.Trim(); if (s.Length == 0 || s == open.Folder) return; open.Folder = s; StartPins.Save();
            var c = cells.FirstOrDefault(i => i.Pin == open && i.App == null); if (c != null) { ((MacText)((StackPanel)c.View.Child).Children[1]).Text = s; AutomationProperties.SetName(c.View, s); }
        }
        void Shut() { Rename(); open = null; title = null; card = null; inside = null; if (chosen != null && inner.Contains(chosen)) chosen = null; inner = new List<Cell>(); cover.Children.Clear(); cover.Visibility = Visibility.Collapsed; if (IsOpen) box.Focus(); }

        // ---------------------------------------------------------------- moving with the mouse
        Cell pressed, into; bool dragging, after, first; Cell beside; Point pressAt, now; Image ghost;
        void Drag(Point p)
        {
            now = p; if (!dragging) { if ((p - pressAt).Length < 6) return; dragging = true; var src = pressed.App != null ? IconOf(pressed.App) : null; ghost = Picture(Pic); ghost.Source = src ?? Shot((FrameworkElement)((StackPanel)pressed.View.Child).Children[0]); ghost.Opacity = 0.85; layer.Children.Add(ghost); pressed.View.Opacity = 0.35; }
            Canvas.SetLeft(ghost, p.X - Pic / 2); Canvas.SetTop(ghost, p.Y - Pic / 2); Aim(p);
        }
        static BitmapSource Shot(FrameworkElement e)
        {
            int n = (int)Pic * 2; var v = new DrawingVisual(); using (var dc = v.RenderOpen()) dc.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.Uniform }, null, new Rect(0, 0, n, n)); var b = new RenderTargetBitmap(n, n, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b;
        }
        Rect Place(Cell c) { return new Rect(c.View.TranslatePoint(new Point(0, 0), layer), new Size(c.View.ActualWidth, c.View.ActualHeight)); }
        // Where it would go: into a folder, beside another one, or nowhere.
        void Aim(Point p)
        {
            if (into != null) into.View.Background = Brushes.Transparent; into = beside = null; first = false; mark.Visibility = Visibility.Collapsed; if (p.Y < 0 || p.Y > middle.ActualHeight || p.X < 0 || p.X > middle.ActualWidth) return;
            var l = inner; if (open != null) { var r = new Rect(card.TranslatePoint(new Point(0, 0), layer), new Size(card.ActualWidth, card.ActualHeight)); if (!r.Contains(p)) return; } // outside the card: out of the folder
            else { l = cells.Where(c => c.Where == "pin").ToList(); double low = pinned.TranslatePoint(new Point(0, pinned.ActualHeight), layer).Y; if (p.Y > low + 10) return; if (l.Count == 0) { first = pressed.App != null; return; } }
            var near = l.OrderBy(c => { var r = Place(c); double dx = p.X - (r.X + r.Width / 2), dy = p.Y - (r.Y + r.Height / 2); return dx * dx + 4 * dy * dy; }).FirstOrDefault(); if (near == null || near == pressed) return; var b = Place(near);
            if (open == null && pressed.App != null && near.Where == "pin" && (near.App == null || near.App.Id != pressed.App.Id) && Math.Abs(p.X - (b.X + b.Width / 2)) < 20 && Math.Abs(p.Y - (b.Y + 30)) < 26) { into = near; near.View.Background = Theme.FocusFill; return; }
            beside = near; after = p.X > b.X + b.Width / 2; Canvas.SetLeft(mark, (after ? b.Right + 2 : b.Left - 2) - 1.5); Canvas.SetTop(mark, b.Y + 4); mark.Visibility = Visibility.Visible;
        }
        // At the upper or lower edge the list moves on.
        void Edge() { if (open != null) return; double d = now.Y < 36 ? -14 : now.Y > middle.ActualHeight - 36 ? 14 : 0; if (d != 0) { scroll.ScrollToVerticalOffset(scroll.VerticalOffset + d); scroll.UpdateLayout(); Aim(now); } }
        void Release(bool drop)
        {
            if (pressed == null) return; var c = pressed; bool was = dragging; pressed = null; dragging = false; if (c.View.IsMouseCaptured) c.View.ReleaseMouseCapture(); if (!was) return;
            layer.Children.Remove(ghost); ghost = null; c.View.Opacity = 1; mark.Visibility = Visibility.Collapsed; if (into != null) into.View.Background = Brushes.Transparent; var i = into; var b = beside; bool f = first; into = beside = null; first = false; if (!drop || StartPins.List == null) return;
            bool outside = open != null && c.Where == "folder" && b == null && !Over(card); if (i == null && b == null && !outside && !f) return;
            Move(c.App != null ? c.App.Id : null, c.Where == "pin" || c.Where == "folder" ? c.Pin : null, i == null ? null : i.Pin, b == null ? null : b.Pin, b == null || b.App == null ? null : b.App.Id, after, outside); StartPins.Save(); Fill();
        }
        bool Over(FrameworkElement e) { return new Rect(e.TranslatePoint(new Point(0, 0), layer), new Size(e.ActualWidth, e.ActualHeight)).Contains(now); }
        // app: what is moved, null for a folder; from: its pin or its folder; into, or beside (its pin or folder, and which program there), or out of the folder.
        internal static void Move(string app, StartPin from, StartPin into, StartPin beside, string besideApp, bool after, bool outside)
        {
            var l = StartPins.List;
            if (app == null) { if (beside == null || beside == from) return; l.Remove(from); l.Insert(l.IndexOf(beside) + (after ? 1 : 0), from); return; }
            if (beside != null && besideApp == app) return;
            if (beside != null && beside.IsFolder && besideApp != null) { int o = beside.Items.IndexOf(app); if (o < 0) return; beside.Items.RemoveAt(o); beside.Items.Insert(beside.Items.IndexOf(besideApp) + (after ? 1 : 0), app); return; } // inside one folder
            if (into != null && into.IsFolder && into.Items.Contains(app)) return;
            if (outside) { int at = l.IndexOf(from) + 1; from.Items.Remove(app); l.Insert(at, new StartPin { Id = app }); Tidy(); return; }
            foreach (var p in l.ToList()) if (p.IsFolder) p.Items.Remove(app); else if (p.Id == app) l.Remove(p); // a program is pinned once
            if (into != null) { if (into.IsFolder) into.Items.Add(app); else { int at = l.IndexOf(into); l[at] = new StartPin { Folder = "Новая папка", Items = new List<string> { into.Id, app } }; } }
            else { int at = l.IndexOf(beside); l.Insert(at < 0 ? l.Count : at + (after ? 1 : 0), new StartPin { Id = app }); }
            Tidy();
        }
        // A folder with one program is that program.
        static void Tidy() { var l = StartPins.List; for (int i = l.Count - 1; i >= 0; i--) if (l[i].IsFolder && l[i].Items.Count < 2) { if (l[i].Items.Count == 0) l.RemoveAt(i); else l[i] = new StartPin { Id = l[i].Items[0] }; } }
        static bool Pinned(string id) { return StartPins.List != null && StartPins.List.Any(p => p.IsFolder ? p.Items.Contains(id) : p.Id == id); }

        // ---------------------------------------------------------------- menus
        void Menu(Cell c)
        {
            var m = new List<DockMenu.Entry>(); var a = c.App;
            if (a == null)
            {
                m.Add(new DockMenu.Entry("Открыть папку", delegate { Folder(c.Pin); })); m.Add(new DockMenu.Entry("Переименовать", delegate { Folder(c.Pin); title.Focus(); title.SelectAll(); }));
                m.Add(new DockMenu.Entry("Разобрать папку", delegate { var l = StartPins.List; int i = l.IndexOf(c.Pin); if (i < 0) return; l.RemoveAt(i); l.InsertRange(i, c.Pin.Items.Select(x => new StartPin { Id = x })); StartPins.Save(); Fill(); }));
            }
            else
            {
                m.Add(new DockMenu.Entry("Открыть", delegate { Run(c); }));
                if (a.IsFile) m.Add(new DockMenu.Entry("Запустить от имени администратора", delegate { AppIndex.Do(a.Name, delegate { Native.Open(a.Target, a.Args, Path.GetDirectoryName(a.Target), "runas"); }); Close(false); }));
                m.Add(null);
                if (c.Where == "folder") m.Add(new DockMenu.Entry("Убрать из папки", delegate { Move(a.Id, c.Pin, null, null, null, false, true); StartPins.Save(); Fill(); }));
                if (StartPins.List != null) m.Add(Pinned(a.Id) ? new DockMenu.Entry("Открепить", delegate { foreach (var p in StartPins.List.ToList()) if (p.IsFolder) p.Items.Remove(a.Id); else if (p.Id == a.Id) StartPins.List.Remove(p); Tidy(); StartPins.Save(); Fill(); }) : new DockMenu.Entry("Закрепить", delegate { StartPins.List.Add(new StartPin { Id = a.Id }); StartPins.Save(); Fill(); }));
                if (a.IsFile) m.Add(new DockMenu.Entry("Показать в Проводнике", delegate { AppIndex.Reveal(a.Target); Close(false); }));
                m.Add(new DockMenu.Entry("Удалить программу…", delegate { Go("Параметры", "ms-settings:appsfeatures"); }));
            }
            POINT q; Native.GetCursorPos(out q); Show(m, q.X, q.Y);
        }
        void Show(List<DockMenu.Entry> m, int cx, int bottom) { if (menu != null) menu.Dismiss(); menu = new DockMenu(m, hwnd, cx, bottom, Monitor, delegate { menu = null; }); }
        void Go(string name, string what) { AppIndex.Do(name, delegate { Native.Open(what, null, null); }); Close(false); }

        readonly MacText who = MenuBarModule.Label("", 13); readonly Border face = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 10, 0) };
        FrameworkElement Footer()
        {
            // Leave the six actions clear even with a long display name.
            who.MaxWidth = 380; who.TextTrimming = TextTrimming.CharacterEllipsis; who.TipWhenTrimmed = true;
            face.Background = Theme.Hover; var glyph = MenuBarModule.Glyph("\uE77B", 15); glyph.HorizontalAlignment = HorizontalAlignment.Center; face.Child = glyph;
            var user = new MenuBarModule.FlatButton(new StackPanel { Orientation = Orientation.Horizontal, Children = { face, who } }, new Thickness(8, 4, 14, 4), 10) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(user, "Учётная запись");
            user.Click += delegate { Up(user, new List<DockMenu.Entry> { new DockMenu.Entry("Параметры учётной записи", delegate { Go("Параметры", "ms-settings:yourinfo"); }), null, new DockMenu.Entry("Заблокировать экран", delegate { Close(false); MenuBarModule.Power("lock"); }), new DockMenu.Entry("Завершить сеанс…", delegate { Close(false); MenuBarModule.Power("out"); }) }); };
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Action<string, string, string> place = (icon, name, what) => { var b = Button(icon, name); b.Click += delegate { Go(name, what); }; row.Children.Add(b); };
            place("\uE8A5", "Документы", "shell:Personal"); place("\uE896", "Загрузки", "shell:Downloads"); place("\uE91B", "Изображения", "shell:My Pictures"); place("\uE8B7", "Личная папка", "shell:UsersFilesFolder"); place("\uE713", "Параметры Windows", "ms-settings:");
            var power = Button("\uE7E8", "Питание"); row.Children.Add(power);
            power.Click += delegate { Up(power, new List<DockMenu.Entry> { new DockMenu.Entry("Спящий режим", delegate { Close(false); MenuBarModule.Power("sleep"); }), new DockMenu.Entry("Перезагрузить…", delegate { Close(false); MenuBarModule.Power("restart"); }), new DockMenu.Entry("Выключить…", delegate { Close(false); MenuBarModule.Power("off"); }) }); };
            var g = new Grid { Margin = new Thickness(Side - 6, 0, Side - 6, 0) }; g.Children.Add(user); g.Children.Add(row); return g;
        }
        static MenuBarModule.FlatButton Button(string icon, string name) { var t = MenuBarModule.Glyph(icon, 16); t.HorizontalAlignment = HorizontalAlignment.Center; var b = new MenuBarModule.FlatButton(t, new Thickness(0), Theme.ControlRadius) { Width = 38, Height = 38, Margin = new Thickness(2, 0, 2, 0), ToolTip = name }; AutomationProperties.SetName(b, name); return b; }
        void Up(FrameworkElement b, List<DockMenu.Entry> m) { var p = b.PointToScreen(new Point(b.ActualWidth / 2, 0)); Show(m, (int)p.X, (int)p.Y - 4); }
        // The name and the picture of the account.
        void Person()
        {
            worker.Post(delegate
            {
                string name = Environment.UserName; BitmapSource b = null;
                try { IntPtr p; if (NetUserGetInfo(null, name, 10, out p) == 0) { string s = Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, 3 * IntPtr.Size)); NetApiBufferFree(p); if (!string.IsNullOrWhiteSpace(s)) name = s; } } catch (Exception e) { Log.Error("start menu", e); }
                try
                {
                    string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value, f; using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\" + sid)) f = k == null ? null : new[] { "Image96", "Image192", "Image208", "Image448" }.Select(n => k.GetValue(n) as string).FirstOrDefault(n => n != null && File.Exists(n));
                    if (f != null) { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.UriSource = new Uri(f); i.EndInit(); i.Freeze(); b = DockIcons.Resize(i, 64, 64); }
                }
                catch (Exception e) { Log.Error("start menu picture", e); }
                ui.BeginInvoke(new Action(delegate { who.Text = name; if (b != null) { face.Child = null; var i = new ImageBrush(b); RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); face.Background = i; } }));
            });
        }
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserGetInfo(string server, string user, int level, out IntPtr p);
        [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr p);

        // ---------------------------------------------------------------- search
        void Home() { Shut(); found.Clear(); noIndex = searching = false; hits = new List<SpotHit>(); selected = -1; list.Children.Clear(); Choose(null, false); results.Visibility = Visibility.Collapsed; scroll.Visibility = Visibility.Visible; }
        void Find()
        {
            string q = box.Text.Trim(); int n = ++serial; if (q.Length == 0) { Home(); return; } if (open != null) Shut();
            searching = SpotWindow.AsksFiles(q); if (!searching) found.Clear(); Show(q);
            if (searching) files.Find(q, delegate (List<SpotHit> l, bool failed)
            {
                if (n != serial || !IsOpen) return; searching = false; noIndex = failed; found = l; Show(q);
                files.Icons(l, (int)Math.Round(28 * Monitor.Scale), delegate { if (n == serial && IsOpen) foreach (var h in l) if (h.Place != null && h.Icon != null) h.Place.Child = SpotWindow.Picture(h); });
            });
        }
        void Show(string q)
        {
            string was = moved && selected >= 0 && selected < hits.Count ? hits[selected].Key : null, group = null; hits = SpotWindow.Gather(q, found, searching, noIndex); list.Children.Clear(); Native.GetCursorPos(out rest);
            for (int i = 0; i < hits.Count; i++)
            {
                var h = hits[i]; int n = i; if (h.Group != group) { list.Children.Add(SpotWindow.Head(h.Group, group == null)); group = h.Group; } list.Children.Add(SpotWindow.Line(h, Run));
                h.Row.MouseMove += delegate { POINT p; Native.GetCursorPos(out p); if (p.X == rest.X && p.Y == rest.Y) return; rest = p; moved = true; Select(n, false); };
            }
            scroll.Visibility = Visibility.Collapsed; results.Visibility = Visibility.Visible; int at = was == null ? -1 : hits.FindIndex(h => h.Key == was); if (at < 0) moved = false; selected = -1; Select(at >= 0 ? at : hits.FindIndex(h => h.Auto), at >= 0); if (at < 0) results.ScrollToTop();
        }
        void Select(int i, bool show)
        {
            if (i == selected) return; if (selected >= 0 && selected < hits.Count) SpotWindow.Paint(hits[selected], false); selected = i; if (i < 0) return; SpotWindow.Paint(hits[i], true); if (show) { if (i == 0) results.ScrollToTop(); else hits[i].Row.BringIntoView(); }
        }
        void Run(SpotHit h, bool reveal)
        {
            if (reveal) { if (h.File == null) { System.Media.SystemSounds.Beep.Play(); return; } AppIndex.Reveal(h.File); Close(false); return; }
            h.Run(); Close(h.Key == "="); // after the calculator the user goes on where he was
        }

        // ---------------------------------------------------------------- keys
        void OnKey(object s, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key; bool plain = Keyboard.Modifiers == ModifierKeys.None;
            if (title != null && title.IsKeyboardFocused) { if (key == Key.Enter || key == Key.Escape) { e.Handled = true; if (key == Key.Escape) title.Text = open.Folder; Rename(); box.Focus(); } return; }
            if (key == Key.Escape) { e.Handled = true; if (menu != null) menu.Dismiss(); else if (dragging) Release(false); else if (open != null) Shut(); else if (box.Text.Length > 0) box.Text = ""; else Close(true); return; }
            if (results.Visibility == Visibility.Visible)
            {
                if (key == Key.Down || (key == Key.Tab && plain)) { e.Handled = true; if (hits.Count > 0) { moved = true; Select(Math.Min(hits.Count - 1, selected + 1), true); } }
                else if (key == Key.Up || key == Key.Tab) { e.Handled = true; if (selected > 0) { moved = true; Select(selected - 1, true); } }
                else if (key == Key.Enter) { e.Handled = true; if (selected >= 0 && selected < hits.Count) Run(hits[selected], (Keyboard.Modifiers & ModifierKeys.Control) != 0); }
                return;
            }
            var l = open != null ? inner : cells; int at = chosen == null ? -1 : l.IndexOf(chosen);
            if (key == Key.Enter) { e.Handled = true; if (at >= 0) Run(l[at]); return; }
            if (l.Count == 0 || !(key == Key.Left || key == Key.Right || key == Key.Up || key == Key.Down || key == Key.Tab)) return; e.Handled = true; if (at < 0) { Choose(l[0], true); return; }
            if (key == Key.Left || (key == Key.Tab && !plain)) { if (at > 0) Choose(l[at - 1], true); return; } if (key == Key.Right || key == Key.Tab) { if (at < l.Count - 1) Choose(l[at + 1], true); return; }
            // The nearest one in the next row, whatever section that is in.
            var r = Place(l[at]); var rows = l.Select(c => new { c, p = Place(c) }).Where(x => key == Key.Down ? x.p.Y > r.Y + 10 : x.p.Y < r.Y - 10).ToList(); if (rows.Count == 0) { if (key == Key.Up) scroll.ScrollToTop(); return; }
            double y = key == Key.Down ? rows.Min(x => x.p.Y) : rows.Max(x => x.p.Y); Choose(rows.Where(x => Math.Abs(x.p.Y - y) < 2).OrderBy(x => Math.Abs(x.p.X - r.X)).First().c, true);
        }

        // ---------------------------------------------------------------- for the tests
        internal FrameworkElement Face { get { return panel; } } internal void Type(string s) { box.Text = s; } internal List<SpotHit> Hits { get { return hits; } } internal IntPtr Handle { get { return hwnd; } }
        internal string Where(string name) { var c = (open != null ? inner : cells).FirstOrDefault(i => (i.App != null ? i.App.Name : i.Pin.Folder) == name); if (c == null) return "-"; var p = c.View.PointToScreen(new Point(c.View.ActualWidth / 2, 34)); return (int)p.X + "," + (int)p.Y + " " + c.Where; }
        internal void OpenFolder(string name) { Folder(StartPins.List.First(p => p.Folder == name)); }
    }
}
