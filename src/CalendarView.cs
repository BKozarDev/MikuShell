// The events in the notification centre, and the cards that remind of them. What they say is private, see Calendar.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacShell
{
    static class CalendarView
    {
        static readonly CultureInfo Ru = NotesWindow.Ru;
        static readonly Tone[] Colours = { Theme.Duo(0xFF2A94FF, 0xFF007AFF), Theme.Duo(0xFF30D158, 0xFF28A745), Theme.Duo(0xFFFF9F0A, 0xFFF08C00), Theme.Duo(0xFFBF5AF2, 0xFFAF52DE), Theme.Duo(0xFFFF6482, 0xFFFF2D55), Theme.Duo(0xFF64D2FF, 0xFF0AA0C8), Theme.Duo(0xFFFFD60A, 0xFFD0A800), Theme.Duo(0xFFAC8E68, 0xFF8F7350) };
        public static Brush Colour(int calendar) { return Colours[calendar % Colours.Length]; }
        static string Clock(DateTime t) { return t.ToString("HH:mm", CultureInfo.InvariantCulture); }

        public static string DayName(DateTime day, DateTime today)
        {
            string s = day.ToString(day.Year == today.Year ? "d MMMM" : "d MMMM yyyy", Ru); int d = (int)(day - today).TotalDays;
            return d == 0 ? "Сегодня" : d == 1 ? "Завтра, " + s : d == -1 ? "Вчера, " + s : s + ", " + day.ToString("dddd", Ru);
        }
        // When it takes place, seen from one day.
        public static string When(CalEvent e, DateTime day)
        {
            if (e.AllDay) return e.End - e.Start > TimeSpan.FromDays(1) && e.End > day.AddDays(1) ? "весь день, до " + e.End.AddDays(-1).ToString("d MMMM", Ru) : "весь день";
            bool before = e.Start < day, after = e.End > day.AddDays(1); if (before && after) return "весь день"; if (before) return "до " + Clock(e.End); if (after) return "с " + Clock(e.Start);
            return e.End == e.Start ? Clock(e.Start) : Clock(e.Start) + "–" + Clock(e.End);
        }
        public static string Title(CalEvent e) { return e.Title.Length > 0 ? e.Title : "Без названия"; }
        public static void Open(DateTime day) { MenuBarModule.Launch("https://calendar.google.com/calendar/r/day/" + day.ToString("yyyy'/'M'/'d", CultureInfo.InvariantCulture)); }

        // The things to do on one day.
        public static StackPanel Day(DateTime day, IEnumerable<CalEvent> events, DateTime now, Action<CalEvent> open)
        {
            var p = new StackPanel(); var l = events.Where(e => e.On(day)).OrderBy(e => !e.AllDay).ThenBy(e => e.Start).ToList();
            foreach (var e in l)
            {
                string when = When(e, day), title = Title(e); bool over = !e.AllDay && e.End <= now && e.Start < now;
                var t = MenuBarModule.Label(title, 12.5, FontWeights.Medium); t.TextTrimming = TextTrimming.CharacterEllipsis; t.TipWhenTrimmed = true;
                var w = MenuBarModule.Label(e.Place.Length > 0 ? when + " · " + e.Place : when, 11.5); w.Foreground = Theme.SubText; w.TextTrimming = TextTrimming.CharacterEllipsis; w.Margin = new Thickness(0, 1, 0, 0);
                var bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Background = Colour(e.Calendar), Margin = new Thickness(0, 1, 9, 1) }; DockPanel.SetDock(bar, Dock.Left);
                var row = new MenuBarModule.FlatButton(new DockPanel { Children = { bar, new StackPanel { Children = { t, w } } } }, new Thickness(7, 4, 7, 4), 6) { HorizontalContentAlignment = HorizontalAlignment.Stretch, Opacity = over ? 0.55 : 1 };
                AutomationProperties.SetName(row, title + ", " + when + ", показать событие"); var one = e; row.Click += delegate { open(one); }; p.Children.Add(row);
            }
            return p;
        }
        public static MacText Say(string text) { var t = MenuBarModule.Label(text, 12.5); t.Foreground = Theme.SubText; t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(7, 4, 7, 4); return t; }

        // A sheet of a calendar with the day on it.
        public static ImageSource Sheet(DateTime day)
        {
            var g = new DrawingGroup();
            using (var dc = g.Open())
            {
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, 38, 38), 9, 9)); dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 38, 38)); dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30)), null, new Rect(0, 0, 38, 11));
                var t = new MacLine(day.Day.ToString(CultureInfo.InvariantCulture), Theme.Font, 20, FontWeights.Medium, Brushes.Black); t.Draw(dc, new Point((38 - t.Width) / 2, 11 + (27 - t.Height) / 2)); dc.Pop();
            }
            g.Freeze(); var i = new DrawingImage(g); i.Freeze(); return i;
        }
    }

    // Decides when to remind, and shows the cards. An event may have its own reminders; the others get the one from the settings.
    class CalendarReminders : IDisposable
    {
        internal class One { public CalEvent Event; public DateTime At; public string Key { get { return Event.Id + "|" + Event.Start.Ticks + "|" + At.Ticks; } } }
        const int Stay = 30000, Cards = 3; // longer than a message: it may be about something in ten minutes
        List<One> plan = new List<One>(), waiting = new List<One>(); readonly HashSet<string> done = new HashSet<string>(); readonly List<BannerWindow> cards = new List<BannerWindow>(); readonly Dispatcher ui = Dispatcher.CurrentDispatcher; DateTime last; bool first = true, asking, disposed;
        // Only the time up to which reminders were given, so that a restart neither repeats nor loses one.
        static string FileName { get { return Path.Combine(Log.Dir, "calendar.txt"); } }
        public CalendarReminders() { long t; try { string s = Exchange.Read(FileName); if (s != null && long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out t) && t < DateTime.UtcNow.Ticks) last = new DateTime(t, DateTimeKind.Utc).ToLocalTime(); } catch (Exception) { } if (last == DateTime.MinValue) last = DateTime.Now; }
        void Keep() { try { Exchange.Write(FileName, DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture), false, false); } catch (Exception) { } }

        internal static List<One> Times(IEnumerable<CalEvent> events, int minutes)
        {
            var l = new List<One>(); if (minutes < 0) return l;
            foreach (var e in events) if (e.Alarms.Count > 0) l.AddRange(e.Alarms.Distinct().Select(a => new One { Event = e, At = a })); else if (!e.AllDay) l.Add(new One { Event = e, At = e.Start.AddMinutes(-minutes) });
            return l.OrderBy(o => o.At).ToList();
        }
        static bool Late(One o, DateTime now) { return o.Event.AllDay ? now >= o.Event.End : now > (o.At > o.Event.Start ? o.At.AddMinutes(10) : o.Event.Start.AddMinutes(2)); }
        public void Plan(List<CalEvent> events, DateTime now)
        {
            plan = Times(events, Features.Config.CalendarRemind); minutes = Features.Config.CalendarRemind;
            // The first list: what was due before the last run ended has been shown then. Later: an event just added gets its reminder at once only if it is near.
            foreach (var o in plan.Where(x => x.At <= last && (first || x.Event.AllDay || x.Event.Start > now.AddHours(1)))) done.Add(o.Key);
            var there = new HashSet<string>(plan.Select(o => o.Key)); waiting.RemoveAll(o => !there.Contains(o.Key)); first = false; Keep(); // moved or deleted in the meantime
        }
        int minutes = int.MinValue; // the setting that the plan was made with
        // What has become due since the last time.
        internal List<One> Due(DateTime now) { var l = plan.Where(o => o.At <= now && !Late(o, now) && !done.Contains(o.Key)).ToList(); foreach (var o in l) done.Add(o.Key); last = now; return l; }
        public bool Outdated { get { return minutes != Features.Config.CalendarRemind; } }
        public void Tick()
        {
            var now = DateTime.Now; var l = Due(now); if (l.Count > 0) { waiting.AddRange(l); Keep(); } waiting.RemoveAll(o => Late(o, now)); Sweep(); if (waiting.Count == 0 || asking || cards.Count >= Cards) return;
            asking = true; ThreadPool.QueueUserWorkItem(delegate
            {
                bool quiet = false; try { quiet = Quiet.On == true; } catch (Exception) { } // "Do Not Disturb" of Windows; it waits as long as it makes sense
                ui.BeginInvoke(new Action(delegate { asking = false; if (!disposed && !quiet) try { Give(); } catch (Exception e) { Log.Write("calendar card: " + e.GetType().Name); } }));
            });
        }
        void Give()
        {
            if (NotesModule.IsOpen || MonitorInfo.All().Any(m => m.Primary && Shell.IsFullscreen(m))) return; var now = DateTime.Now;
            while (waiting.Count > 0 && cards.Count < Cards)
            {
                var e = waiting[0].Event; waiting.RemoveAll(o => o.Event == e || (o.Event.Id == e.Id && o.Event.Start == e.Start)); var c = new BannerWindow(null); cards.Add(c);
                var t0 = new Toast { Key = "", View = "", Sender = "Календарь", Title = CalendarView.Title(e), Body = Say(e, now), Picture = CalendarView.Sheet(e.Start), Stay = Stay, Again = t => { t.Body = Say(e, DateTime.Now); return DateTime.Now <= e.Start.AddMinutes(2) || e.AllDay; }, Click = delegate { NotesModule.Show(e); } };
                var join = CalendarCard.Join(e); if (join != null && join.Meeting) { t0.Buttons.Add("Подключиться · " + join.Host); t0.Verb = delegate { CalendarCard.Browse(join.Url); }; } c.Show(t0, true);
            }
        }
        internal static string Say(CalEvent e, DateTime now)
        {
            string s; int left = (int)Math.Ceiling((e.Start - now).TotalMinutes), days = (int)(e.Start.Date - now.Date).TotalDays;
            string day = days == 0 ? "Сегодня" : days == 1 ? "Завтра" : e.Start.ToString("d MMMM, dddd", NotesWindow.Ru);
            if (e.AllDay) s = days < 0 ? "Идёт" + ", " + CalendarView.When(e, now.Date) : day + ", " + CalendarView.When(e, e.Start.Date);
            else s = (left < 0 ? "Уже началось" : left == 0 ? "Сейчас" : left < 60 ? "Через " + left + " " + (left % 10 == 1 && left != 11 ? "минуту" : left % 10 >= 2 && left % 10 <= 4 && (left < 12 || left > 14) ? "минуты" : "минут") : day) + ", " + CalendarView.When(e, e.Start.Date);
            return e.Place.Length > 0 ? s + "\n" + e.Place : s;
        }
        void Sweep() { foreach (var c in cards.Where(c => c.Idle).ToList()) { cards.Remove(c); c.Dispose(); } }
        public void Clear() { plan.Clear(); waiting.Clear(); done.Clear(); first = true; last = DateTime.Now; }
        public void Dispose() { disposed = true; if (!first) Keep(); foreach (var c in cards) c.Dispose(); cards.Clear(); }
    }
}
