// Sound and microphone: level, off, and the choice of the device. One block for both, used by the control centre and by the panel of the speaker.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacShell
{
    class SoundBox
    {
        public readonly StackPanel View = new StackPanel();
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher; readonly MenuBarModule.Audio audio; readonly Action<string> leave; readonly Action resized; readonly bool input;
        readonly MenuBarModule.VolumeSlider level; readonly MenuBarModule.FlatButton mute, device; readonly Border face; readonly MacText name, arrow; readonly StackPanel list = new StackPanel { Margin = new Thickness(-4, 7, -4, -4), Visibility = Visibility.Collapsed };
        bool open, stopped; string shown; int asked;

        // leave: closes the panel and opens a page of the Windows settings. resized: the panel wants another height.
        public SoundBox(MenuBarModule.Audio audio, bool input, Action<string> leave, Action resized)
        {
            this.audio = audio; this.input = input; this.leave = leave; this.resized = resized;
            var head = new DockPanel(); var t = MenuBarModule.Label(input ? "Микрофон" : "Звук", 12.5, FontWeights.SemiBold); t.VerticalAlignment = VerticalAlignment.Top; t.Margin = new Thickness(0, 0, 0, 7); DockPanel.SetDock(t, Dock.Left); head.Children.Add(t);
            name = MenuBarModule.Label("", Theme.CaptionSize); name.Foreground = Theme.SubText; name.TextTrimming = TextTrimming.CharacterEllipsis; name.MaxWidth = 210; name.TipWhenTrimmed = true;
            arrow = MenuBarModule.Glyph("\uE70D", 8); arrow.Foreground = Theme.SubText; arrow.Margin = new Thickness(5, 1, 0, 0);
            device = new MenuBarModule.FlatButton(new StackPanel { Orientation = Orientation.Horizontal, Children = { name, arrow } }, new Thickness(6, 1, 6, 1), 5) { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, -2, -6, 5) };
            device.Click += delegate { Open(!open); }; head.Children.Add(device); View.Children.Add(head);
            var line = new DockPanel(); var g = MenuBarModule.Glyph(input ? "\uF781" : "\uE74F", 12); g.HorizontalAlignment = HorizontalAlignment.Center; face = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Child = g };
            mute = new MenuBarModule.FlatButton(face, new Thickness(0), 12) { Margin = new Thickness(8, 0, 0, 0) }; mute.Click += delegate { audio.SetMuted(!audio.Muted); }; DockPanel.SetDock(mute, Dock.Right); line.Children.Add(mute);
            level = new MenuBarModule.VolumeSlider { Height = 22, Glyph = input ? "\uE720" : "\uE995" }; AutomationProperties.SetName(level, input ? "Громкость микрофона" : "Громкость"); level.Changed += audio.SetLevel; line.Children.Add(level);
            View.Children.Add(line); View.Children.Add(list);
        }
        public void Start() { Show(); audio.Changed += Show; audio.Devices += Reload; }
        public void Stop() { stopped = true; audio.Changed -= Show; audio.Devices -= Reload; }
        void Show()
        {
            name.Text = audio.DeviceName; AutomationProperties.SetName(device, (input ? "Микрофон: " : "Устройство вывода: ") + audio.DeviceName + (open ? ", скрыть список" : ", выбрать другое")); level.IsEnabled = mute.IsEnabled = audio.Present; level.Show(audio.Level, audio.Muted);
            face.Background = audio.Muted ? Theme.Accent : Theme.Inactive; ((MacText)face.Child).Foreground = audio.Muted ? Theme.OnAccent : (Brush)Theme.Text; AutomationProperties.SetName(mute, (audio.Muted ? "Включить " : "Выключить ") + (input ? "микрофон" : "звук"));
            if (open && audio.Id != shown) Reload();
        }

        // ---------------------------------------------------------------- the list of devices
        internal void Open(bool on) { open = on; arrow.Text = on ? "\uE70E" : "\uE70D"; if (on) Reload(); else { asked++; list.Visibility = Visibility.Collapsed; resized(); } Show(); }
        void Reload()
        {
            if (!open || stopped) return; int n = ++asked; shown = audio.Id;
            Task.Run(delegate
            {
                List<SoundDevices.Item> l = null; try { l = SoundDevices.List(input); } catch (Exception e) { Log.Error("sound devices", e); }
                ui.BeginInvoke(new Action(delegate { if (!stopped && open && n == asked) Fill(l); }));
            });
        }
        void Fill(List<SoundDevices.Item> l, string failed = null)
        {
            list.Children.Clear();
            if (l == null || l.Count == 0) list.Children.Add(Note(l == null ? "Windows не отдаёт список" : input ? "Микрофонов нет" : "Устройств нет", false));
            else foreach (var d in l) { var i = d; list.Children.Add(Row(d.Name, d.Now, delegate { Choose(l, i); })); if (failed == d.Id) list.Children.Add(Note("Не удалось переключить", true)); }
            list.Children.Add(Row("Параметры звука…", false, delegate { leave("ms-settings:sound"); })); list.Visibility = Visibility.Visible; resized();
        }
        void Choose(List<SoundDevices.Item> l, SoundDevices.Item to)
        {
            if (to.Now) return; int n = ++asked; Fill(l.Select(d => new SoundDevices.Item { Id = d.Id, Name = d.Name, Now = d.Id == to.Id }).ToList());
            Task.Run(delegate
            {
                bool ok = false; try { ok = SoundDevices.Choose(input, to.Id); } catch (Exception e) { Log.Error("sound device", e); }
                ui.BeginInvoke(new Action(delegate { if (!ok && !stopped && open && n == asked) Fill(l, to.Id); })); // else Windows tells Audio, and Show follows
            });
        }
        static MacText Note(string s, bool bad) { var t = MenuBarModule.Label(s, Theme.CaptionSize); t.Foreground = bad ? Theme.ErrorText : (Brush)Theme.SubText; t.Margin = new Thickness(26, 3, 4, 4); return t; }
        static FrameworkElement Row(string text, bool on, Action run)
        {
            var p = new DockPanel(); var tick = MenuBarModule.Glyph(on ? "\uE73E" : "", 10); tick.Width = 18; tick.Foreground = Theme.Text; DockPanel.SetDock(tick, Dock.Left); p.Children.Add(tick);
            var t = MenuBarModule.Label(text, 12.5); t.TextTrimming = TextTrimming.CharacterEllipsis; t.TipWhenTrimmed = true; t.VerticalAlignment = VerticalAlignment.Center; p.Children.Add(t);
            var b = new MenuBarModule.FlatButton(p, new Thickness(4, 0, 6, 0), 5) { Height = 26, HorizontalContentAlignment = HorizontalAlignment.Stretch }; AutomationProperties.SetName(b, text + (on ? ", выбрано" : "")); b.Click += delegate { run(); }; return b;
        }
    }

    // The devices that are plugged in, and which one Windows uses. Choosing has no documented way; IPolicyConfig is what the sound settings use themselves
    // and has been the same since Windows 7. Pool threads only.
    static class SoundDevices
    {
        public class Item { public string Id, Name; public bool Now; }
        public static List<Item> List(bool input)
        {
            var e = (IBarDeviceEnumerator)new BarDeviceEnumerator(); IntPtr p = IntPtr.Zero; IMMDeviceCollection all = null; var found = new List<Item>();
            try
            {
                string now = Default(e, input, 1); Marshal.ThrowExceptionForHR(e.EnumAudioEndpoints(input ? 1 : 0, 1, out p)); all = (IMMDeviceCollection)Marshal.GetObjectForIUnknown(p); uint n; Marshal.ThrowExceptionForHR(all.GetCount(out n)); // 1: plugged in and allowed
                for (uint i = 0; i < n; i++)
                {
                    IBarDevice d; if (all.Item(i, out d) != 0 || d == null) continue;
                    try { string id; if (d.GetId(out id) == 0) found.Add(new Item { Id = id, Name = MenuBarModule.Audio.FriendlyName(d) ?? (input ? "Микрофон" : "Устройство вывода"), Now = id == now }); } finally { Marshal.ReleaseComObject(d); }
                }
            }
            finally { if (p != IntPtr.Zero) Marshal.Release(p); if (all != null) Marshal.ReleaseComObject(all); Marshal.ReleaseComObject(e); }
            return found.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        // For everything; for calls only if they used the same device as the rest until now, otherwise the user has set that apart.
        public static bool Choose(bool input, string id)
        {
            var e = (IBarDeviceEnumerator)new BarDeviceEnumerator(); object o = null;
            try
            {
                bool calls = Default(e, input, 2) == Default(e, input, 1); o = new PolicyConfigClient(); var c = (IPolicyConfig)o;
                foreach (int role in calls ? new[] { 0, 1, 2 } : new[] { 0, 1 }) Marshal.ThrowExceptionForHR(c.SetDefaultEndpoint(id, role)); return Default(e, input, 1) == id;
            }
            finally { if (o != null) Marshal.ReleaseComObject(o); Marshal.ReleaseComObject(e); }
        }
        static string Default(IBarDeviceEnumerator e, bool input, int role)
        {
            IBarDevice d; if (e.GetDefaultAudioEndpoint(input ? 1 : 0, role, out d) != 0 || d == null) return null; try { string id; return d.GetId(out id) == 0 ? id : null; } finally { Marshal.ReleaseComObject(d); }
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection { [PreserveSig] int GetCount(out uint n); [PreserveSig] int Item(uint i, out IBarDevice d); }
        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyConfigClient { }
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            void _GetMixFormat(); void _GetDeviceFormat(); void _ResetDeviceFormat(); void _SetDeviceFormat(); void _GetProcessingPeriod(); void _SetProcessingPeriod(); void _GetShareMode(); void _SetShareMode(); void _GetPropertyValue(); void _SetPropertyValue();
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        }
    }
}
