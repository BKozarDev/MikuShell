// Drive only the capture UI belonging to Microsoft's Snipping Tool package.
// It owns the countdown, indicator, recording, clipboard, editor and save location.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

namespace MacShell
{
    internal sealed class SnippingTool
    {
        const string Package = "Microsoft.ScreenSketch_8wekyb3d8bbwe";
        const string Manual = "Проверьте область захвата в «Ножницах».";
        IntPtr indicator;
        uint recordingPid;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int GetPackageFamilyName(IntPtr process, ref uint size, StringBuilder name);
        static bool MicrosoftTool(uint pid)
        {
            IntPtr p = Native.OpenProcess(0x1000, false, pid);
            if (p == IntPtr.Zero) return false;
            try
            {
                uint n = 128;
                var name = new StringBuilder((int)n);
                return GetPackageFamilyName(p, ref n, name) == 0 && name.ToString() == Package;
            }
            finally { Native.CloseHandle(p); }
        }
        static uint Owner(IntPtr h) { uint id; Native.GetWindowThreadProcessId(h, out id); return id; }
        static IEnumerable<IntPtr> Windows(string kind, uint pid = 0)
        {
            var h = IntPtr.Zero;
            while ((h = Native.FindWindowEx(IntPtr.Zero, h, kind, null)) != IntPtr.Zero)
                if (Native.IsWindowVisible(h) && (pid != 0 ? Owner(h) == pid : MicrosoftTool(Owner(h)))) yield return h;
        }
        static bool Same(RECT b, IntPtr h)
        {
            RECT r;
            return Native.GetWindowRect(h, out r) && b.Left == r.Left && b.Top == r.Top && b.Right == r.Right && b.Bottom == r.Bottom;
        }
        static bool Same(RECT b, AutomationElement e)
        {
            if (e == null) return false;
            var r = e.Current.BoundingRectangle;
            return Math.Abs(b.Left - r.Left) < 0.5 && Math.Abs(b.Top - r.Top) < 0.5 &&
                   Math.Abs(b.Right - r.Right) < 0.5 && Math.Abs(b.Bottom - r.Bottom) < 0.5;
        }

        static AutomationElement Find(AutomationElement root, string id)
        {
            return root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
        }
        static bool Invoke(AutomationElement e)
        {
            object pattern;
            if (e == null || !e.Current.IsEnabled || !e.TryGetCurrentPattern(InvokePattern.Pattern, out pattern)) return false;
            ((InvokePattern)pattern).Invoke(); return true;
        }
        static bool Wait(int ms, Func<bool> predicate)
        {
            var watch = Stopwatch.StartNew();
            do
            {
                if (predicate()) return true;
                Thread.Sleep(15);
            } while (watch.ElapsedMilliseconds < ms);
            return false;
        }
        static bool Released()
        {
            foreach (int k in new[] { 1, 2, 4, 0x10, 0x11, 0x12, 0x5B, 0x5C, 'Z', 'X' })
                if ((MenuBarModule.Win.GetAsyncKeyState(k) & 0x8000) != 0) return false;
            return true;
        }

        string Stop(IntPtr active)
        {
            // An unrelated recording opened by hand is not ours to stop.
            if (indicator != active || recordingPid != Owner(active)) return "Запись уже идёт. Используйте панель «Ножниц».";
            foreach (var h in Windows("XamlWindow", recordingPid))
            {
                var root = AutomationElement.FromHandle(h);
                if (Find(root, "PauseResumeButton") == null || !Native.IsWindowVisible(active)) continue;
                if (Invoke(Find(root, "StopButton"))) { indicator = IntPtr.Zero; recordingPid = 0; return null; }
            }
            return "Остановите запись на панели «Ножниц».";
        }

        // A full-monitor rectangle needs the resize handles for its last pixel.
        // Keep the original UIA provider: once the selection is made the button
        // leaves the visual tree, but the same provider still controls the next snip.
        internal static bool WithMarkup(Func<ToggleState> read, Action toggle, Func<bool> select)
        {
            var state = read();
            if (state == ToggleState.On) return select();
            if (state != ToggleState.Off) return false;
            bool selected, restored = false;
            try
            {
                toggle();
                selected = Wait(650, () => read() == ToggleState.On) && select();
            }
            finally
            {
                // Restore before CaptureButton dismisses the overlay, including on cancellation.
                if (read() == ToggleState.On) toggle();
                restored = Wait(650, () => read() == ToggleState.Off);
            }
            return selected && restored;
        }

        internal string Execute(bool video, MonitorInfo monitor, IntPtr previous, Func<bool> cancelled)
        {
            if (!Wait(1800, Released) || cancelled()) return null;
            var active = Windows("RecordingAreaIndicatorWindow").FirstOrDefault();
            if (active != IntPtr.Zero) return video ? Stop(active) : "В «Ножницах» уже идёт запись.";
            if (Windows("SnipOverlayRootWindow").Any()) return "Панель «Ножниц» уже открыта.";
            if (Native.GetForegroundWindow() != previous || !Released() || cancelled()) return null;

            // The built-in shortcuts respect the current save and notification preferences.
            Native.KeyCombo(0x5B, 0x10, (byte)(video ? 'R' : 'S'));
            IntPtr handle = IntPtr.Zero;
            uint pid = 0;
            var bounds = monitor.Bounds;
            bool ready = Wait(3200, delegate
            {
                if (cancelled()) return true;
                var front = Native.GetForegroundWindow();
                if (front == IntPtr.Zero || front == previous || Native.Class(front) != "XamlWindow") return false;
                pid = Owner(front);
                if (!MicrosoftTool(pid) || !Windows("SnipOverlayRootWindow", pid).Any()) return false;
                handle = Windows("XamlWindow", pid).FirstOrDefault(h => Same(bounds, h));
                return handle != IntPtr.Zero;
            });
            if (!ready) return "Не открылись «Ножницы». Проверьте их в Windows.";
            if (cancelled()) return null;

            var root = AutomationElement.FromHandle(handle);
            string areaId = video ? "RecordingSelectionRect" : "SelectionRectangle";
            Func<bool> valid = () => !cancelled() && Native.IsWindowVisible(handle) && Owner(handle) == pid
                && Owner(Native.GetForegroundWindow()) == pid && Same(bounds, handle);
            if (!Wait(900, () => !valid() || Find(root, areaId) != null)) return "Выберите прямоугольник в «Ножницах».";
            if (!valid()) return null;
            AutomationElement corner = null;
            Func<bool> select = () => valid() && Drag(handle, bounds) &&
                Wait(1100, () => !valid() || (corner = Find(root, "BottomRightHandle")) != null) && corner != null;
            if (!video)
            {
                var markup = Find(root, "LiveAnnotationModeToggleButton");
                if (markup == null)
                    foreach (var h in Windows("XamlWindow", pid))
                    {
                        markup = Find(AutomationElement.FromHandle(h), "LiveAnnotationModeToggleButton");
                        if (markup != null) break;
                    }
                object toggle;
                if (markup == null || !markup.TryGetCurrentPattern(TogglePattern.Pattern, out toggle))
                    return "В «Ножницах» недоступна быстрая разметка.";
                var button = (TogglePattern)toggle;
                if (!valid()) return null;
                if (!WithMarkup(() => button.Current.ToggleState, button.Toggle, select)) return valid() ? Manual : null;
            }
            else if (!select()) return valid() ? Manual : null;
            if (!valid()) return null;
            // The last addressable pixel is (width - 1, height - 1), whereas the
            // rectangle uses exclusive right and bottom coordinates. Extend with the
            // accessible resize handle, clamped by Snipping Tool to this monitor.
            corner.SetFocus();
            Func<bool> focus = delegate
            {
                var at = AutomationElement.FocusedElement;
                return at != null && at.Current.ProcessId == pid && at.Current.AutomationId == "BottomRightHandle";
            };
            if (!Wait(350, focus) || !valid() || !Released()) return Manual;
            Native.KeyCombo(0x27);
            if (!focus() || !valid() || !Released()) return Manual;
            Native.KeyCombo(0x28);
            string canvas = video ? areaId : "OverlayFrame";
            if (!Wait(700, () => !valid() || Same(bounds, Find(root, canvas)))) return Manual;
            if (!valid()) return null;

            if (!video)
            {
                var capture = Find(root, "CaptureButton");
                return valid() && Same(bounds, Find(root, canvas)) && Invoke(capture) ? null : Manual;
            }
            if (!SetSound(root, "MicrophoneToggleButton", false, valid) || !SetSound(root, "SystemAudioToggleButton", true, valid))
                return "Проверьте системный звук и микрофон в «Ножницах».";
            var start = Find(root, "StartButton");
            if (!valid() || !Same(bounds, Find(root, areaId)) || !Released() || !Invoke(start)) return Manual;
            recordingPid = pid;
            indicator = IntPtr.Zero;
            Wait(1700, () => (indicator = Windows("RecordingAreaIndicatorWindow", pid).FirstOrDefault(h => Same(bounds, h))) != IntPtr.Zero);
            return indicator == IntPtr.Zero ? "Для остановки используйте панель «Ножниц»." : null;
        }

        internal static bool? SoundOn(string description)
        {
            // Current WinUI exposes Invoke, not Toggle, on both sound buttons.
            // Read the current state before the dot, not the opposite action after it.
            string state = (description ?? "").Split('.', '。')[0].Trim().ToLowerInvariant().Replace('ё', 'е');
            if (state.Contains("unmuted") || state.Contains("не отключен") || state.Contains("включен") ||
                state.StartsWith("mute ") || state.StartsWith("выключить ") || state.StartsWith("отключить ")) return true;
            if (state.Contains("muted") || state.Contains("отключен") || state.Contains("выключен") ||
                state.StartsWith("unmute ") || state.StartsWith("включить ")) return false;
            return null;
        }

        static bool SetSound(AutomationElement root, string id, bool want, Func<bool> valid)
        {
            var button = Find(root, id);
            if (button == null) return false;
            Func<bool?> read = delegate
            {
                object value;
                if (button.TryGetCurrentPattern(TogglePattern.Pattern, out value))
                {
                    var toggle = ((TogglePattern)value).Current.ToggleState;
                    return toggle == ToggleState.Indeterminate ? (bool?)null : toggle == ToggleState.On;
                }
                return SoundOn(button.Current.Name);
            };
            var state = read();
            if (state == want) return true;
            return state.HasValue && valid() && Invoke(button) && Wait(650, () => read() == want);
        }

        [StructLayout(LayoutKind.Explicit, Size = 40)]
        struct Mouse
        {
            [FieldOffset(8)] public int X;
            [FieldOffset(12)] public int Y;
            [FieldOffset(20)] public uint Flags;
        }

        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] static extern uint SendInput(uint count, Mouse[] entries, int size);
        internal static int Absolute(int point, int first, int total)
        {
            return (int)((2L * (point - first) + 1) * 32768 / total);
        }
        static bool Drag(IntPtr handle, RECT b)
        {
            POINT original;
            var a = new POINT { X = b.Left, Y = b.Top };
            var z = new POINT { X = b.Right - 1, Y = b.Bottom - 1 };
            if (!Native.GetCursorPos(out original) || Native.GetAncestor(DockNative.WindowFromPoint(a), 2) != handle ||
                Native.GetAncestor(DockNative.WindowFromPoint(z), 2) != handle || !Released()) return false;
            int x = GetSystemMetrics(76), y = GetSystemMetrics(77), w = GetSystemMetrics(78), h = GetSystemMetrics(79);
            if (w <= 0 || h <= 0 || w > 65536 || h > 65536) return false;
            Func<int, int, Mouse> move = (px, py) => new Mouse
            {
                X = Absolute(px, x, w), Y = Absolute(py, y, h), Flags = 0xC001 // absolute, virtual desktop, move
            };
            // One atomic batch, including restoration of the original pointer position.
            var batch = new[] { move(a.X, a.Y), new Mouse { Flags = 2 }, move(a.X + b.Width / 2, a.Y + b.Height / 2),
                move(z.X, z.Y), new Mouse { Flags = 4 }, move(original.X, original.Y) };
            uint sent = SendInput((uint)batch.Length, batch, 40);
            if (sent >= 2 && sent < 5) SendInput(1, new[] { new Mouse { Flags = 4 } }, 40);
            return sent == batch.Length;
        }
    }
}
