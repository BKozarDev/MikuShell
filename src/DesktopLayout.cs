// Explorer may reflow its single desktop view when an AppBar changes a work area.
// Remember positions briefly, only on that transition. Never set Explorer's view
// flags, retain file names on disk, or continuously police the user's icon layout.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace MacShell
{
    internal static class DesktopLayout
    {
        internal sealed class Snapshot
        {
            internal List<MonitorInfo> Screens;
            internal IntPtr View;
            internal bool Restored;
            internal POINT Origin, Cell;
            internal int Mode, IconSize;
            internal readonly Dictionary<string, POINT> Positions = new Dictionary<string, POINT>();
        }

        [DllImport("shell32.dll")] static extern uint ILGetSize(IntPtr item);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref POINT point);
        static Snapshot saved;
        static bool protecting;
        static int generation, busy;
        static readonly string[] Edges = { "dock", "dockAll", "hide", "bar", "gaps", "stage" };

        internal static bool Changes(Config old, Config next, bool first)
        {
            if (first) return next.Wanted("dock") || next.Wanted("stage") || next.Wanted("gaps") || next.Wanted("bar");
            return Edges.Any(id => old.Wanted(id) != next.Wanted(id)) ||
                next.Wanted("dock") && !next.Wanted("hide") && old.DockSize != next.DockSize;
        }

        // All Explorer calls stay on the same STA for one pass. A slow or
        // unavailable Explorer must not block the application dispatcher.
        static Task<Snapshot> Read(Snapshot source, int ticket)
        {
            var done = new TaskCompletionSource<Snapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return Task.FromResult<Snapshot>(null);
            var thread = new Thread(() =>
            {
                Snapshot result = null;
                try { result = LookSelection.WithDesktop(folder => Inspect(folder, source, ticket)); }
                catch (Exception e) { Log.Write("desktop layout: " + e.GetType().Name); }
                finally { Interlocked.Exchange(ref busy, 0); done.TrySetResult(result); }
            }) { IsBackground = true, Name = "MacShell desktop positions" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return done.Task;
        }

        internal static async Task Before()
        {
            if (protecting || Config.Only != null || !Startup.Installed || MonitorInfo.All().Count < 2) return;
            protecting = true;
            int ticket = Interlocked.Increment(ref generation);
            if (saved != null) return; // coalesce a slider drag or several quick toggles
            var capture = Read(null, ticket);
            if (await Task.WhenAny(capture, Task.Delay(350)) == capture && ticket == generation) saved = await capture;
        }

        internal static async void After()
        {
            if (!protecting) return;
            protecting = false;
            var snapshot = saved;
            if (snapshot == null) return;
            int ticket = generation;
            try
            {
                // Reserve can be deferred while resizing. Allow the taskbar and
                // Explorer to settle, and stop as soon as another change begins.
                foreach (int ms in new[] { 480, 950 })
                {
                    await Task.Delay(ms);
                    if (ticket != generation) return;
                    var current = await Read(snapshot, ticket);
                    if (current != null && current.Restored) return;
                }
            }
            catch (Exception e) { Log.Write("desktop layout: " + e.GetType().Name); }
            finally { if (ticket == generation) saved = null; }
        }

        internal static void Cancel()
        {
            Interlocked.Increment(ref generation);
            saved = null; protecting = false;
        }

        // Use IFolderView, not list-view messages to another process. Reacquire
        // the live child PIDLs before a move and always free them on this thread.
        static Snapshot Inspect(LookSelection.IFolderView2 view, Snapshot source, int ticket)
        {
            const uint AllItems = 2;
            int count;
            if (view.GetAutoArrange() != 1 || view.ItemCount(AllItems, out count) != 0 || count < 1 || count > 4096) return null;
            var now = new Snapshot { View = DesktopIcons.List(), Screens = MonitorInfo.All() };
            if (view.GetViewModeAndIconSize(out now.Mode, out now.IconSize) != 0) now.Mode = now.IconSize = 0;
            if (now.Screens.Count < 2 || now.View == IntPtr.Zero || !Native.IsWindowVisible(now.View) ||
                !ClientToScreen(now.View, ref now.Origin) || view.GetSpacing(ref now.Cell) != 0 ||
                now.Cell.X <= 0 || now.Cell.Y <= 0 || (source != null && !Compatible(source, now))) return null;
            var items = new Dictionary<string, IntPtr>();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    IntPtr item;
                    if (view.ItemPidl(i, out item) != 0 || item == IntPtr.Zero) return null;
                    try
                    {
                        POINT p;
                        uint size = ILGetSize(item);
                        if (size < 2 || size > 65536 || view.GetItemPosition(item, out p) != 0) return null;
                        var bytes = new byte[size]; Marshal.Copy(item, bytes, 0, bytes.Length);
                        string id = Convert.ToBase64String(bytes);
                        if (items.ContainsKey(id)) return null;
                        now.Positions.Add(id, p);
                        items.Add(id, item); item = IntPtr.Zero;
                    }
                    finally { if (item != IntPtr.Zero) Marshal.FreeCoTaskMem(item); }
                }
                if (source == null) return now;
                var moves = Plan(source, now);
                if (moves.Count == 0 || ticket != Volatile.Read(ref generation) ||
                    (DockNative.GetAsyncKeyState(1) & 0x8000) != 0 || (DockNative.GetAsyncKeyState(2) & 0x8000) != 0 ||
                    view.GetAutoArrange() != 1 || DesktopIcons.List() != now.View) return now;
                var keys = moves.Keys.ToArray();
                // SVSI_POSITIONITEM | SVSI_NOTAKEFOCUS | SVSI_NOSTATECHANGE.
                int hr = view.SelectAndPositionItems((uint)keys.Length, keys.Select(id => items[id]).ToArray(),
                    keys.Select(id => moves[id]).ToArray(), 0xC0000080);
                now.Restored = hr == 0;
                if (!now.Restored) Log.Write("desktop layout: Explorer declined the move");
                return now;
            }
            finally { foreach (var item in items.Values) Marshal.FreeCoTaskMem(item); }
        }

        static bool Compatible(Snapshot before, Snapshot after)
        {
            // Explorer adjusts grid spacing when the work area changes, even
            // without a zoom. Compare the view mode and actual icon size instead.
            return before.View == after.View && before.Origin.Equals(after.Origin) &&
                before.Mode == after.Mode && before.IconSize == after.IconSize &&
                (before.IconSize > 0 || before.Cell.Equals(after.Cell)) &&
                before.Screens.Count == after.Screens.Count && before.Screens.All(a => after.Screens.Any(b =>
                    a.Device == b.Device && a.Primary == b.Primary && a.Scale == b.Scale && a.Bounds.Equals(b.Bounds)));
        }

        static bool Contains(RECT r, int x, int y) { return x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom; }

        internal static Dictionary<string, POINT> Plan(Snapshot before, Snapshot after)
        {
            var moves = new Dictionary<string, POINT>();
            if (!Compatible(before, after) || before.Screens.All(a => after.Screens.Any(b =>
                a.Device == b.Device && a.Work.Equals(b.Work)))) return moves;
            int oldX = before.Origin.X + before.Cell.X / 2, oldY = before.Origin.Y + before.Cell.Y / 2;
            int dx = after.Origin.X + after.Cell.X / 2, dy = after.Origin.Y + after.Cell.Y / 2;
            var taken = new HashSet<POINT>();
            var displaced = new Dictionary<string, MonitorInfo>();
            foreach (var entry in after.Positions)
            {
                var p = entry.Value; POINT was;
                if (before.Positions.TryGetValue(entry.Key, out was) && !p.Equals(was))
                {
                    var dest = after.Screens.FirstOrDefault(m => Contains(m.Bounds, was.X + oldX, was.Y + oldY));
                    if (dest != null && !Contains(dest.Bounds, p.X + dx, p.Y + dy) &&
                        after.Screens.Any(m => Contains(m.Bounds, p.X + dx, p.Y + dy)))
                    {
                        displaced[entry.Key] = dest;
                        continue;
                    }
                }
                taken.Add(p);
            }
            foreach (var item in displaced)
            {
                var target = before.Positions[item.Key];
                // If an edge now covers this cell, try the nearest free cell on
                // that same monitor. Never displace an icon the user just placed.
                var area = item.Value.Work;
                bool found = false;
                for (int radius = 0; radius <= 4 && !found; radius++)
                    for (int x = -radius; x <= radius && !found; x++)
                        for (int y = -radius; y <= radius; y++)
                        {
                            if (Math.Abs(x) + Math.Abs(y) != radius) continue;
                            var cell = new POINT { X = target.X + x * after.Cell.X, Y = target.Y + y * after.Cell.Y };
                            if (!Contains(area, cell.X + dx, cell.Y + dy) || !taken.Add(cell)) continue;
                            moves.Add(item.Key, cell); found = true; break;
                        }
            }
            return moves;
        }
    }
}
