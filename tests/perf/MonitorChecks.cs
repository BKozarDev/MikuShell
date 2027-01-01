#if CURRENT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

namespace MacShell
{
    static partial class Perf
    {
        static void MonitorChecks()
        {
            foreach (var id in new[] { "NormalToastView", "PriorityToastView", "PriorityToastView3", "PriorityToastView12" })
                Check(ToastReader.SupportsView(id), "supported toast routed to Windows: " + id);
            foreach (var id in new[] { null, "", "NormalToastViewExtra", "PriorityToastView-1", "PriorityToastView3x", "IncomingCallToastView" })
                Check(!ToastReader.SupportsView(id), "unknown notification claimed: " + id);
            foreach (var original in new[] { ToggleState.On, ToggleState.Off, ToggleState.Indeterminate })
            foreach (var outcome in new[] { "ok", "cancel", "exception" })
            {
                int changes = 0, attempts = 0;
                var state = original;
                Action toggle = () => { changes++; state = state == ToggleState.Off ? ToggleState.On : ToggleState.Off; };
                bool ready = false, failed = false;
                try
                {
                    ready = SnippingTool.WithMarkup(() => state, toggle, () =>
                    {
                        attempts++;
                        Check(state == ToggleState.On, "selection without resize handles");
                        if (outcome == "exception") throw new ElementNotAvailableException();
                        return outcome == "ok";
                    });
                }
                catch (ElementNotAvailableException) { failed = true; }
                Check(changes == (original == ToggleState.Off ? 2 : 0) && state == original, "Win+Shift+S preference changed");
                Check(attempts == (original == ToggleState.Indeterminate ? 0 : 1), "selection count");
                Check(ready == (attempts != 0 && outcome == "ok") && failed == (attempts != 0 && outcome == "exception"), "unexpected selection result");
            }
            var config = new Config();
            Check(config.Wanted("barOnWin") && config.Wanted("shot") && config.Wanted("record") && !config.Wanted("captureWindow"), "new defaults");
            foreach (bool start in new[] { false, true })
            foreach (bool bar in new[] { false, true })
            foreach (bool show in new[] { false, true })
            {
                config.Set("bar", bar); config.Set("start", start); config.Set("barOnWin", show);
                Check(config.Wanted("barOnWin") == (bar && start && show), "bar requires both bar and launcher");
                Check(config.Wanted("mission"), "mission lost alternative Dock dependency");
            }
            config.Set("captureWindow", true);
            config.Set("shot", false);
            Check(config.Wanted("captureWindow"), "window choice when only video remains");
            config.Set("record", false);
            Check(!config.Wanted("captureWindow") && config.On("captureWindow"), "disabled screenshot lost its preference");
            var parse = typeof(Config).GetMethod("Parse", Fields);
            var off = new Config();
            var old = Config.Ids.Where(i => i != "batteries" && i != "shot" && i != "record" && i != "barOnWin" && i != "captureWindow");
            string json = "{" + string.Join(",", old.Select(i => "\"" + i + "\":" + (i == "startFull" ? "true" : "false"))) + "}";
            Check((bool)parse.Invoke(off, new object[] { json }) && !Config.Ids.Any(off.Wanted), "legacy off claimed a hotkey");
            var on = new Config();
            Check((bool)parse.Invoke(on, new object[] { "{\"start\":true,\"bar\":true,\"startFull\":false}" })
                && on.Wanted("barOnWin") && on.Wanted("shot") && !on.Wanted("startFull"), "1.3 upgrade");

            var left = new MonitorInfo { Device = "left", Handle = new IntPtr(1), Scale = 1.5,
                Bounds = new RECT { Left = -1920, Top = -240, Right = 0, Bottom = 840 } };
            var main = new MonitorInfo { Device = "primary", Handle = new IntPtr(2), Primary = true, Scale = 1,
                Bounds = new RECT { Left = 0, Top = 0, Right = 2560, Bottom = 1440 } };
            var all = new List<MonitorInfo> { left, main };
            var p = new POINT { X = -1, Y = 0 };
            Check(MonitorCapture.Select(all, p, IntPtr.Zero) == left, "cursor on left edge of seam");
            Check(MonitorCapture.Select(all, p, main.Handle) == main, "active window must win");
            Check(MonitorCapture.Select(all, p, new IntPtr(42)) == left, "monitor unplugged");
            Check(MonitorCapture.Select(all, new POINT(), IntPtr.Zero) == main, "right edge is exclusive");
            Check(MonitorCapture.Select(all, new POINT { X = -1920, Y = -240 }, IntPtr.Zero) == left, "negative origin");
            Check(MonitorCapture.Select(all, new POINT { X = -1, Y = 840 }, IntPtr.Zero) == main, "bottom edge is exclusive");
            Check(MonitorCapture.Select(all, null, IntPtr.Zero) == main, "primary fallback");
            Check(MonitorCapture.Select(new List<MonitorInfo>(), null, IntPtr.Zero) == null, "no screen");
            foreach (var total in new[] { 1920, 2560, 4480, 6048, 7680, 11520 })
            for (int x = -1920; x < total - 1920; x++)
                Check((long)SnippingTool.Absolute(x, -1920, total) * total / 65536 == x + 1920, "absolute input drift");
            Check(SnippingTool.SoundOn("Microphone muted. Select to unmute microphone.") == false, "muted microphone");
            Check(SnippingTool.SoundOn("System audio unmuted. Select to mute system audio.") == true, "system audio enabled");
            Check(SnippingTool.SoundOn("Микрофон выключен. Нажмите, чтобы включить.") == false, "Russian mic state");
            Check(SnippingTool.SoundOn("Системный звук включён.") == true, "Russian audio state");
            Check(SnippingTool.SoundOn("Запись") == null, "unknown audio state may not start recording");
        }

        static Peripheral[] PowerSample()
        {
            return new[] {
                new Peripheral { Id = "nova5", Kind = "headphones", Name = "Arctis Nova 5", Level = 28, Charging = true },
                new Peripheral { Id = "mayaX", Kind = "mouse", Name = "LAMZU Maya X", Level = 36 }
            };
        }

        static void LivePower()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var all = new List<Peripheral>();
            PeripheralHid.Scan(all, id => true);
            Console.WriteLine("HID {0} ms", watch.ElapsedMilliseconds);
            foreach (var p in all) Console.WriteLine("{0} {1}", p.Name, p.Status);
            watch.Restart(); BluetoothPower.Scan(all, new HashSet<string>()); ControllerPower.Scan(all, new HashSet<string>());
            Console.WriteLine("PnP {0} ms, total {1}", watch.ElapsedMilliseconds, all.Count);
            Check(all.GroupBy(p => p.Id).All(g => g.Count() == 1), "duplicated device");
            Check(all.All(p => p.Level >= -1 && p.Level <= 100), "level");
            var hidden = new List<Peripheral>();
            PeripheralHid.Scan(hidden, id => false);
            Check(hidden.All(p => p.Level < 0 && !p.Charging), "polled hidden HID");
        }

        static void PowerChecks()
        {
            var c = new Config();
            Check(c.Wanted("batteries"), "power defaults");
            c.Set("bar", false);
            Check(!c.Wanted("batteries") && c.On("batteries"), "power requires bar");
            Check(ControllerPower.Percent(0, 120) == 0 && ControllerPower.Percent(36, 100) == 36 && ControllerPower.Percent(3, 4) == 75, "controller percent");
            Check(ControllerPower.Percent(1, 0) < 0 && ControllerPower.Percent(2, 1) < 0 && ControllerPower.Percent(null, 100) < 0, "invalid controller report");
            Check(BluetoothPower.Kind("Wireless Controller") == "gamepad", "controller kind");
            var test = new Peripheral();
            PeripheralHid.NovaStatus(test, new byte[] {0,0xB0,1,1,80,1});
            Check(test.Level == 80 && test.Charging, "headset battery");
            PeripheralHid.NovaStatus(test, new byte[] {0,0xB0,2,1,90,0});
            Check(test.Level < 0 && !test.Charging, "disconnected headset");
            PeripheralHid.NovaStatus(test, new byte[] {0,0xA0,1,1,80,1});
            Check(test.Level < 0, "foreign headset report");
            PeripheralHid.MayaStatus(test, new byte[] {0,0xA1,0,0,0,0,0x83,0,36});
            Check(test.Level == 36 && !test.Charging, "mouse battery");
            PeripheralHid.MayaStatus(test, new byte[] {0,0xA1,0,0,0,0,0x83,1,255});
            Check(test.Level < 0 && !test.Charging, "invalid mouse report");
            var all = PowerSample().Concat(new[] {
                new Peripheral { Id = "kb", Kind = "keyboard", Name = "Клавиатура", Level = 9 },
                new Peripheral { Id = "pad", Kind = "gamepad", Name = "Геймпад", Level = 75 },
                new Peripheral { Id = "bt", Kind = "bluetooth", Name = "Очень длинное название беспроводного устройства", Level = -1 }
            }).ToArray();
            var encoded = DevicePower.Format(all);
            Check(DevicePower.Format(DevicePower.Parse(encoded)) == encoded, "device exchange round trip");
            Check(!DevicePower.Parse("bad\tmouse\t200\t1\tUnplugged\nbad").Any(), "invalid power list");
            Check(BluetoothPower.Kind("Клавиатура") == "keyboard" && BluetoothPower.Kind("Blue Mouse") == "mouse", "BT kind");
            foreach (string theme in new[] { "light", "dark" })
            {
                Theme.Set(theme);
                var strip = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                PowerView.Fill(strip, all, 2); Check(strip.Children.Count == 5, "power overflow");
                var bar = new Border { Background = Theme.WindowHeader, Child = strip, Height = 28, CornerRadius = new CornerRadius(5) };
                var root = new Border { Padding = new Thickness(12), Background = Theme.Solid, Child = new StackPanel { Children = {
                    bar, new Border { Margin = new Thickness(0,8,0,0), CornerRadius = new CornerRadius(10), Background = Theme.Card, Child = PowerView.Panel(all, 400) }
                } } };
                Layout(root, 324, 323);
                Check(strip.ActualWidth > 96 && strip.ActualWidth <= 180 && strip.DesiredSize.Height <= 24, "battery strip size");
                Snapshot(root, "power-" + theme, 1.5);
            }
        }

        // Exercise the actual overlay windows off screen. No appbar reservations,
        // keyboard hooks or simulated desktop input. Both mock monitors start full.
        static void BarChecks()
        {
            const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
            var features = (HashSet<string>)typeof(Features).GetField("active", statics).GetValue(null);
            var covers = (HashSet<string>)typeof(Shell).GetField("full", statics).GetValue(null);
            var startSlot = typeof(StartModule).GetField("current", statics);
            var barSlot = typeof(MenuBarModule).GetField("current", statics);
            Check(startSlot.GetValue(null) == null && barSlot.GetValue(null) == null && features.Count == 0, "use separate test shell");
            var first = new MonitorInfo { Device = "primary", Scale = 1, Bounds = new RECT { Left = -24000, Top = -22000, Right = -22400, Bottom = -21000 } };
            first.Work = first.Bounds; first.Work.Top += 36; first.Work.Bottom -= 96;
            var second = new MonitorInfo { Device = "other", Scale = 1.25, Bounds = new RECT { Left = -22400, Top = -22000, Right = -20480, Bottom = -20920 } };
            second.Work = second.Bounds; second.Work.Top += 44;
            var bars = new MenuBarModule(); var launcher = new StartModule();
            var list = (System.Collections.IList)Get(bars, "bars");
            var type = typeof(MenuBarModule).GetNestedType("Bar", BindingFlags.NonPublic);
            var initial = AppIndex.All; bool ready = AppIndex.Loaded;
            var previous = Native.GetForegroundWindow();
            try
            {
                AppIndex.All = SampleApps().Take(40).ToList(); AppIndex.Loaded = true;
                features.UnionWith(new[] { "bar", "barOnWin", "start", "batteries", "cc", "spot" });
                covers.Add(first.Device); covers.Add(second.Device);
                startSlot.SetValue(null, launcher); barSlot.SetValue(null, bars);
                var samples = PowerSample();
                Set(Get(bars, "peripherals"), "<Items>k__BackingField", samples);
                foreach (var monitor in new[] { first, second })
                {
                    var b = Activator.CreateInstance(type, bars, monitor); list.Add(b);
                    type.GetMethod("ShowPower").Invoke(b, new object[] { samples });
                    type.GetMethod("ApplyVisibility").Invoke(b, null);
                }
                var bar = list[0];
                var handle = ((HwndSource)Get(bar, "source")).Handle;
                var other = ((HwndSource)Get(list[1], "source")).Handle;
                Check(!Native.IsWindowVisible(handle) && !Native.IsWindowVisible(other), "bar over game at rest");
                foreach (var full in new[] { false, true })
                using (var panel = new StartWindow(full, true, false))
                {
                    Set(launcher, "window", panel);
                    typeof(StartWindow).GetMethod("OpenOn", Fields).Invoke(panel, new object[] { first });
                    panel.Above = true;
                    MenuBarModule.LauncherChanged(first); Pump(90);
                    Check(Native.IsWindowVisible(handle) && !Native.IsWindowVisible(other), "bar leaked onto other monitor");
                    Check(StartModule.BarOn(first) && !StartModule.BarOn(second), "scope of Win");
                    Check(MenuBarModule.OwnsInput(first, handle) && !MenuBarModule.OwnsInput(first, other) &&
                        !MenuBarModule.OwnsInput(first, new IntPtr(-3)), "bar input ownership");
                    var battery = (Button)Get(bar, "devices");
                    Check(battery.IsVisible && battery.ActualWidth > 90 && battery.ActualHeight <= 28, "hidden or oversized battery controls");
                    var inspect = new Action(delegate
                    {
                        var flyout = Get(bars, "flyout");
                        Check(flyout != null && panel.IsOpen, "bar click dismissed Launchpad");
                        var h = ((HwndSource)Get(flyout, "source")).Handle;
                        Check(Native.IsWindowVisible(h) && MenuBarModule.OwnsInput(first, h) && !MenuBarModule.OwnsInput(second, h), "flyout ownership");
                    });
                    battery.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); inspect();
                    var root = (FrameworkElement)((HwndSource)Get(bar, "source")).RootVisual;
                    var logo = Children<Button>(root).First(b => AutomationProperties.GetName(b) == "Меню системы");
                    logo.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); inspect();
                    Check(MenuBarModule.DismissPanel(first) && panel.IsOpen && Get(bars, "flyout") == null, "first dismissal must leave menu");
                    features.Remove("barOnWin"); MenuBarModule.LauncherChanged(first);
                    Check(!Native.IsWindowVisible(handle) && !MenuBarModule.OwnsInput(first, handle), "opt-out ignored");
                    features.Add("barOnWin"); MenuBarModule.LauncherChanged(first);
                    battery.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); inspect();
                    panel.Close(false); Pump(30);
                    Check(!Native.IsWindowVisible(handle) && Get(bars, "flyout") == null, "overlays after returning to game");
                    Console.WriteLine("Win {0}: bar scoped to one screen, 3 menus, opt-out, dismiss and release OK", full ? "full" : "compact");
                }
                Check(Native.GetForegroundWindow() == previous, "test unexpectedly moved focus");
            }
            finally
            {
                MenuBarModule.Dismiss();
                foreach (var bar in list) type.GetMethod("Close").Invoke(bar, null);
                covers.Remove(first.Device); covers.Remove(second.Device);
                features.Clear();
                startSlot.SetValue(null, null); barSlot.SetValue(null, null);
                AppIndex.All = initial; AppIndex.Loaded = ready;
            }
        }

        static void DeviceSettingsPicture(SettingsWindow win, Border root, string theme)
        {
            var scroll = (ScrollViewer)Get(win, "scroll");
            Layout(root, 784, 561);
            var controls = Children<Switch>((StackPanel)Get(win, "page"))
                .Where(s => AutomationProperties.GetName(s) == "Заряд LAMZU Maya X" ||
                            AutomationProperties.GetName(s) == "Заряд Arctis Nova 5").ToArray();
            Check(controls.Length == 2 && controls.Select(s => AutomationProperties.GetName(s)).Distinct().Count() == 2, "both per-device switches");
            // Clock, calendar and weather settings follow the devices. Centre the two rows in the viewport.
            double top = controls.Min(s => s.TranslatePoint(new Point(), scroll).Y);
            double bottom = controls.Max(s => s.TranslatePoint(new Point(), scroll).Y + s.ActualHeight);
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset + (top + bottom - scroll.ViewportHeight) / 2);
            Layout(root, 784, 561);
            Check(controls.All(s =>
            {
                var p = s.TranslatePoint(new Point(), scroll);
                return s.Visibility == Visibility.Visible && s.ActualWidth > 0 && s.ActualHeight > 0 && s.IsChecked == true &&
                    p.X >= 0 && p.X + s.ActualWidth <= scroll.ViewportWidth && p.Y >= 0 && p.Y + s.ActualHeight <= scroll.ViewportHeight;
            }), "visible per-device switches");
            Snapshot(root, "devices-" + theme);
        }

        static void MonitorSettings(SettingsWindow win, Border root)
        {
            Func<int, string, Switch> get = (index, name) =>
            {
                win.Show(index); Layout(root, 684, 381);
                return Children<Switch>((StackPanel)Get(win, "page")).Single(x => AutomationProperties.GetName(x) == name);
            };
            Action<Switch, bool> set = (control, value) =>
            {
                Check(control.IsEnabled, "toggle should be available");
                control.IsChecked = value; control.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Layout(root, 684, 381);
            };
            set(get(1, "Заряд LAMZU Maya X"), false);
            Check(Config.Load().HiddenPower.SetEquals(new[] { "mayaX" }), "per-device preference");
            set(get(1, "Заряд устройств"), false);
            Check(!Config.Load().Wanted("batteries"), "battery preference");
            set(get(1, "Заряд устройств"), true);
            Check(get(1, "Заряд LAMZU Maya X").IsChecked == false, "hidden device reappeared");
            set(get(1, "Заряд LAMZU Maya X"), true);
            Check(Config.Load().HiddenPower.Count == 0, "device was not restored");
            set(get(1, "Показывать по Win"), false);
            Check(!Config.Load().On("barOnWin"), "bar switch was not saved");
            set(get(1, "Показывать по Win"), true);
            set(get(2, "Launchpad"), false);
            Check(!get(1, "Показывать по Win").IsEnabled, "orphaned bar switch");
            set(get(2, "Launchpad"), true);
            Check(get(1, "Показывать по Win").IsEnabled && Config.Load().Wanted("barOnWin"), "bar switch not restored");
            set(get(2, "По активному окну"), true);
            set(get(2, "Снимок монитора"), false);
            Check(get(2, "По активному окну").IsEnabled, "video still active");
            set(get(2, "Запись монитора"), false);
            Check(!get(2, "По активному окну").IsEnabled && !Config.Load().Wanted("captureWindow"), "orphaned screen selector");
            set(get(2, "Снимок монитора"), true);
            Check(Config.Load().Wanted("captureWindow"), "screen selector not restored");
            set(get(2, "Запись монитора"), true);
            set(get(2, "По активному окну"), false);
        }

        // Opt-in on an idle test desktop where Win+Shift+X is free. Posts only to
        // the test sink. The injected writer receives bounds, never screen pixels.
        static void ShotKeyChecks()
        {
            int copies = 0;
            var before = Native.GetForegroundWindow();
            var first = new MonitorCapture(false, monitor =>
            {
                Check(Thread.CurrentThread.GetApartmentState() == ApartmentState.MTA, "UI Automation must run off the dispatcher");
                Check(monitor.Bounds.Width > 0 && monitor.Bounds.Height > 0, "empty screenshot");
                Interlocked.Increment(ref copies);
                return "Проверка вызова «Ножниц»";
            });
            var second = new MonitorCapture(false, delegate { throw new Exception("unexpected copy"); });
            var recording = new MonitorCapture(true, delegate { Interlocked.Increment(ref copies); return null; });
            try
            {
                first.Start(); recording.Start();
                bool rejected = false;
                try { second.Start(); } catch (InvalidOperationException) { rejected = true; }
                Check(rejected && Get(second, "sink") == null, "duplicate shortcut leaked a listener");
                var h = ((HwndSource)Get(first, "sink")).Handle;
                for (int i = 1; i <= 2; i++)
                {
                    Check(Native.PostMessage(h, 0x312, new IntPtr(1), new IntPtr(0x0058000C)), "test hotkey post");
                    Pump(280);
                    var notice = (HwndSource)Get(first, "notice");
                    Check(copies == i && notice != null && Native.IsWindowVisible(notice.Handle), "hotkey delivery");
                    long ex = Native.GetWindowLongPtr(notice.Handle, Native.GWL_EXSTYLE).ToInt64();
                    Check((ex & Native.WS_EX_NOACTIVATE) != 0 && (ex & Native.WS_EX_TRANSPARENT) != 0, "confirmation captured input");
                    Check(Native.GetForegroundWindow() == before, "confirmation stole focus");
                }
                var z = ((HwndSource)Get(recording, "sink")).Handle;
                Check(Native.PostMessage(z, 0x312, new IntPtr(1), new IntPtr(0x005A000C)), "test video hotkey post");
                Pump(3080);
                Check(copies == 3, "Win+Shift+Z delivery");
                Check(Get(first, "notice") == null && Get(first, "timeout") == null, "confirmation retained a window or timer");
                first.Stop();
                Check(!Native.IsWindow(h), "hotkey sink survived");
                second.Start();
                Console.WriteLine("Win+Shift+X and Z registered, conflict handled, three requests, focus intact, keys released");
            }
            finally { recording.Stop(); second.Stop(); first.Stop(); }
        }
    }
}
#endif
