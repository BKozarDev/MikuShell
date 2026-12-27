// Minimised windows glide into their app's Dock icon and grow out of it when restored.
// Windows draws this animation itself (DWM, both directions, at the monitor's refresh rate). While it starts, it asks the shell
// where the window goes: HSHELL_GETMINRECT, sent to every window registered with the documented RegisterShellHookWindow; the last
// one registered that answers decides. The module only answers with the Dock icon. So there is no overlay, no thumbnail, no
// change of the MinAnimate setting, and nothing runs in between. When it can, the module plays the genie effect instead (Genie.cs): then the
// answer is a rectangle without a size, and Windows shows the change at once, under our picture. The minimised window does not wait for the answer, and a late one
// (about 0.1 s and more) just leaves Windows' own target in place.
using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace MacShell
{
    public class MinimizeModule : IModule
    {
        [DllImport("user32.dll")] static extern bool RegisterShellHookWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool DeregisterShellHookWindow(IntPtr h);

        [DllImport("user32.dll")] static extern bool InSendMessage(); // a posted copy is not from Windows, its pointer cannot be trusted

        Target target; DispatcherTimer again;

        public void Start()
        {
            target = new Target();
            if (!RegisterShellHookWindow(target.Handle)) throw new InvalidOperationException("RegisterShellHookWindow failed");
            // A new taskbar registers after us and would decide; it may do so a little after it announces itself.
            again = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; again.Tick += delegate { again.Stop(); GoLast(); };
            Shell.ExplorerRestarted += OnExplorer;
            try { Genie.Start(); } catch (Exception e) { Log.Error("genie", e); } // without it Windows animates
        }

        public void Stop()
        {
            Shell.ExplorerRestarted -= OnExplorer; try { Genie.Stop(); } catch (Exception e) { Log.Error("genie", e); }
            if (again != null) again.Stop();
            if (target == null) return;
            DeregisterShellHookWindow(target.Handle); target.DestroyHandle(); target = null;
        }

        void OnExplorer() { GoLast(); again.Stop(); again.Start(); }
        void GoLast() { DeregisterShellHookWindow(target.Handle); if (!RegisterShellHookWindow(target.Handle)) Log.Write("minimize: could not register again"); }

        // A hidden top-level window that never shows; message-only windows are not asked.
        class Target : System.Windows.Forms.NativeWindow
        {
            readonly int shellHook = (int)Native.RegisterWindowMessage("SHELLHOOK");
            public Target()
            {
                CreateHandle(new System.Windows.Forms.CreateParams { Caption = "MacShellMinimize", Style = unchecked((int)0x80000000), ExStyle = 0x08000080 }); // popup; no-activate, tool window
            }
            protected override void WndProc(ref System.Windows.Forms.Message m)
            {
                if (m.Msg == shellHook && m.WParam.ToInt64() == 5 && m.LParam != IntPtr.Zero && InSendMessage()) // HSHELL_GETMINRECT has a reply only while the sender waits
                {
                    try { if (Answer(m.LParam)) { m.Result = new IntPtr(1); return; } } catch (Exception e) { Log.Error("minimize", e); }
                }
                base.WndProc(ref m);
            }
            // A sent message can still have a bad address. Ask Windows to copy only in our own process.
            [StructLayout(LayoutKind.Sequential)] struct Region { public IntPtr Base, Allocation; public uint Flags; public UIntPtr Size; public uint State, Protect, Type; }
            [DllImport("kernel32.dll")] static extern UIntPtr VirtualQuery(IntPtr at, out Region r, UIntPtr size);
            [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
            [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr self, IntPtr at, out IntPtr h, UIntPtr size, out UIntPtr n);
            [DllImport("kernel32.dll")] static extern bool WriteProcessMemory(IntPtr self, IntPtr at, ref long rect, UIntPtr size, out UIntPtr n);
            static bool Put(IntPtr info, long rect)
            {
                UIntPtr n; return WriteProcessMemory(GetCurrentProcess(), IntPtr.Add(info, IntPtr.Size), ref rect, (UIntPtr)8, out n) && n.ToUInt64() == 8;
            }
            static bool Answer(IntPtr info)
            {
                Region a; IntPtr h; UIntPtr n; RECT r;
                if ((info.ToInt64() & (IntPtr.Size - 1)) != 0 || VirtualQuery(info, out a, (UIntPtr)Marshal.SizeOf(typeof(Region))) == UIntPtr.Zero) return false;
                if (a.State != 0x1000 || a.Protect != 4 || a.Type != 0x20000 || (ulong)(info.ToInt64() - a.Base.ToInt64() + IntPtr.Size + 8) > a.Size.ToUInt64()) return false;
                if (!ReadProcessMemory(GetCurrentProcess(), info, out h, (UIntPtr)IntPtr.Size, out n) || n.ToUInt64() != (ulong)IntPtr.Size || !Native.IsWindow(h)) return false;
                if (Genie.Restoring(h) || Genie.Vanishing(h)) return Put(info, 0);
                if (!Genie.IconOf(h, out r)) return false; // unknown icon or hidden Dock: Windows' own target
                IntPtr mon = Native.MonitorFromWindow(h, 2);
                foreach (var m in MonitorInfo.All()) if (m.Handle == mon && Shell.IsFullscreen(m)) return false;
                if (Genie.Minimising(h, r)) return Put(info, 0); // four zeros: at once
                // SHELLHOOKINFO { HWND hwnd; RECT rc; }: the rectangle travels as four 16-bit numbers, not as a RECT.
                return Put(info, (ushort)r.Left | ((long)(ushort)r.Top << 16) | ((long)(ushort)r.Right << 32) | ((long)(ushort)r.Bottom << 48));
            }
        }
    }
}
