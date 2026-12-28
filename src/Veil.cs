// The mouse over a game while its Dock is out. A game hides the pointer over its own window, and nobody else can show it there. So a sheet
// that cannot be seen lies between the game and the Dock: the pointer is over a window of ours and is the arrow. The game keeps the focus.
using System;

namespace MacShell
{
    class Veil : System.Windows.Forms.NativeWindow
    {
        const int Top = 8, NoActivate = 0x08000000, Layered = 0x00080000, Tool = 0x80;
        readonly Action press;
        public Veil(Action press)
        {
            this.press = press; CreateHandle(new System.Windows.Forms.CreateParams { Caption = "MacShellVeil", Style = unchecked((int)0x80000000), ExStyle = NoActivate | Layered | Tool });
            DockNative.SetLayeredWindowAttributes(Handle, 0, 1, 2);      // 1 of 255: with 0 the mouse would go through it
        }
        // The lowest of the topmost windows above the game: everything of ours that is over the game stays over the sheet. Windows puts
        // an ordinary window of a program in the background under the one in front, so for an ordinary game too it is a topmost one.
        public void Show(IntPtr game, RECT r)
        {
            const uint Still = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
            IntPtr over = game; do over = Native.GetWindow(over, 3); while (over != IntPtr.Zero && (over == Handle || !Topmost(over))); // GW_HWNDPREV
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOACTIVATE);
            if (over != IntPtr.Zero) Native.SetWindowPos(Handle, over, 0, 0, 0, 0, Still);
            Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, Still | Native.SWP_NOZORDER | Native.SWP_SHOWWINDOW);
        }
        static bool Topmost(IntPtr h) { return (Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64() & Top) != 0; }
        public void Hide() { Native.ShowWindow(Handle, Native.SW_HIDE); }
        protected override void WndProc(ref System.Windows.Forms.Message m)
        {
            if (m.Msg == 0x20) { PadNative.SetCursor(PadNative.LoadCursor(IntPtr.Zero, 32512)); m.Result = new IntPtr(1); return; } // WM_SETCURSOR: the arrow
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }     // WM_MOUSEACTIVATE: the focus stays where it is
            if (m.Msg == 0x201 || m.Msg == 0x204 || m.Msg == 0x207) { press(); return; }
            base.WndProc(ref m);
        }
    }
}
