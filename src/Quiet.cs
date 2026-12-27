// "Do Not Disturb" of Windows. There is no official way to switch it, so this asks the same component of Explorer that the settings
// page and the notification centre of Windows ask (QuietHoursSettings, not documented; the interface is described at
// https://gist.github.com/riverar/085d98ffb1343e92225a10817109b2e3). Should Windows ever change it, the call fails and nothing else
// happens. Every call can take a moment: pool threads only.
using System;
using System.Runtime.InteropServices;

namespace MacShell
{
    static class Quiet
    {
        const string Off = "Microsoft.QuietHoursProfile.Unrestricted", Priority = "Microsoft.QuietHoursProfile.PriorityOnly";

        // null: Windows does not say.
        public static bool? On
        {
            get
            {
                var s = Get(); try { string user, now; if (s.GetUser(out user) != 0 || string.IsNullOrEmpty(user)) return null; return user != Off || (s.GetActive(out now) == 0 && !string.IsNullOrEmpty(now) && now != Off); }
                finally { Marshal.ReleaseComObject(s); }
            }
        }
        public static void Set(bool on)
        {
            var s = Get();
            try
            {
                Marshal.ThrowExceptionForHR(s.SetUser(on ? Priority : Off)); if (on) return;
                // A rule of Windows, for example "while I play a game", can keep it on.
                string now; IMoments m; if (s.GetActive(out now) != 0 || string.IsNullOrEmpty(now) || now == Off || s.GetMoments(out m) != 0) return;
                try { m.TurnOff(); } finally { Marshal.ReleaseComObject(m); }
            }
            finally { Marshal.ReleaseComObject(s); }
        }
        static ISettings Get()
        {
            Guid c = new Guid("f53321fa-34f8-4b7f-b9a3-361877cb94cf"), i = typeof(ISettings).GUID; object o; Marshal.ThrowExceptionForHR(CoCreateInstance(ref c, IntPtr.Zero, 4, ref i, out o)); return (ISettings)o; // a server in another process
        }
        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid c, IntPtr outer, int where, ref Guid i, [MarshalAs(UnmanagedType.IUnknown)] out object o);

        [ComImport, Guid("6bff4732-81ec-4ffb-ae67-b6c1bc29631f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISettings
        {
            [PreserveSig] int GetUser([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int SetUser([MarshalAs(UnmanagedType.LPWStr)] string id);
            void _GetProfile(); void _GetAllProfileData(); void _GetDisplayName();
            [PreserveSig] int GetMoments(out IMoments m);
            void _GetOff(); void _GetMoment(); void _SetMoment();
            [PreserveSig] int GetActive([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
        [ComImport, Guid("b0217783-87b7-422c-b902-5c148c14f150"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMoments { void _GetAll(); void _Get(); [PreserveSig] int TurnOff(); }
    }
}
