// What the taskbar of Windows can do besides, for the Dock: a file held over an icon brings the window forward, Win+1…9, and the
// progress that programs show on their button.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacShell
{
    partial class DockModule
    {
        // ---------------------------------------------------------------- something is dragged over the Dock
        // Held still over an icon for a moment, it brings the window of that program, to drop it there. Several windows: their pictures, and the one it is held over next.
        const int CarryAfter = 650, CarryNext = 450; // ms
        Item carryOn; IntPtr carryTile; int carryAt, carryTileAt, carryIn; bool carried; DispatcherTimer carryTimer;
        bool Carrying { get { return carryTimer != null && carryTimer.IsEnabled; } }
        void Carry(Item i)
        {
            if (i != null && (i.Kind != Kind.App || i.Wins.Count == 0)) i = null;
            if (i != carryOn) { carryOn = i; carryAt = Environment.TickCount; carried = false; }
            if (i == null || Carrying) return; if (carryTimer == null) carryTimer = Timer(50, Carrying_); carryTile = IntPtr.Zero; carryTimer.Start();
        }
        void Carrying_()
        {
            int now = Environment.TickCount; bool held = DockPeek.Pressed();
            if (stopped || !visible || !held || (carryOn == null && !Tiled)) { carryTimer.Stop(); carryOn = null; carried = false; if (!held || !visible) CloseTiles(); return; }
            if (carryOn != null && !carried && unchecked(now - carryAt) >= CarryAfter)
            {
                carried = true; carryOn.Wins.RemoveAll(w => !Native.IsWindow(w.Handle)); if (carryOn.Wins.Count == 0) return;
                if (carryOn.Wins.Count > 1 && Features.Active("peek")) { ShowTiles(carryOn, true); carryIn = now; carryTile = IntPtr.Zero; return; }
                CloseTiles(); Shell.Claim(); Raise(carryOn.Wins[0].Handle);
            }
            if (!Tiled) return; POINT p; Native.GetCursorPos(out p); IntPtr at = tiles.Holds(p) ? tiles.At(p) : IntPtr.Zero;
            if (at != carryTile) { carryTile = at; carryTileAt = now; }
            else if (at != IntPtr.Zero && unchecked(now - carryTileAt) >= CarryNext) { CloseTiles(); Shell.Claim(); Raise(at); return; }
            if (tiles.Holds(p) || carryOn == tilesOf) carryIn = now; else if (unchecked(now - carryIn) > PeekLeave * 2) CloseTiles();
        }

        // ---------------------------------------------------------------- Win+1…9 and Win+0, by the order of the Dock
        // Any thread, inside a keyboard hook: true when the key is taken. With Shift a new window, with Ctrl the window used last. Every other combination stays with Windows.
        static readonly bool[] keysDown = new bool[10]; static int keyAt;
        internal static bool Key(int vk, bool down)
        {
            if (vk < 0x30 || vk > 0x39) return false; int n = vk - 0x30; if (!down) { bool ours = keysDown[n]; keysDown[n] = false; return ours; }
            // Held down it repeats, also when the Windows key is up already. The time counts too: over a program with higher rights the release is missed.
            int now = Environment.TickCount; if (keysDown[n] && unchecked(now - keyAt) < 1200) { keyAt = now; return true; } keysDown[n] = false;
            var d = current; if (d == null || !d.ready || !Features.Active("dock")) return false;
            Func<int, bool> held = k => (DockNative.GetAsyncKeyState(k) & 0x8000) != 0; if (!(held(0x5B) || held(0x5C)) || held(0x12)) return false; bool shift = held(0x10), ctrl = held(0x11); if (shift && ctrl) return false; keyAt = now;
            if (!WinKey.Blank()) return false; WinKey.Used = true; keysDown[n] = true; // letting the Windows key go opens nothing now
            d.ui.BeginInvoke(DispatcherPriority.Send, new Action(delegate { try { d.Number(n == 0 ? 9 : n - 1, shift, ctrl); } catch (Exception e) { Log.Error("dock key", e); } })); return true;
        }
        void Number(int n, bool fresh, bool last)
        {
            if (stopped || n >= apps.Count) return; var i = apps[n]; i.Wins.RemoveAll(w => !Native.IsWindow(w.Handle)); CloseTiles(); StartModule.Dismiss(); Shell.Claim();
            if (fresh || i.Wins.Count == 0) Launch(i); else if (last) Raise(i.Wins[0].Handle); else Next(i);
        }
        // Brings the window; the one in front goes down, or gives way to the next one of the same program.
        void Next(Item i)
        {
            IntPtr h = i.Wins[0].Handle; bool active = !MissionModule.IsOpen && h == Shell.Foreground && !Native.IsIconic(h);
            if (!active) Raise(h);
            else if (i.Wins.Count == 1) Native.ShowWindowAsync(h, Native.SW_MINIMIZE);
            else Raise(i.Wins[i.Wins.Count - 1].Handle);
        }
        // As on the taskbar: Shift opens one more window, Ctrl+Shift starts the program as administrator; Windows asks before that.
        bool Modified(Item i)
        {
            Func<int, bool> held = k => (DockNative.GetAsyncKeyState(k) & 0x8000) != 0; if (i.Kind != Kind.App || !held(0x10) || held(0x12)) return false;
            CloseTiles(); tilesOff = i; if (held(0x11)) Elevate(i); else Launch(i); return true;
        }
        void Elevate(Item i) { var pin = PinOf(First(i)); Run(delegate { try { DockShell.Launch(pin, "runas"); } catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { } }, delegate { Notice("Не удалось запустить от имени администратора"); }); } // 1223: the user has said no

        // ---------------------------------------------------------------- a program is dropped on the Dock: it stays there
        int pinAt = -1; bool? programs; // the place among those that stay; whether only programs are dragged
        internal static bool Pinnable(string f)
        {
            if (f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return true; if (!f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return false;
            try { string id; var e = JumpList.Shortcut(f, out id); return (id != null && id.Contains("!")) || (e != null && e.Path != null && e.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)); } catch (Exception) { return false; }
        }
        bool PinHere(Item i, DragEventArgs e)
        {
            if (programs == null) { var f = e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null; programs = f != null && f.Length > 0 && f.Length <= 20 && f.All(n => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)); } // by the name only: reading a shortcut on a slow drive would stop the drag; the worker looks closer
            var effect = (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : DragDropEffects.Copy & e.AllowedEffects;
            if (programs != true || effect == DragDropEffects.None || (i != null && (i.Kind == Kind.Bin || (i.Kind == Kind.App && Math.Abs(CursorUnits().X - (i.L + i.R) / 2) < (i.R - i.L) / 4)))) { if (pinAt >= 0) { pinAt = -1; Kick(); } return false; }
            double x = CursorUnits().X; int at = apps.Count(a => First(a).Pin != null && (a.L + a.R) / 2 < x); SetDrop(null); if (at != pinAt) { pinAt = at; Kick(); } e.Effects = effect; e.Handled = true; return true;
        }
        void NoPinHere() { programs = null; if (pinAt < 0) return; pinAt = -1; Kick(); }
        double PinEdge() { var l = apps.Where(a => First(a).Pin != null).ToList(); return pinAt < l.Count ? l[pinAt].L : l.Count > 0 ? l[l.Count - 1].R : (cells.FirstOrDefault(c => c.Kind == Kind.App) ?? sep).L; }
        void PinFiles(string[] files, int slot)
        {
            var had = apps.Where(a => a.Pin != null).Select(a => a.Pin).ToList();
            Run(delegate
            {
                files = files.Where(Pinnable).ToArray(); if (files.Length == 0) { Post(delegate { Notice("Закрепить можно только программу"); }); return; }
                var l = new List<DockPin>(); foreach (string f in files) { var p = Known(had.Concat(l), f) ? null : DockPins.FromFile(f); if (p != null) l.Add(p); }
                Post(delegate { if (stopped) return; if (l.Count == 0) Notice("Уже в Dock"); else Add(l, slot); });
            }, delegate { Notice("Не удалось закрепить"); });
        }
        static bool Known(IEnumerable<DockPin> pins, string file)
        {
            string path = file, args = null, id = null; if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) { var e = JumpList.Shortcut(file, out id); path = e.Path; args = e.Args; }
            bool store = id != null && id.Contains("!"); return pins.Any(p => store ? Same(p.Aumid, id) : p.Target != null && Same(p.Target, path) && Same(p.Args ?? "", args ?? ""));
        }
        void Add(List<DockPin> l, int slot)
        {
            int at = Math.Min(slot, apps.Count(a => First(a).Pin != null));
            foreach (var p in l)
            {
                var i = apps.FirstOrDefault(a => a.Pin == null && a.Of == null && a.Wins.Count > 0 && (p.Aumid != null && p.Aumid.Contains("!") ? Same(a.Aumid, p.Aumid) : Match(p, a.Wins[0]))); // it is open: its icon moves there
                if (i != null) { apps.Remove(i); i.Pin = p; } else { i = NewItem(p); i.Tip = i.Name; i.Grow = 0; AskIcon(i); } apps.Insert(Math.Min(at++, apps.Count), i);
            }
            Normalize(); Save(); QueueScan();
        }

        // ---------------------------------------------------------------- a program that does not answer
        // "Завершить" asks its windows to close, so that it can offer to save. That does not help when it hangs. Also there with Shift held, as Option on a Mac.
        static bool Hung(IntPtr h) { return GenieNative.IsHungAppWindow(h) || Native.Class(h) == "Ghost"; }
        bool CanForce(Item i)
        {
            if (i.Exe != null && i.Exe.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase)) return false; // it is the desktop too
            return (DockNative.GetAsyncKeyState(0x10) & 0x8000) != 0 || i.Wins.Any(w => Hung(w.Handle) || Hung(Inner(w.Handle)));
        }
        // The window of a Store app is only a frame around the app itself.
        static IntPtr Inner(IntPtr h) { IntPtr c = Native.Class(h) == "ApplicationFrameWindow" ? Native.FindWindowEx(h, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null) : IntPtr.Zero; return c == IntPtr.Zero ? h : c; }
        static uint Owner(IntPtr h)
        {
            if (Native.Class(h) == "Ghost") h = DockNative.HungWindowFromGhostWindow(h); h = Inner(h); if (h == IntPtr.Zero || Native.Class(h) == "ApplicationFrameWindow") return 0; uint pid; Native.GetWindowThreadProcessId(h, out pid); return pid;
        }
        void Force(Item i)
        {
            var pids = i.Wins.Select(w => Owner(w.Handle)).Where(p => p != 0).Distinct().ToList(); if (pids.Count == 0) { Notice("Завершите её в Диспетчере задач"); return; }
            // Profiles of a browser and its web apps are icons of their own but one process.
            var also = apps.Where(a => a != i && a.Wins.Any(w => pids.Contains(Owner(w.Handle)))).Select(a => Called(a) == Called(i) ? "другие окна «" + Called(a) + "»" : "«" + Called(a) + "»").Distinct().ToList(); bool hung = i.Wins.Any(w => Hung(w.Handle) || Hung(Inner(w.Handle)));
            if (hung && also.Count == 0) { Force(pids); return; }
            MenuBarModule.Confirm("Завершить «" + Called(i) + "»?", (also.Count > 0 ? "Вместе с ней закроются " + string.Join(", ", also.Take(4)) + (also.Count > 4 ? " и ещё " + (also.Count - 4) : "") + ". " : "") + "Несохранённое пропадёт.", "Завершить", delegate { Force(pids); });
        }
        static string Called(Item i) { return i.Name ?? ""; }
        void Force(List<uint> pids)
        {
            Run(delegate { if (!End(pids)) Post(delegate { Notice("Не хватило прав, завершите её в Диспетчере задач"); }); QueueScanLater(); }, delegate { Notice("Не удалось завершить"); });
        }
        void QueueScanLater() { Post(delegate { if (!stopped) QueueScan(); }); }
        // false: one of them belongs to somebody with higher rights.
        internal static bool End(IEnumerable<uint> pids)
        {
            bool all = true; foreach (uint pid in pids)
                try { using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) { if (p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)) continue; p.Kill(); p.WaitForExit(3000); } }
                catch (ArgumentException) { } catch (InvalidOperationException) { } // it has ended itself
                catch (System.ComponentModel.Win32Exception) { all = false; }
            return all;
        }

        // ---------------------------------------------------------------- progress
        static readonly Brush ProgressBed = Theme.Frozen(0xB0, 0, 0, 0), ProgressDone = Theme.Frozen(255, 255, 255, 255), ProgressBad = Theme.Frozen(255, 0xFF, 0x5A, 0x50), ProgressHeld = Theme.Frozen(255, 0xFF, 0xC8, 0x32);
        static readonly Pen ProgressEdge = FrozenPen(Theme.Frozen(110, 255, 255, 255)); DispatcherTimer progressTimer;
        internal static void ProgressChanged() { var d = current; if (d == null || d.stopped) return; d.Kick(); foreach (var m in d.mirrors) m.Kick(); }
        // One for all windows of the icon: a failed one before a paused one before one that goes on.
        internal static TaskProgress Best(IEnumerable<TaskProgress> l) { return l.Where(p => p != null && p.State != 0).OrderBy(p => p.State == 4 ? 0 : p.State == 8 ? 1 : p.State == 2 ? 2 : 3).ThenByDescending(p => p.Value).FirstOrDefault(); }
        void DrawProgress(DrawingContext dc, Item i, double x, double y, double size)
        {
            var p = Best(i.Wins.Select(w => TaskBand.Of(w.Handle))); if (p == null) return;
            double s = size / Icon, wide = 40 * s, h = 7 * s, l = x + (size - wide) / 2, t = y + size - 13 * s; var bed = new Rect(l, t, wide, h); dc.DrawRoundedRectangle(ProgressBed, ProgressEdge, bed, h / 2, h / 2);
            double pad = 1.5 * s, room = wide - 2 * pad, tall = h - 2 * pad; Rect done;
            if (p.State == 1) { double at = clock.Elapsed.TotalSeconds * 0.55 % 1, part = room * 0.34; done = new Rect(l + pad + (room - part) * (0.5 - 0.5 * Math.Cos(at * 2 * Math.PI)), t + pad, part, tall); Again(); } // it does not say how much is left
            else done = new Rect(l + pad, t + pad, Math.Max(tall, room * Math.Min(1, p.Value / 65534.0)), tall);
            dc.DrawRoundedRectangle(p.State == 4 ? ProgressBad : p.State == 8 ? ProgressHeld : ProgressDone, null, done, tall / 2, tall / 2);
        }
        // Twelve pictures a second are enough for the running mark; the rest of the Dock stays still.
        void Again() { if (!Motion.Enabled) return; if (progressTimer == null) progressTimer = Timer(80, delegate { progressTimer.Stop(); Kick(); }); if (!progressTimer.IsEnabled) progressTimer.Start(); }

        // ---------------------------------------------------------------- recent files and commands of the program
        static IEnumerable<string> Ids(Item i, Item first)
        {
            foreach (string s in new[] { i.Aumid, first.Aumid, first.Pin == null ? null : first.Pin.Aumid }) if (!string.IsNullOrEmpty(s)) yield return s;
            if (i.Aumid != null && (i.Aumid.Contains("!") || i.Aumid.Contains("_crx_") || Profile(i.Aumid))) yield break; // not the list of the browser that runs it, nor of another user of it
            foreach (string exe in new[] { i.Exe, first.Pin == null ? null : first.Pin.Target }.Where(e => !string.IsNullOrEmpty(e)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                foreach (var a in AppIndex.All) if (a.Args == null && string.Equals(a.Target, exe, StringComparison.OrdinalIgnoreCase)) yield return a.Id;
                foreach (string s in JumpList.ForPath(exe)) yield return s;
            }
        }
        void Jumps(Item i, List<DockMenu.Entry> m)
        {
            var first = First(i); var pin = PinOf(first); string exe = i.Exe; int room = Math.Max(6, 16 - i.Wins.Count);
            foreach (var g in JumpList.Read(Ids(i, first)))
            {
                if (room <= 0) break; m.Add(new DockMenu.Entry(g.Title, null) { Head = true });
                foreach (var e in g.Entries.Take(room)) { var x = e; m.Add(new DockMenu.Entry(x.Text, delegate { Run(delegate { DockShell.Jump(pin, exe, x); }, delegate { Notice("Не удалось открыть"); }); })); room--; }
                m.Add(null);
            }
        }
    }

    // ITaskbarList3 in other programs: how far a download or a copy is. State: 0 none, 1 no measure, 2 going on, 4 failed, 8 paused; Value: up to 65534.
    class TaskProgress { public int State, Value; }
    static class TaskBand
    {
        static readonly Dictionary<IntPtr, TaskProgress> all = new Dictionary<IntPtr, TaskProgress>(); static int told;
        internal static Action Changed = DockModule.ProgressChanged; // UI thread
        public static TaskProgress Of(IntPtr h) { lock (all) { TaskProgress p; return all.TryGetValue(h, out p) ? p : null; } }
        // From the thread of the tray (Tray.cs).
        public static void Take(uint message, IntPtr window, long value, Dispatcher ui)
        {
            lock (all)
            {
                TaskProgress p; if (!all.TryGetValue(window, out p)) p = new TaskProgress(); int state = p.State, v = p.Value;
                if (message == 0x440) { v = (int)Math.Max(0, Math.Min(65534, value)); if (state == 0 || state == 1) state = 2; } else state = value == 1 || value == 2 || value == 4 || value == 8 ? (int)value : 0; // a value alone also makes it visible
                if (state == p.State && (v >> 9) == (p.Value >> 9)) { p.Value = v; if (state == 0) all.Remove(window); return; } // under one per cent: not worth a picture
                if (state == 0) all.Remove(window); else all[window] = new TaskProgress { State = state, Value = v };
                if (all.Count > 40) foreach (var h in all.Keys.Where(k => !Native.IsWindow(k)).ToList()) all.Remove(h);
            }
            if (System.Threading.Interlocked.Exchange(ref told, 1) != 0) return;
            ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate { System.Threading.Interlocked.Exchange(ref told, 0); if (Changed != null) Changed(); }));
        }
        public static void Clear() { lock (all) all.Clear(); }
    }
}
