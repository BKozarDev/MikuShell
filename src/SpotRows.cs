// Spotlight and Start use the same result list. Keep the visual tree for the current
// search, but never let a press, a file thumbnail or a tooltip migrate to a new result.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MacShell
{
    sealed class SpotRows : StackPanel
    {
        readonly Action<SpotHit, bool> run;
        readonly Action<int> hover;
        POINT rest;

        public SpotRows(Action<SpotHit, bool> run, Action<int> hover)
        {
            this.run = run; this.hover = hover;
        }
        public void Update(List<SpotHit> hits, int selected)
        {
            // Detach first: the same SpotHit can move to another slot when file results arrive.
            foreach (UIElement child in Children) (child as Result)?.Detach();
            Native.GetCursorPos(out rest);
            int slot = 0; string group = null;
            for (int i = 0; i < hits.Count; ++i)
            {
                var h = hits[i];
                if (group != h.Group)
                {
                    var header = slot < Children.Count ? Children[slot] as MacText : null;
                    if (header == null) Children.Insert(slot, SpotWindow.Head(h.Group, slot == 0));
                    else if (header.Text != h.Group) header.Text = h.Group;
                    slot++; group = h.Group;
                }
                if (slot < Children.Count && Children[slot] is MacText) Children.RemoveAt(slot);
                Result row;
                if (slot == Children.Count) { row = new Result(this); Children.Add(row); }
                else row = (Result)Children[slot];
                row.Bind(h, i, i == selected); slot++;
            }
            if (slot < Children.Count) Children.RemoveRange(slot, Children.Count - slot);
        }
        public void ClearResults()
        {
            foreach (UIElement child in Children) (child as Result)?.Detach();
            Children.Clear();
        }
        void Moved(int at)
        {
            POINT p;
            if (!Native.GetCursorPos(out p) || p.X == rest.X && p.Y == rest.Y) return;
            rest = p; hover(at);
        }

        sealed class Result : Border
        {
            readonly SpotRows owner;
            readonly Border place = new Border { Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            readonly MacText name = Label(14), more = Label(Theme.CaptionSize);
            SpotHit item;
            int index;
            bool sum, selected;
            ImageSource icon;
            string glyph;
            Color colour;
            static MacText Label(double size)
            {
                return new MacText { FontFamily = Theme.Font, FontSize = size, VerticalAlignment = VerticalAlignment.Center,
                    TipWhenTrimmed = true, TextTrimming = TextTrimming.CharacterEllipsis };
            }
            public Result(SpotRows owner)
            {
                this.owner = owner;
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MaxWidth = 470 });
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                more.HorizontalAlignment = HorizontalAlignment.Right; more.Margin = new Thickness(16, 1, 0, 0);
                Grid.SetColumn(name, 1); Grid.SetColumn(more, 2);
                grid.Children.Add(place); grid.Children.Add(name); grid.Children.Add(more);
                Child = grid; Height = 38; CornerRadius = new CornerRadius(Theme.ControlRadius); Padding = new Thickness(9, 0, 12, 0);
                Background = Brushes.Transparent; name.Foreground = Theme.Text; more.Foreground = Theme.SubText;
            }
            public void Detach()
            {
                if (IsMouseCaptured) ReleaseMouseCapture();
                if (item == null) return;
                item.Row = item.Place = null; item.Name = item.More = null; item = null;
            }
            public void Bind(SpotHit hit, int at, bool on)
            {
                item = hit; index = at;
                item.Row = this; item.Place = place; item.Name = name; item.More = more;
                bool calculator = hit.Key == "=";
                if (sum != calculator)
                {
                    sum = calculator; Height = sum ? 46 : 38;
                    name.FontSize = sum ? 19 : 14; name.FontWeight = sum ? FontWeights.SemiBold : FontWeights.Normal;
                }
                if (name.Text != item.Title) name.Text = item.Title;
                string detail = item.Detail ?? "";
                if (more.Text != detail) more.Text = detail;
                bool path = item.File != null && detail.Contains(" › … › ");
                bool automatic = !path;
                if (more.TipWhenTrimmed != automatic)
                {
                    more.TipWhenTrimmed = automatic; more.ToolTip = null; more.InvalidateMeasure();
                }
                if (path) more.ToolTip = item.File;
                Picture(); Highlight(on);
            }
            public void Picture()
            {
                if (icon == item.Icon && glyph == item.Glyph && colour == item.Colour) return;
                icon = item.Icon; glyph = item.Glyph; colour = item.Colour;
                if (icon != null && place.Child is Image image) image.Source = icon;
                else place.Child = SpotWindow.Picture(item);
            }
            public void Highlight(bool on)
            {
                if (selected == on) return;
                selected = on;
                Background = on ? (Brush)Theme.Selection : Brushes.Transparent;
                name.Foreground = on ? Theme.OnAccent : (SolidColorBrush)Theme.Text;
                more.Foreground = on ? Theme.OnAccent : (SolidColorBrush)Theme.SubText;
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e); if (item != null) owner.Moved(index);
            }
            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                base.OnMouseLeftButtonDown(e);
                if (item != null && CaptureMouse()) place.Opacity = Theme.PressOpacity;
            }
            protected override void OnLostMouseCapture(MouseEventArgs e)
            {
                base.OnLostMouseCapture(e); place.Opacity = 1;
            }
            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
            {
                base.OnMouseLeftButtonUp(e); if (!IsMouseCaptured) return;
                var hit = item; ReleaseMouseCapture();
                if (hit != null && hit == item && IsVisible && Parent == owner && new Rect(RenderSize).Contains(e.GetPosition(this)))
                    owner.run(hit, (Keyboard.Modifiers & ModifierKeys.Control) != 0);
            }
        }
        public static void Paint(SpotHit item, bool on) { ((Result)item.Row).Highlight(on); }
        public static void Thumbnails(List<SpotHit> files)
        {
            foreach (var item in files)
                if (item.Icon != null && item.Row is Result row) row.Picture();
        }
    }
}
