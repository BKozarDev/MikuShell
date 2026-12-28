#if CURRENT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MacShell
{
    static partial class Perf
    {
        static DesktopLayout.Snapshot DesktopView(int gap)
        {
            var main = new RECT { Left = 0, Top = 0, Right = 2560, Bottom = 1440 };
            var left = new RECT { Left = -1080, Top = -480, Right = 0, Bottom = 1440 };
            var work = left; work.Bottom -= gap;
            return new DesktopLayout.Snapshot
            {
                View = new IntPtr(10), Origin = new POINT { X = -1080, Y = -480 },
                Cell = new POINT { X = 80, Y = 100 },
                Screens = new List<MonitorInfo> {
                    new MonitorInfo { Device = "main", Primary = true, Scale = 1, Bounds = main, Work = main },
                    new MonitorInfo { Device = "left", Scale = 1.5, Bounds = left, Work = work }
                }
            };
        }

        static void DesktopChecks()
        {
            string only = Config.Only; Config.Only = null;
            try
            {
                var c = new Config(); var next = new Config();
                Check(Config.Ids.Contains("dockAll") && !c.On("dockAll"), "keep the existing single Dock");
                Check(!DesktopLayout.Changes(c, next, false), "unchanged config should leave Explorer alone");
                next.Set("spotify", true);
                Check(!DesktopLayout.Changes(c, next, false), "widgets do not change work areas");
                foreach (var id in new[] { "hide", "dockAll", "stage", "gaps" })
                {
                    next.Set(id, !c.On(id));
                    Check(DesktopLayout.Changes(c, next, false), "layout protection on " + id);
                    next.Set(id, c.On(id));
                }
                next.Set("dockAll", true); next.Set("dock", false);
                Check(!next.Wanted("dockAll"), "mirrors require Dock");
            }
            finally { Config.Only = only; }
            var a = DesktopView(8); var b = DesktopView(144);
            var second = a.Screens[1];
            Check(DockModule.Reservation(second, true, 1.1, 0) == 0, "hidden, no gaps");
            Check(DockModule.Reservation(second, true, 1.1, 8) == 12, "one hidden gap");
            Check(DockModule.Reservation(second, false, 1.1, 8) == 144 && DockModule.Reservation(a.Screens[0], false, 1.1, 8) == 96,
                "independent reservations at 100 and 150 percent");
            second.Scale = 1.25;
            Check(DockModule.Reservation(second, false, 1, 8) == 110, "125 percent");
            second.Scale = 1.5;
            var prev = new POINT { X = 400, Y = 700 };
            var other = new POINT { X = 1400, Y = 900 };
            a.Positions.Add("icon", prev);
            b.Positions.Add("icon", other);
            a.Positions.Add("removed", other);
            b.Positions.Add("added", new POINT { X = 1560, Y = 1000 });
            a.Positions.Add("local", new POINT { X = 1600, Y = 900 });
            b.Positions.Add("local", new POINT { X = 1840, Y = 900 });
            b.Screens.Reverse();
            var moves = DesktopLayout.Plan(a, b);
            Check(moves.Count == 1 && moves["icon"].Equals(prev), "only a displaced icon on the same topology");
            b.Positions["added"] = prev;
            moves = DesktopLayout.Plan(a, b);
            Check(moves.Count == 1 && !moves["icon"].Equals(prev), "keep new items in place");
            b.Positions.Remove("added");
            a.Positions["icon"] = new POINT { X = 400, Y = 1800 };
            moves = DesktopLayout.Plan(a, b);
            Check(moves.Count == 1 && moves["icon"].Y == 1700, "bottom cell behind a Dock");
            b.Screens[0].Scale = 1.25;
            Check(DesktopLayout.Plan(a, b).Count == 0, "changed DPI");
            b.Screens[0].Scale = 1.5; b.Cell.Y++;
            Check(DesktopLayout.Plan(a, b).Count == 0, "changed spacing");
            a.IconSize = b.IconSize = 48;
            Check(DesktopLayout.Plan(a, b).Count == 1, "automatic grid spacing changed at the same icon size");
            b.IconSize = 64;
            Check(DesktopLayout.Plan(a, b).Count == 0, "manual icon zoom");
            b.IconSize = 48; b.Mode = 2;
            Check(DesktopLayout.Plan(a, b).Count == 0, "view mode changed");
            b.Mode = a.Mode; b.Cell.Y--; b.View = new IntPtr(99);
            Check(DesktopLayout.Plan(a, b).Count == 0, "new desktop view");
            b.View = a.View; b.Screens[0].Work = second.Work;
            Check(DesktopLayout.Plan(a, b).Count == 0, "same work areas");
            b.Screens.RemoveAt(0);
            Check(DesktopLayout.Plan(a, b).Count == 0, "removed screen");
            var frame = new RECT { Right = 2576, Bottom = 1479 };
            var screen = new RECT { Right = 2560, Bottom = 1440 };
            var client = screen;
            Check(Under.FullSizeClient(frame, client, screen), "temporary caption around full resolution");
            frame.Left = screen.Left = -2560; frame.Right = 16; screen.Right = 0;
            Check(Under.FullSizeClient(frame, client, screen), "temporary caption on a left monitor");
            client.Bottom -= 100;
            Check(!Under.FullSizeClient(frame, client, screen), "ordinary window must still fit under the bar");
            client.Bottom += 100; frame.Left += 60;
            Check(!Under.FullSizeClient(frame, client, screen), "off-centre title still needs to be accessible");
            BorderlessChecks();
            DockModule.CheckMirrors(Check);
            WidgetWidths();
        }

        static void BorderlessChecks()
        {
            var m = new MonitorInfo
            {
                Handle = new IntPtr(7), Scale = 1, Bounds = new RECT { Right = 2560, Bottom = 1440 },
                Work = new RECT { Left = 8, Top = 36, Right = 2552, Bottom = 1344 }
            };
            var frame = new RECT { Left = 8, Top = 36, Right = 2568, Bottom = 1476 };
            var client = m.Bounds;
            const long popup = 0x94000000, app = 0x40000;
            Check(Shell.AtWorkOrigin(frame, m) && Shell.BorderlessPopup(popup, app, client, m), "borderless at work origin");
            Check(!Shell.AtWorkOrigin(m.Bounds, m) && !Shell.AtWorkOrigin(m.Work, m), "already aligned or maximised");
            foreach (var s in new long[] { 0x14000000, 0x14CB0000, popup | 0x40000, popup | 0x01000000, popup | 0x40000000 })
                Check(!Shell.BorderlessPopup(s, app, client, m), "framed, maximised or child window");
            foreach (var ex in new long[] { 0, app | Native.WS_EX_TRANSPARENT, app | Native.WS_EX_TOOLWINDOW, app | Native.WS_EX_NOACTIVATE })
                Check(!Shell.BorderlessPopup(popup, ex, client, m), "owned palette or overlay");
            client.Bottom--;
            Check(!Shell.BorderlessPopup(popup, app, client, m), "smaller client area");
            frame.Left++; frame.Right++;
            Check(!Shell.AtWorkOrigin(frame, m), "manually positioned popup");
            m.Bounds.Left -= 2560; m.Bounds.Right -= 2560; m.Work.Left -= 2560; m.Work.Right -= 2560;
            frame.Left -= 2561; frame.Right -= 2561;
            Check(Shell.AtWorkOrigin(frame, m), "borderless monitor left of primary");
            var bars = (List<AppBar>)typeof(AppBar).GetField("live", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null);
            var top = new AppBar(IntPtr.Zero, AppBar.Top); var left = new AppBar(IntPtr.Zero, AppBar.Left);
            try
            {
                Check(!AppBar.ReservesOrigin(m), "another program's work area");
                Set(top, "monitor", m.Handle); Set(top, "granted", new RECT { Bottom = 36 }); bars.Add(top);
                Check(!AppBar.ReservesOrigin(m), "other program controls left edge");
                Set(left, "monitor", m.Handle); Set(left, "granted", new RECT { Right = m.Work.Left }); bars.Add(left);
                Check(AppBar.ReservesOrigin(m), "both offsets belong to MacShell");
            }
            finally { bars.Remove(top); bars.Remove(left); }
        }

        static void WidgetWidths()
        {
            var first = new TestPlayer(); var second = new TestYandex();
            var telegram = new TelegramModule();
            var row = new List<Island> { first, second, telegram };
            int Width(Island item, int room, double scale)
            {
                return new Island.Layout(row.SkipWhile(i => i != item), (room + (int)Math.Round(Island.Gap * scale)) * 2, scale, false).Width(item);
            }
            try
            {
                Check(Width(first, 196 + 10 + 196 + 10 + 72, 1) == 196, "room for both players and Telegram");
                Check(Width(first, 336 + 10 + 196 + 10 + 72, 1) == 336, "room for the full player");
                Check(Width(first, 195, 1) == 0, "do not clip playback controls");
                var config = Features.Config;
                try
                {
                    Features.Config = new Config();
                    var discord = new DiscordModule();
                    Set(discord, "now", new DiscordState { Stage = DiscordStage.Ready, InChannel = true });
                    var four = new List<Island> { discord, first, second, telegram };
                    var c = Features.Config;
                    Check(!c.CenterPanel && !c.DiscordCompact && !c.TelegramExpanded && c.Position("telegram") == 3, "upgraded widget defaults");
                    foreach (double scale in new[] { .75, 1.0, 1.25, 1.5, 2.0 })
                    {
                        c.WidgetOrder = Config.DefaultWidgets.Split(',');
                        c.MoveWidget("discord", 1);
                        Check(c.Position("discord") == 1 && c.Position("spotify") == 2, "send Discord to the right");
                        var right = new Island.Layout(four, 2400, scale, true);
                        Check(right.Left == 0 && right.Right > 0 && right.Shift < 0 && Math.Abs(right.Shift * 2 + right.Right) <= 1, "all widgets on right");
                        Check(new Island.Layout(four, 2400, scale, false).Shift == 0, "preserve Dock centre");
                        c.WidgetOrder = c.WidgetOrder.Reverse().ToArray();
                        var left = new Island.Layout(four, 2400, scale, true);
                        Check(left.Left == right.Right && left.Right == 0 && left.Shift == -right.Shift, "mirror layout");
                        int compact = (int)Math.Round(177 * scale) + 2 * (int)Math.Round(196 * scale) + (int)Math.Round(72 * scale) + 4 * (int)Math.Round(10 * scale);
                        var tight = new Island.Layout(four, compact, scale, true);
                        Check(tight.Left == compact && four.All(i => tight.Width(i) > 0), "compact row clipped on mixed DPI");
                        c.WidgetOrder = Config.DefaultWidgets.Split(',');
                        var split = new Island.Layout(four, 2400, scale, true);
                        Check(Math.Abs(split.Shift * 2 - split.Left + split.Right) <= 1 && split.Left > 0 && split.Right > 0, "group not centered");
                    }
                    Features.Config.MoveWidget("spotify", -1);
                    Check(Width(first, 336, 1) == 336, "player wrongly reserves space for widgets on the opposite side");
                }
                finally { Features.Config = config; }
                foreach (var player in new PlayerModule[] { first, second })
                {
                    Plate(player);
                    Set(player, "hear", new DispatcherTimer());
                    typeof(PlayerModule).GetMethod("Clients", Fields).Invoke(player, new object[] { new ClientPresence() });
                }
                Check(Width(first, 72, 1) == 72 && Width(second, 90, 1.25) == 90, "closed clients fit small gaps");
                Check(Width(second, 89, 1.25) == 0, "no partial icon");
            }
            finally { foreach (var p in new PlayerModule[] { first, second }) ((DockWorker)Get(p, "worker")).Stop(); }
        }
    }

    public partial class DockModule
    {
        internal static void CheckMirrors(Action<bool, string> check)
        {
            var root = new DockModule();
            var other = new DockModule { owner = root };
            var third = new DockModule { owner = root };
            root.mirrors.Add(other); root.mirrors.Add(third);
            var one = root.NewItem(new DockPin { Name = "One" });
            var two = root.NewItem(new DockPin { Name = "Two" });
            root.apps.Add(one); root.apps.Add(two); root.BroadcastPins();
            var copy = other.apps[0]; copy.Press = 1; copy.X = 500;
            check(copy != one && copy.Token == one.Token && one.Press == 0 && one.X != copy.X, "independent pointer and animation");
            other.apps.Reverse(); other.BroadcastPins();
            check(root.apps[1] == one && third.apps[1].Token == one.Token && other.apps[1].Press == 1, "pin order from secondary");
            one.Attention = true; one.Count = "3";
            other.CopyItems(root, false);
            check(copy.Attention && copy.Count == "3" && other.apps[1] == copy, "synchronised badges without rebuilding");
            root.apps.Remove(one); root.BroadcastPins();
            check(other.apps.Count == 1 && third.apps.Single().Token == two.Token, "removed pin");
            check(!root.running && !other.running && !third.running, "no hidden rendering");
        }
    }
}
#endif
