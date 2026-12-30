// The volume of one program, as in the volume mixer of Windows: its audio sessions on all outputs in use. The system volume stays as it is.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace MacShell
{
    static class AppVolume
    {
        // False when the program has no audio session (it has not played anything yet). Call from a worker.
        public static bool Get(string program, out double level, out bool muted)
        {
            double l = 0; bool m = true, any = false;
            Each(program, delegate (IAppSessionVolume v) { float f; int mute; if (v.GetMasterVolume(out f) < 0 || v.GetMute(out mute) < 0) return; any = true; l = Math.Max(l, f); m &= mute != 0; });
            level = l; muted = any && m; return any;
        }
        public static void Set(string program, double level, bool muted)
        {
            float f = (float)Math.Max(0, Math.Min(1, level)); var by = Guid.Empty; Each(program, delegate (IAppSessionVolume v) { v.SetMasterVolume(f, ref by); v.SetMute(muted ? 1 : 0, ref by); });
        }

        // Read only the Windows stream state. Never capture audio or change volume.
        internal static bool Active(string program)
        {
            bool active=false;
            Each(program,delegate(IAppSessionVolume v) {
                var session=v as IAppSession;
                int state;
                if(session!=null && session.GetState(out state)>=0 && state==1)active=true;
            });
            return active;
        }

        // Windows has one device enumerator per process and hands it out again and again. The menu bar holds it on its own thread, where a
        // wrapper of .NET would stay bound; so each time a wrapper of our own is made here, and only that one is let go.
        static T Own<T>(IntPtr p, List<object> held) where T : class
        {
            if (p == IntPtr.Zero) return null; try { object o = Marshal.GetUniqueObjectForIUnknown(p); held.Add(o); return o as T; } finally { Marshal.Release(p); }
        }
        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid id, IntPtr outer, int context, ref Guid iid, out IntPtr o);
        static void Each(string program, Action<IAppSessionVolume> act)
        {
            var held = new List<object>();
            try
            {
                Guid id = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), want = typeof(IAppDevices).GUID; IntPtr p; if (CoCreateInstance(ref id, IntPtr.Zero, 23, ref want, out p) < 0) return;
                var all = Own<IAppDevices>(p, held); if (all == null || all.EnumAudioEndpoints(0, 1, out p) < 0) return; var list = Own<IAppDeviceList>(p, held); if (list == null) return; // playback, active
                int devices; list.GetCount(out devices);
                for (int i = 0; i < devices; i++)
                {
                    if (list.Item(i, out p) < 0) continue; var d = Own<IAppDevice>(p, held); Guid iid = typeof(IAppSessions).GUID; if (d == null || d.Activate(ref iid, 23, IntPtr.Zero, out p) < 0) continue; var manager = Own<IAppSessions>(p, held);
                    if (manager == null || manager.GetSessionEnumerator(out p) < 0) continue; var sessions = Own<IAppSessionList>(p, held); if (sessions == null) continue; int count; sessions.GetCount(out count);
                    for (int k = 0; k < count; k++)
                    {
                        if (sessions.GetSession(k, out p) < 0) continue; var s = Own<object>(p, held); var c = s as IAppSession; var v = s as IAppSessionVolume; uint pid; if (c == null || v == null || c.GetProcessId(out pid) < 0 || pid == 0) continue;
                        if (string.Equals(Path.GetFileNameWithoutExtension(Native.ProcessPath(pid) ?? ""), program, StringComparison.OrdinalIgnoreCase)) act(v);
                    }
                }
            }
            finally { for (int i = held.Count - 1; i >= 0; i--) try { Marshal.ReleaseComObject(held[i]); } catch (ArgumentException) { } }
        }


        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAppDevices { [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IntPtr list); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAppDeviceList { [PreserveSig] int GetCount(out int count); [PreserveSig] int Item(int i, out IntPtr device); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAppDevice { [PreserveSig] int Activate(ref Guid iid, int context, IntPtr p, out IntPtr o); }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAppSessions { [PreserveSig] int GetAudioSessionControl(IntPtr id, int flags, out IntPtr c); [PreserveSig] int GetSimpleAudioVolume(IntPtr id, int flags, out IntPtr v); [PreserveSig] int GetSessionEnumerator(out IntPtr list); }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAppSessionList { [PreserveSig] int GetCount(out int count); [PreserveSig] int GetSession(int i, out IntPtr session); }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAppSession
        {
            [PreserveSig] int GetState(out int s); [PreserveSig] int GetDisplayName(out IntPtr s); [PreserveSig] int SetDisplayName(IntPtr s, IntPtr c); [PreserveSig] int GetIconPath(out IntPtr s); [PreserveSig] int SetIconPath(IntPtr s, IntPtr c);
            [PreserveSig] int GetGroupingParam(out Guid g); [PreserveSig] int SetGroupingParam(IntPtr g, IntPtr c); [PreserveSig] int RegisterAudioSessionNotification(IntPtr n); [PreserveSig] int UnregisterAudioSessionNotification(IntPtr n);
            [PreserveSig] int GetSessionIdentifier(out IntPtr s); [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr s); [PreserveSig] int GetProcessId(out uint pid);
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAppSessionVolume { [PreserveSig] int SetMasterVolume(float level, ref Guid by); [PreserveSig] int GetMasterVolume(out float level); [PreserveSig] int SetMute(int mute, ref Guid by); [PreserveSig] int GetMute(out int mute); }
    }
}
