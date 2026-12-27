// One poll for all menu bars. A settings change invalidates an outstanding
// read, without opening a second handle to the same receiver.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Devices.Enumeration.Pnp;
using Windows.Gaming.Input;
using Windows.System.Power;

namespace MacShell
{
    internal sealed class DevicePower
    {
        internal static string ListFile { get { return Path.Combine(Log.Dir, "device-power.txt"); } }
        internal Peripheral[] Items { get; private set; } = new Peripheral[0];
        internal event Action Changed;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        bool enabled, busy, again, sleepingMouse;
        POINT lastPoint;
        int sampled;
        string selection, published;
        int revision;
        static readonly object writer = new object();
        static int lastWrite;

        internal DevicePower() { timer.Tick += delegate { timer.Stop(); Read(); }; }

        internal void Configure()
        {
            bool active = Features.Active("batteries");
            if (active == enabled && (!active || selection == Features.Config.PowerKey)) return;
            if (!active) { Stop(); return; }
            enabled = true; selection = Features.Config.PowerKey; published = null;
            revision++; timer.Stop();
            // A hidden device disappears immediately, even while a receiver is asleep.
            Items = Items.Where(p => !Features.Config.HiddenPower.Contains(p.Id)).ToArray();
            Changed?.Invoke();
            Read();
        }

        internal void Stop()
        {
            timer.Stop(); enabled = again = sleepingMouse = false; revision++;
            Items = new Peripheral[0];
            if (selection != null) Publish("");
            selection = null; Changed?.Invoke();
        }

        internal void DevicesChanged()
        {
            if (enabled) After(1300);
        }

        // Reuse the bar's existing layout tick. A sleeping receiver needs no
        // fast polling, just one fresh reading after the pointer starts moving.
        internal void CheckMouse()
        {
            if (!sleepingMouse || !enabled || busy || unchecked(Environment.TickCount - sampled) < 4000) return;
            POINT p;
            if (Native.GetCursorPos(out p) && (p.X != lastPoint.X || p.Y != lastPoint.Y))
            {
                sleepingMouse = false;
                After(470);
            }
        }

        internal void Inspect()
        {
            if (enabled && !busy && unchecked(Environment.TickCount - sampled) > 5000) { timer.Stop(); Read(); }
        }

        void After(int ms)
        {
            timer.Stop(); timer.Interval = TimeSpan.FromMilliseconds(ms); timer.Start();
        }

        void Read()
        {
            if (!enabled) return;
            if (busy) { again = true; return; }
            busy = true; again = false;
            int version = revision;
            var hidden = new HashSet<string>(Features.Config.HiddenPower);
            Task.Run(delegate
            {
                var all = new List<Peripheral>();
                try { PeripheralHid.Scan(all, id => !hidden.Contains(id)); }
                catch (Exception e) { Log.Error("battery receiver", e); }
                try { BluetoothPower.Scan(all, hidden); }
                catch (Exception e) { Log.Error("battery bluetooth", e); }
                try { ControllerPower.Scan(all, hidden); }
                catch (Exception e) { Log.Error("battery gamepad", e); }
                var result = all.OrderBy(p => p.Kind == "headphones" ? 0 : p.Kind == "mouse" ? 1 : 2)
                    .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id).ToArray();
                string text = Format(result);
                ui.BeginInvoke(new Action(delegate
                {
                    busy = false;
                    if (!enabled) return;
                    sampled = Environment.TickCount;
                    sleepingMouse = result.Any(p => p.Kind == "mouse" && p.Level < 0 && !hidden.Contains(p.Id)) && Native.GetCursorPos(out lastPoint);
                    if (version == revision && published != text)
                    {
                        Items = result.Where(p => !hidden.Contains(p.Id)).ToArray();
                        Publish(text); Changed?.Invoke();
                    }
                    if (again || version != revision) Read();
                    else if (!timer.IsEnabled) After(60000);
                }));
            });
        }

        void Publish(string text)
        {
            published = text;
            int version = Interlocked.Increment(ref lastWrite);
            Task.Run(delegate
            {
                lock (writer)
                {
                    if (version != Volatile.Read(ref lastWrite)) return;
                    try { Exchange.Write(ListFile, text, false, false); }
                    catch (Exception e)
                    {
                        Log.Error("battery list", e);
                        ui.BeginInvoke(new Action(delegate { if (version == lastWrite) published = null; }));
                    }
                }
            });
        }

        // No hardware IDs or Bluetooth addresses in the settings exchange.
        internal static string Format(IEnumerable<Peripheral> list)
        {
            return string.Join("\n", list.Select(p => p.Id + "\t" + p.Kind + "\t" + p.Level + "\t" + (p.Charging ? "1" : "0") + "\t" +
                new string(p.Name.Where(c => !char.IsControl(c)).Take(120).ToArray())));
        }

        internal static IEnumerable<Peripheral> Parse(string text)
        {
            foreach (string line in (text ?? "").Split('\n'))
            {
                var a = line.TrimEnd('\r').Split('\t'); int level;
                if (a.Length != 5 || a[0].Length == 0 || a[0].Length > 40 || !a[0].All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_') ||
                    a[4].Length == 0 || a[4].Length > 120 || !int.TryParse(a[2], out level) || level < -1 || level > 100) continue;
                yield return new Peripheral { Id = a[0], Name = a[4], Kind = a[1], Level = level, Charging = level >= 0 && a[3] == "1" };
            }
        }
    }

    internal static class ControllerPower
    {
        // Standard controller reports only. Do not open a raw input stream, ask
        // for readings, or approximate a percentage when capacity is missing.
        internal static int Percent(int? remaining, int? full)
        {
            if (!remaining.HasValue || !full.HasValue || full <= 0 || remaining < 0 || remaining > full) return -1;
            return (int)Math.Round(100.0 * remaining.Value / full.Value, MidpointRounding.AwayFromZero);
        }

        static string Key(string id)
        {
            // Stable local preference key across application restarts.
            ulong hash = 14695981039346656037UL;
            foreach (char c in id) hash = unchecked((hash ^ c) * 1099511628211UL);
            return "pad" + hash.ToString("X16");
        }

        internal static void Scan(List<Peripheral> list, HashSet<string> hidden)
        {
            foreach (var device in RawGameController.RawGameControllers)
            {
                try
                {
                    if (!device.IsWireless || string.IsNullOrEmpty(device.NonRoamableId)) continue;
                    string key = Key(device.NonRoamableId);
                    string name = string.IsNullOrWhiteSpace(device.DisplayName) ? "Геймпад" : device.DisplayName;
                    if (list.Any(p => p.Id == key || (p.Id.StartsWith("bt") && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))) continue;
                    var pwr = new Peripheral { Id = key, Kind = "gamepad", Name = name };
                    if (!hidden.Contains(key))
                    {
                        var report = ((IGameControllerBatteryInfo)device).TryGetBatteryReport();
                        if (report == null || report.Status == BatteryStatus.NotPresent) continue;
                        pwr.Level = Percent(report.RemainingCapacityInMilliwattHours, report.FullChargeCapacityInMilliwattHours);
                        if (pwr.Level < 0) continue;
                        pwr.Charging = report.Status == BatteryStatus.Charging;
                    }
                    list.Add(pwr);
                }
                catch (Exception) { } // wireless controller disconnected during enumeration
            }
        }
    }

    internal static class BluetoothPower
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Property
        {
            public Guid Category; public uint Key;
            public Property(string category, uint key) { Category = new Guid(category); Key = key; }
        }
        static Property level = new Property("104ea319-6ee2-4701-bd47-8ddbf425bbe5", 2);
        static Property container = new Property("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_Size(out int chars, string filter, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List(string filter, [Out] byte[] buffer, int chars, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNode(out uint node, string path, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_Property(uint node, ref Property key, out uint type, [Out] byte[] data, ref int length, int flags);

        // A paired, disconnected Bluetooth device can retain a battery property
        // indefinitely. Check the *container* connection before displaying it.
        internal static void Scan(List<Peripheral> list, HashSet<string> hidden)
        {
            const int presentEnumerator = 0x101;
            var levels = new Dictionary<Guid, int>();
            foreach (var bus in new[] { "BTHENUM", "BTHLE", "BTHLEDEVICE", "BTHHFENUM" })
            {
                int n;
                if (CM_Get_Device_ID_List_Size(out n, bus, presentEnumerator) != 0 || n < 2 || n > 512000) continue;
                var data = new byte[n * 2];
                if (CM_Get_Device_ID_List(bus, data, n, presentEnumerator) != 0) continue;
                foreach (var path in Encoding.Unicode.GetString(data).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    uint node, type; int size = 1;
                    var value = new byte[1];
                    if (CM_Locate_DevNode(out node, path, 0) != 0 ||
                        CM_Get_DevNode_Property(node, ref level, out type, value, ref size, 0) != 0 || type != 3 || size != 1 || value[0] > 100) continue;
                    var id = new byte[16]; size = id.Length;
                    if (CM_Get_DevNode_Property(node, ref container, out type, id, ref size, 0) == 0 && type == 13 && size == 16)
                        levels[new Guid(id)] = value[0];
                }
            }
            if (levels.Count == 0) return;
            const string connection = "System.Devices.Connected", name = "System.ItemNameDisplay";
            // Request only containers with a percentage. Resolving every system
            // device's friendly name can take seconds on machines with many drivers.
            using (var timeout = new CancellationTokenSource(1800))
            {
                var pending = levels.Select(async pair =>
                {
                    try
                    {
                        var device = await PnpObject.CreateFromIdAsync(PnpObjectType.DeviceContainer, pair.Key.ToString("B"),
                            new[] { connection, name }).AsTask(timeout.Token).ConfigureAwait(false);
                        object online, label;
                        if (device != null && device.Properties.TryGetValue(connection, out online) && true.Equals(online) &&
                            device.Properties.TryGetValue(name, out label) && !string.IsNullOrWhiteSpace(label as string))
                        {
                            string key = "bt" + pair.Key.GetHashCode().ToString("X8");
                            return new Peripheral { Id = key, Name = (string)label, Kind = Kind((string)label), Level = hidden.Contains(key) ? -1 : pair.Value };
                        }
                    }
                    catch (Exception) { } // unplugged, sleeping or the provider did not respond
                    return null;
                }).ToArray();
                Task.WaitAll(pending, 2000);
                foreach (var t in pending) if (t.Status == TaskStatus.RanToCompletion && t.Result != null) list.Add(t.Result);
            }
        }

        internal static string Kind(string name)
        {
            string s = name.ToLowerInvariant();
            if (s.Contains("мыш") || s.Contains("mouse")) return "mouse";
            if (s.Contains("gamepad") || s.Contains("controller") || s.Contains("геймпад") || s.Contains("контроллер")) return "gamepad";
            if (s.Contains("keyboard") || s.Contains("клавиатур")) return "keyboard";
            if (s.Contains("head") || s.Contains("buds") || s.Contains("pods") || s.Contains("наушник") || s.Contains("гарнитур")) return "headphones";
            return "bluetooth";
        }
    }
}
