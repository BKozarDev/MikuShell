// Battery-status reports only. Match the vendor, product, USB interface, HID
// collection and report sizes before sending a query. Never open input collections.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MacShell
{
    internal sealed class Peripheral
    {
        internal string Id, Name, Kind;
        internal int Level = -1;
        internal bool Charging;
        internal string Status { get { return Level < 0 ? "Нет данных" : Level + " %" + (Charging ? " · Заряжается" : ""); } }
    }

    internal static class PeripheralHid
    {
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid id);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_List_Size(out int chars, ref Guid id, string filter, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_List(ref Guid id, string filter, [Out] byte[] list, int chars, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string path, uint access, int share, IntPtr security, int creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle handle, IntPtr operation);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
        [StructLayout(LayoutKind.Sequential, Size = 64)]
        struct Caps { public ushort Usage, Page, Input, Output, Feature; }
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, out Caps caps);
        [DllImport("hid.dll")] static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] report, int length);
        [DllImport("hid.dll")] static extern bool HidD_GetFeature(SafeFileHandle handle, [In, Out] byte[] report, int length);

        static string[] Present()
        {
            Guid id; int n; HidD_GetHidGuid(out id);
            if (CM_Get_Device_Interface_List_Size(out n, ref id, null, 0) != 0 || n < 2 || n > 2000000) return new string[0];
            var bytes = new byte[n * 2];
            if (CM_Get_Device_Interface_List(ref id, null, bytes, n, 0) != 0) return new string[0];
            return Encoding.Unicode.GetString(bytes).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }

        static bool Describe(string path, out Caps caps)
        {
            caps = new Caps();
            using (var file = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                IntPtr p;
                if (file.IsInvalid || !HidD_GetPreparsedData(file, out p)) return false;
                try { return HidP_GetCaps(p, out caps) == 0x00110000; }
                finally { HidD_FreePreparsedData(p); }
            }
        }

        internal static void Scan(List<Peripheral> list, Func<string, bool> wanted, Action<string> probe = null)
        {
            foreach (var path in Present())
            {
                var id = path.ToUpperInvariant();
                string product = null;
                if (id.Contains("#VID_1038&PID_2232&MI_03#")) product = "Arctis Nova 5";
                if (id.Contains("#VID_1038&PID_2253&MI_03#")) product = "Arctis Nova 5X";
                bool maya = id.Contains("#VID_373E&PID_001E&MI_02") || id.Contains("#VID_373E&PID_001C&MI_02");
                if (maya) product = "LAMZU Maya X";
                if (product == null) continue;
                Caps caps;
                if (!Describe(path, out caps)) continue;
                if (probe != null) probe(string.Format("{0}: {1:X4}/{2:X4}, in {3}, out {4}, feature {5}", product, caps.Page, caps.Usage, caps.Input, caps.Output, caps.Feature));
                if (maya ? caps.Page != 0xffff || caps.Usage != 0 || caps.Feature != 65
                         : caps.Page != 0xffc0 || caps.Usage != 1 || caps.Input != 65 || caps.Output != 65) continue;
                var item = new Peripheral { Id = maya ? "mayaX" : product.EndsWith("X") ? "nova5x" : "nova5", Kind = maya ? "mouse" : "headphones", Name = product };
                if (wanted(item.Id)) try
                {
                    if (maya) Maya(item, path);
                    else Nova(item, path, caps.Input, caps.Output);
                }
                catch (IOException) { } // asleep or disconnected between enumeration and the query
                catch (UnauthorizedAccessException) { }
                var previous = list.FindIndex(x => x.Id == item.Id);
                if (previous < 0) list.Add(item);
                else if (item.Level >= 0 && (item.Charging || list[previous].Level < 0)) list[previous] = item;
            }
        }

        static void Maya(Peripheral device, string path)
        {
            using (var handle = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (handle.IsInvalid) return;
                var request = new byte[65];
                request[3] = request[4] = 2; request[6] = 0x83;
                if (!HidD_SetFeature(handle, request, request.Length)) return;
                // A0 is an ACK, not a zero percent reading. Poll the result
                // of the same request briefly, without sending more commands.
                foreach (int delay in new[] { 35, 45, 70 })
                {
                    Thread.Sleep(delay);
                    var answer = new byte[65];
                    if (!HidD_GetFeature(handle, answer, answer.Length)) return;
                    if (answer[1] == 0xA0 && answer[6] == 0x83) continue;
                    MayaStatus(device, answer); return;
                }
            }
        }

        internal static void MayaStatus(Peripheral device, byte[] r)
        {
            device.Level = -1; device.Charging = false;
            if (r.Length < 9 || r[1] != 0xA1 || r[6] != 0x83 || r[8] == 0 || r[8] > 100) return;
            device.Level = r[8]; device.Charging = r[7] == 1;
        }

        static void Nova(Peripheral device, string path, int input, int output)
        {
            using (var handle = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero))
            {
                if (handle.IsInvalid) return;
                using (var stream = new FileStream(handle, FileAccess.ReadWrite, 1, true))
                {
                    var query = new byte[output]; query[1] = 0xB0;
                    var send = stream.BeginWrite(query, 0, query.Length, null, null);
                    if (!send.AsyncWaitHandle.WaitOne(300)) CancelIoEx(handle, IntPtr.Zero);
                    stream.EndWrite(send);
                    var answer = new byte[input];
                    var get = stream.BeginRead(answer, 0, answer.Length, null, null);
                    if (!get.AsyncWaitHandle.WaitOne(400)) CancelIoEx(handle, IntPtr.Zero);
                    int n = stream.EndRead(get);
                    if (n >= 6) NovaStatus(device, answer);
                }
            }
        }

        internal static void NovaStatus(Peripheral device, byte[] r)
        {
            // Windows includes the report-ID byte in an unnumbered HID input report.
            device.Level = -1; device.Charging = false;
            if (r.Length < 6 || r[0] != 0 || r[1] != 0xB0 || r[2] == 2 || r[4] > 100) return;
            device.Level = r[4]; device.Charging = r[5] == 1;
        }
    }
}
