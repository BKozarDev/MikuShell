using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using static MacShell.MenuBarModule;

namespace MacShell
{
    internal static class PowerView
    {
        static readonly Tone charged = Theme.Duo(0xFF66E892, 0xFF147338);
        static readonly Tone low = Theme.Duo(0xFFFFCB67, 0xFF924D00);
        static readonly Tone line = Theme.Duo(0xFF68DA91, 0xFF21824A);
        static Tone Ink(Peripheral p)
        {
            return p.Level < 0 ? Theme.SubText : p.Charging ? charged : p.Level <= 10 ? Theme.ErrorText : p.Level <= 20 ? low : Theme.Text;
        }

        internal static FrameworkElement Icon(string kind, double size)
        {
            string path;
            switch (kind)
            {
                case "headphones":
                    path = "M1.6,10.6 V7.6 a6.4,6.4 0 0 1 12.8,0 V10.6 M1.6,9 Q1.6,8.2 2.6,8.2 H4 Q5,8.2 5,9.2 V13 Q5,14 4,14 H3 Q1.6,14 1.6,12.5 Z M14.4,9 Q14.4,8.2 13.4,8.2 H12 Q11,8.2 11,9.2 V13 Q11,14 12,14 H13 Q14.4,14 14.4,12.5 Z"; break;
                case "mouse":
                    path = "M3,6 A5,5 0 0 1 13,6 V10 A5,5 0 0 1 3,10 Z M8,3.5 V6"; break;
                case "gamepad":
                    path = "M5,4 H11 C13,4 13.8,5 14.3,7 L15.1,11.3 C15.5,13.6 13.6,14 12.5,12.8 L10.5,10.5 H5.5 L3.5,12.8 C2.4,14 .5,13.6 .9,11.3 L1.7,7 C2.2,5 3,4 5,4 Z M4,7.3 H6.5 M5.25,6 V8.5 M10,7.9 H10.1 M12,6.5 H12.1"; break;
                case "keyboard":
                    path = "M2,3.5 H14 Q15,3.5 15,4.5 V11.5 Q15,12.5 14,12.5 H2 Q1,12.5 1,11.5 V4.5 Q1,3.5 2,3.5 Z M3.5,6 H3.6 M6.5,6 H6.6 M9.5,6 H9.6 M12.5,6 H12.6 M5,9.6 H11"; break;
                default:
                    path = "M3.5,4 L12,11.5 7.5,15 V1 L12,4.5 3.5,12"; break;
            }
            var shape = new Path { Data = Geometry.Parse(path), Width = 16, Height = 16, StrokeThickness = 1.5, Stroke = Theme.Text,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            return new Viewbox { Child = shape, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        }

        static FrameworkElement Value(Peripheral p, bool compact)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (p.Charging && p.Level >= 0)
                row.Children.Add(new Path { Data = Geometry.Parse("M5.4,0 L0,7 H3 L2,12 L8,5 H4.8 Z"), Width = 8, Height = 12,
                    VerticalAlignment = VerticalAlignment.Center, Fill = charged, Margin = new Thickness(0, 0, 2, 0) });
            var text = Label(p.Level < 0 ? compact ? "—" : "Нет данных" : p.Level + "%", compact ? 12 : 13, FontWeights.SemiBold);
            text.Foreground = Ink(p); row.Children.Add(text);
            return row;
        }

        internal static void Fill(StackPanel strip, Peripheral[] devices, int limit)
        {
            strip.Children.Clear();
            foreach (var p in devices.Take(limit))
            {
                var icon = Icon(p.Kind, 16);
                icon.Margin = new Thickness(strip.Children.Count == 0 ? 0 : 11, 0, 4, 0);
                strip.Children.Add(icon); strip.Children.Add(Value(p, true));
            }
            if (devices.Length > limit)
            {
                var more = Label("+" + (devices.Length - limit), 12, FontWeights.SemiBold);
                more.Margin = new Thickness(8, 0, 0, 0); strip.Children.Add(more);
            }
        }

        internal static FrameworkElement Panel(Peripheral[] devices, double height)
        {
            var list = new StackPanel { Margin = new Thickness(15, 11, 15, 10) };
            list.Children.Add(Label("Заряд устройств", 14, FontWeights.SemiBold));
            foreach (var p in devices)
            {
                var row = new DockPanel { Margin = new Thickness(0, 12, 0, 5) };
                AutomationProperties.SetName(row, p.Name + ", " + p.Status);
                var art = Icon(p.Kind, 21); art.Margin = new Thickness(0, 0, 11, 0); row.Children.Add(art);
                var value = Value(p, false); DockPanel.SetDock(value, Dock.Right); value.Margin = new Thickness(12, 0, 0, 0); row.Children.Add(value);
                var caption = Label(p.Name);
                caption.TextTrimming = TextTrimming.CharacterEllipsis; caption.TipWhenTrimmed = true;
                row.Children.Add(caption); list.Children.Add(row);
                if (p.Level < 0) continue;
                var meter = new Grid { Height = 4, Margin = new Thickness(32, 1, 0, 2) };
                meter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(p.Level, GridUnitType.Star) });
                meter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - p.Level, GridUnitType.Star) });
                var track = new Border { Background = Theme.Inactive, CornerRadius = new CornerRadius(2) };
                Grid.SetColumnSpan(track, 2); meter.Children.Add(track);
                meter.Children.Add(new Border { Background = p.Charging || p.Level > 20 ? line : Ink(p), CornerRadius = new CornerRadius(2) });
                list.Children.Add(meter);
            }
            return new ScrollViewer { Width = 300, MaxHeight = Math.Max(120, height), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = list };
        }
    }
}
