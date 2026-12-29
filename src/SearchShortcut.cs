using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace MacShell
{
    // Do not keep a system hotkey assigned over a game and merely ignore the
    // notification: by WM_HOTKEY the foreground program has already lost it.
    internal sealed class SearchShortcut : IModule
    {
        const int Id = 1, WmHotkey = 0x312;
        const uint Alt = 1, NoRepeat = 0x4000, Space = 0x20;
        [DllImport("user32.dll")] static extern bool GetClipCursor(out RECT rect);

        HwndSource sink;
        Native.WinEventProc events;
        IntPtr hook;
        DispatcherTimer check;
        List<MonitorInfo> displays;
        RECT desktop;
        bool registered, conflict, refreshing;
        int lastFailure;

        public void Start()
        {
            if (sink != null) return;
            sink = new HwndSource(new HwndSourceParameters("MacShellSearchKey") {
                ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = 0, Height = 0
            });
            sink.AddHook(Receive);
            Shell.DisplaysChanged += Screens;
            Shell.FullscreenChanged += Refresh;
            // Foreground, menu, move/size and capture transitions, including
            // our own search window. This observes no keystrokes or text.
            events = delegate { Refresh(); };
            hook = Native.SetWinEventHook(3, 11, IntPtr.Zero, events, 0, 0, 0);
            // ClipCursor has no corresponding event. Also recover if an event
            // arrived before the foreground thread had finished switching.
            check = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
            check.Tick += Tick;
            check.Start();
            Screens();
        }

        public void Stop()
        {
            Shell.DisplaysChanged -= Screens;
            Shell.FullscreenChanged -= Refresh;
            if (check != null) { check.Stop(); check.Tick -= Tick; check = null; }
            if (hook != IntPtr.Zero) { Native.UnhookWinEvent(hook); hook = IntPtr.Zero; }
            events = null;
            if (sink == null) return;
            Release();
            sink.RemoveHook(Receive);
            sink.Dispose();
            sink = null;
        }

        void Screens()
        {
            displays = MonitorInfo.All();
            if (displays.Count > 0)
                desktop = new RECT { Left = displays.Min(m => m.Bounds.Left), Top = displays.Min(m => m.Bounds.Top),
                    Right = displays.Max(m => m.Bounds.Right), Bottom = displays.Max(m => m.Bounds.Bottom) };
            Refresh();
        }

        internal static bool Free(LookNative.GUITHREADINFO info, RECT clip, RECT bounds)
        {
            // GUI_INMOVESIZE, INMENUMODE, SYSTEMMENUMODE, POPUPMENUMODE.
            // A focused editor and a blinking caret are ordinary input.
            return (info.Flags & 0x1E) == 0 && info.Capture == IntPtr.Zero &&
                info.MoveSize == IntPtr.Zero && info.MenuOwner == IntPtr.Zero &&
                clip.Left <= bounds.Left && clip.Top <= bounds.Top &&
                clip.Right >= bounds.Right && clip.Bottom >= bounds.Bottom;
        }

        internal static bool Game(string windowClass)
        {
            switch (windowClass) {
                case "UnityWndClass": case "UnrealWindow": case "Valve001":
                case "Valve002": case "LWJGL": case "D3D Window": return true;
                default: return false;
            }
        }

        MonitorInfo Target()
        {
            IntPtr front = Native.GetForegroundWindow();
            if (front == IntPtr.Zero || displays == null || displays.Count == 0) return null;
            uint pid, tid = Native.GetWindowThreadProcessId(front, out pid);
            var info = new LookNative.GUITHREADINFO { Size = Marshal.SizeOf(typeof(LookNative.GUITHREADINFO)) };
            RECT clip;
            if (tid == 0 || !LookNative.GetGUIThreadInfo(tid, ref info) || !GetClipCursor(out clip) ||
                !Free(info, clip, desktop)) return null;

            string type = Native.Class(front);
            if (Game(type)) return null;
            bool background = type == "Progman" || type == "WorkerW" || type == "Shell_TrayWnd" || type == "Shell_SecondaryTrayWnd";
            var handle = Native.MonitorFromWindow(front, 2);
            POINT cursor;
            // The desktop window can span several monitors. Use the pointer
            // there, and the foreground window everywhere else.
            var screen = background && Native.GetCursorPos(out cursor)
                ? displays.Find(m => cursor.X >= m.Bounds.Left && cursor.X < m.Bounds.Right &&
                                      cursor.Y >= m.Bounds.Top && cursor.Y < m.Bounds.Bottom)
                : displays.Find(m => m.Handle == handle);
            if (screen == null || Shell.IsFullscreen(screen) || (!background && Shell.Covers(front, pid, screen)))
                return null;
            return Native.GetForegroundWindow() == front ? screen : null;
        }

        void Tick(object sender, EventArgs args) { Refresh(); }
        void Release()
        {
            if (!registered) return;
            MenuBarModule.Win.UnregisterHotKey(sink.Handle, Id);
            registered = false;
        }
        void Refresh()
        {
            if (sink == null || refreshing) return;
            refreshing = true;
            try {
                if (Target() == null) { Release(); return; }
                if (registered || (conflict && unchecked((uint)(Environment.TickCount - lastFailure)) < 5000)) return;
                registered = MenuBarModule.Win.RegisterHotKey(sink.Handle, Id, Alt | NoRepeat, Space);
                if (!registered) {
                    if (!conflict) Log.Write("search: Alt+Space unavailable, will retry");
                    lastFailure = Environment.TickCount;
                }
                conflict = !registered;
            } catch (Exception e) { Release(); Log.Error("search shortcut", e); }
            finally { refreshing = false; }
        }

        IntPtr Receive(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message != WmHotkey || w != new IntPtr(Id) || !registered) return IntPtr.Zero;
            handled = true;
            try {
                // Check again in case capture began while WM_HOTKEY was queued.
                var screen = Target();
                if (screen == null) Release();
                else SpotlightModule.Shortcut(screen);
            } catch (Exception e) { Log.Error("search shortcut", e); }
            return IntPtr.Zero;
        }
    }
}
