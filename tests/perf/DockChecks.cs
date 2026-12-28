#if CURRENT
using System;
using System.Collections.Generic;
using System.Linq;

namespace MacShell
{
    // Which monitors get a Dock.
    static partial class Perf
    {
        static MonitorInfo Display(string name, int left, bool first) { return new MonitorInfo { Device = name, Scale = 1, Primary = first, Bounds = new RECT { Left = left, Right = left + 1920, Bottom = 1080 } }; }
        static void DockChecks()
        {
            var main = Display("a", 0, true); var other = Display("b", 1920, false); var driver = Display("v", 3840, false); var all = new List<MonitorInfo> { driver, main, other };
            Func<string[], string> with = driven => string.Join(" ", DockModule.Others(all, new HashSet<string>(driven)).Select(m => m.Device));
            Check(with(new string[0]) == "v b", "every other monitor: " + with(new string[0])); Check(with(new[] { "v" }) == "b", "a Dock where nobody looks: " + with(new[] { "v" }));
            Check(with(new[] { "a", "b", "v" }) == "v b", "remote desktop: " + with(new[] { "a", "b", "v" })); Check(DockModule.Others(new List<MonitorInfo>(), new HashSet<string>()).Count == 0, "no monitor at all");

            const string card = @"\\?\PCI#VEN_10DE&DEV_2783#4&384b018&0&0009#{x}", driven_ = @"\\?\ROOT#DISPLAY#0001#{x}", remote = @"\\?\SWD#REMOTEDISPLAYENUM#RdpIdd#{x}", station = @"\\?\USB#VID_17E9&PID_6000#{x}";
            Check(!CcNative.Virtual(10, card) && !CcNative.Virtual(5, card) && !CcNative.Virtual(unchecked((int)0x80000000), card), "a real monitor taken for a virtual one");
            Check(CcNative.Virtual(5, driven_) && CcNative.Virtual(17, remote) && CcNative.Virtual(0, remote), "a virtual monitor taken for a real one");
            Check(!CcNative.Virtual(16, station) && !CcNative.Virtual(15, remote) && !CcNative.Virtual(5, ""), "a monitor on USB or in the air, or an unknown one, taken for a virtual one");
            Console.WriteLine("virtual screens here: " + string.Join(" ", CcNative.VirtualScreens().DefaultIfEmpty("none")));
        }
    }
}
#endif
