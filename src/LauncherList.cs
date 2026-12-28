using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MacShell
{
    partial class StartWindow
    {
        // Positions are integral physical pixels, shared by the compositor, pointer and keyboard.
        // The input list has no gaps. Only the drawing list pads the last row of each section.
        sealed class Group
        {
            public int Top, Bottom, First, Count, Total;
            public bool More;
        }
        readonly Group[] groups = { new Group(), new Group(), new Group() };
        readonly List<int> rowTops = new List<int>(), rowFirst = new List<int>();
        readonly List<AppEntry> displayed = new List<AppEntry>();
        static readonly AppEntry Gap = new AppEntry();
        readonly Canvas viewport = new Canvas { ClipToBounds = true }, rail = new Canvas();
        readonly TranslateTransform lift = new TranslateTransform();
        readonly ScrollBar bar = new ScrollBar { Orientation = Orientation.Vertical, Focusable = false, Style = SettingsWindow.ScrollStyle() };
        readonly Canvas software = new Canvas { IsHitTestVisible = false };
        readonly Dictionary<int, Image> rasters = new Dictionary<int, Image>();
        readonly Border hover = new Border { IsHitTestVisible = false, Visibility = Visibility.Hidden, CornerRadius = new CornerRadius(16) };
        readonly Stopwatch scrolling = new Stopwatch();
        bool expandedPins, expandedUsed, updatingBar;
        int scroll, scrollFrom, scrollTo, middleRow, contentHeight, headerHeight;
        int Limit { get { return Math.Max(0, contentHeight - layout.Grid.Height); } }
        int PinRows { get { return layout.Grid.Height >= 4 * layout.CellH + 3 * headerHeight + 2 * layout.SectionGap ? 2 : 1; } }
        int Pixels(double n) { return (int)Math.Round(n * unit); }
        int DrawIndex(Cell c) { return c == null || c.View != null ? -1 : c.Row * layout.Cols + c.Column; }

        void InitCatalogue()
        {
            rail.RenderTransform = lift;
            rail.Children.Add(hover); rail.Children.Add(software);
            viewport.Children.Add(rail); plane.Children.Add(viewport); plane.Children.Add(bar);
            AutomationProperties.SetName(bar, "Прокрутка программ");
            bar.ValueChanged += delegate
            {
                if (updatingBar || layout == null) return;
                Choose(null, false); ScrollTo((int)Math.Round(bar.Value), false);
            };
        }
        void FitCatalogue()
        {
            Fit(viewport, layout.Grid);
            headerHeight = layout.HeadingHeight;
            rail.Width = viewport.Width;
            Canvas.SetLeft(bar, Math.Min(width - 15, (layout.Grid.X + layout.Grid.Width) / unit + (Full ? 10 : 3)));
            Canvas.SetTop(bar, layout.Grid.Y / unit);
            bar.Height = viewport.Height;
            bar.SmallChange = layout.CellH;
            bar.ViewportSize = bar.LargeChange = layout.Grid.Height;
            hover.Background = layout.Light ? Theme.Hover.Light : Theme.Hover.Dark;
        }
        void ResetCatalogue()
        {
            StopScroll(); scroll = scrollTo = 0; wheelFraction = 0;
            if (expandedPins || expandedUsed) { expandedPins = expandedUsed = false; Old = true; }
        }
        static readonly Tone HistoryInk = Theme.Duo(0xFFFFC46A, 0xFF8B4D00), CatalogueInk = Theme.Duo(0xFFC2A9FF, 0xFF6140AD);
        void Heading(int section, string name, bool expanded)
        {
            var g = groups[section];
            var text = layout.Light ? Theme.Text.Light : Theme.Text.Dark;
            var dim = layout.Light ? Theme.SubText.Light : Theme.SubText.Dark;
            double inset = Full ? 6 : 1, height = headerHeight / unit;
            var color = section == Pins ? Theme.AccentText : section == Frequent ? HistoryInk : CatalogueInk;
            var ink = layout.Light ? color.Light : color.Dark;
            var tint = ink.Color;
            var head = new Grid { Margin = new Thickness(Full ? 14 : 11, 0, 5, 0) };
            var band = new Border
            {
                Width = rail.Width - 2 * inset, Height = height - 4, CornerRadius = new CornerRadius(Full ? 13 : 11),
                Background = Theme.Frozen((byte)(layout.Light ? 20 : 26), tint.R, tint.G, tint.B), Child = head
            };
            AutomationProperties.SetName(band, name + " · " + g.Total);
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(new MacText { Text = section == Pins ? "\uE718" : section == Frequent ? "\uE81C" : "\uE80A",
                FontFamily = Theme.Icons, FontSize = Full ? 18 : 16, Foreground = ink, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center });
            line.Children.Add(new MacText { Text = name, FontFamily = Theme.Font, FontSize = Full ? 19 : 16, FontWeight = FontWeights.SemiBold,
                Foreground = text, VerticalAlignment = VerticalAlignment.Center });
            if (g.Total > 0) line.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10), Margin = new Thickness(9, 0, 0, 0), Padding = new Thickness(7, 1, 7, 1),
                Background = Theme.Frozen(27, tint.R, tint.G, tint.B), VerticalAlignment = VerticalAlignment.Center,
                Child = new MacText { Text = g.Total.ToString(), FontFamily = Theme.Font, FontSize = Full ? 14 : 12,
                    FontWeight = FontWeights.SemiBold, Foreground = ink }
            });
            head.Children.Add(line);
            if (g.More)
            {
                string label = expanded ? "Свернуть" : "Показать все";
                var face = new StackPanel { Orientation = Orientation.Horizontal };
                face.Children.Add(new MacText { Text = label, FontFamily = Theme.Font, FontSize = Full ? 13.5 : 12.5, FontWeight = FontWeights.Medium,
                    Foreground = text, VerticalAlignment = VerticalAlignment.Center });
                face.Children.Add(new MacText { Text = expanded ? "\uE70E" : "\uE70D", FontFamily = Theme.Icons, FontSize = 10, Foreground = dim,
                    Margin = new Thickness(7, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center });
                var more = new MenuBarModule.FlatButton(face, new Thickness(11, 0, 11, 0), 12)
                {
                    Height = Full ? 29 : 25, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                    NormalBrush = layout.Light ? Theme.Frozen(17, 0, 0, 0) : Theme.Frozen(23, 255, 255, 255),
                    HoverBrush = layout.Light ? Theme.Pressed.Light : Theme.Pressed.Dark
                };
                AutomationProperties.SetName(more, label + " · " + name);
                more.Click += delegate { ToggleGroup(section); };
                head.Children.Add(more);
            }
            Canvas.SetLeft(band, inset); Canvas.SetTop(band, g.Top / unit + 2); rail.Children.Add(band);
            if (g.Count != 0) return;
            var empty = new MacText { Text = Empty(section), FontFamily = Theme.Font, FontSize = Full ? 14 : 13,
                Foreground = dim, Width = band.Width - 24, Height = 29 };
            Canvas.SetLeft(empty, inset + 12); Canvas.SetTop(empty, (g.Top + headerHeight) / unit + 2); rail.Children.Add(empty);
        }
        void AddGroup(int section, string name, List<Cell> entries, int rows, bool expanded)
        {
            var g = groups[section];
            if (section != Pins) contentHeight += layout.SectionGap;
            g.Top = contentHeight; g.First = cells.Count; g.Total = entries.Count;
            g.More = rows > 0 && g.Total > rows * layout.Cols;
            g.Count = g.More && !expanded ? rows * layout.Cols : g.Total;
            Heading(section, name, expanded);
            contentHeight += headerHeight;
            if (g.Count == 0) contentHeight += Pixels(34);
            for (int i = 0; i < g.Count; i++)
            {
                int column = i % layout.Cols;
                if (column == 0)
                {
                    rowFirst.Add(cells.Count); rowTops.Add(contentHeight);
                    contentHeight += layout.CellH;
                }
                var c = entries[i];
                c.Index = cells.Count; c.Row = rowTops.Count - 1; c.Column = column;
                cells.Add(c); displayed.Add(c.App ?? FolderArt(c.Pin));
            }
            while (displayed.Count % layout.Cols != 0) displayed.Add(Gap);
            g.Bottom = contentHeight;
        }
        // Preserve the visible item if imports, icon updates or the "frequent" worker
        // finish while the user is reading a different part of the list.
        sealed class Bookmark { public Cell Item; public double Fraction; }
        Bookmark Anchor()
        {
            if (scroll == 0 || rowTops.Count == 0) return null;
            int row = FirstRow(scroll);
            return new Bookmark { Item = cells[rowFirst[row]], Fraction = (scroll - rowTops[row]) / (double)layout.CellH };
        }
        Cell Equivalent(Cell old)
        {
            if (old == null || old.View != null) return null;
            return cells.FirstOrDefault(c => c.Where == old.Where && (old.App == null ? old.Pin == c.Pin : c.App != null && old.App.Id == c.App.Id));
        }
        void Restore(Bookmark mark)
        {
            var c = mark != null ? Equivalent(mark.Item) : null;
            if (c != null) ScrollTo(rowTops[c.Row] + (int)Math.Round(mark.Fraction * layout.CellH), false);
        }
        void ToggleGroup(int section)
        {
            if (down || dragging || !groups[section].More) return;
            StopScroll(); box.Focus();
            if (section == Pins) expandedPins = !expandedPins; else expandedUsed = !expandedUsed;
            int y = Math.Min(scroll, groups[section].Top);
            RefreshGrid(false); ScrollTo(y, false);
        }
        void RevealPin(string id)
        {
            if (groups[Pins].More && !expandedPins) { expandedPins = true; RefreshGrid(false); }
            var c = cells.FirstOrDefault(x => x.Where == "pin" && x.App != null && x.App.Id == id);
            if (c != null) FocusCell(c);
        }
        void RefreshGrid(bool preserve)
        {
            var anchor = preserve ? Anchor() : null;
            var old = chosen;
            StopScroll();
            if (open == null) chosen = null;
            cells.Clear(); displayed.Clear(); rowTops.Clear(); rowFirst.Clear(); contentHeight = 0;
            if (rail.Children.Count > 2) rail.Children.RemoveRange(2, rail.Children.Count - 2);
            var pins = new List<Cell>();
            visiblePins = StartPins.List; visibleUsed = usedList;
            if (visiblePins != null) foreach (var pin in visiblePins)
            {
                AppEntry app = null;
                if (pin.IsFolder ? !pin.Items.Any(known.ContainsKey) : !known.TryGetValue(pin.Id, out app)) continue;
                pins.Add(new Cell { App = app, Pin = pin, Where = "pin" });
            }
            AddGroup(Pins, "Закреплённые", pins, PinRows, expandedPins);
            AddGroup(Frequent, "Частые", usedList == null ? new List<Cell>() :
                usedList.Select(a => new Cell { App = a, Where = "used" }).ToList(), 1, expandedUsed);
            AddGroup(All, "Все программы", shown.Select(a => new Cell { App = a, Where = "all" }).ToList(), 0, true);
            rail.Height = contentHeight / unit;
            updatingBar = true; bar.Maximum = Limit; bar.Visibility = Limit > 0 ? Visibility.Visible : Visibility.Hidden; updatingBar = false;
            if (preserve && open == null) chosen = Equivalent(old);
            if (anchor != null)
            {
                var c = Equivalent(anchor.Item);
                if (c != null) scroll = rowTops[c.Row] + (int)Math.Round(anchor.Fraction * layout.CellH);
            }
            Repaint();
        }
        void RefreshIcons()
        {
            // AppIndex updates icons in batches. The tiles reference the entries directly,
            // except for the folders, which contain composites of their children's icons.
            for (int i = 0; i < groups[Pins].Count; i++)
            {
                var c = cells[i];
                if (c.App == null) displayed[DrawIndex(c)] = FolderArt(c.Pin);
            }
            Repaint();
        }
        void Repaint()
        {
            revision++;
            software.Children.Clear(); rasters.Clear();
            Present();
        }
        void Present()
        {
            if (stage != null)
            {
                try
                {
                    stage.SetItems(displayed, "", AppIndex.Loaded, revision, rowTops: rowTops);
                    stage.Catalogue(!filtered);
                }
                catch (Exception e) { WithoutGpu(e); }
            }
            ScrollTo(scroll, false);
            Mark();
        }
        void Mark()
        {
            if (layout == null) return;
            if (stage != null)
            {
                try { stage.Select(DrawIndex(chosen), dragging || panning ? -1 : DrawIndex(pressed)); return; }
                catch (Exception e) { WithoutGpu(e); PositionRows(scroll); }
            }
            hover.Visibility = DrawIndex(chosen) < 0 ? Visibility.Hidden : Visibility.Visible;
            if (hover.Visibility != Visibility.Visible) return;
            Rect r = layout.CellAt(chosen.Column);
            Canvas.SetLeft(hover, r.X / unit); Canvas.SetTop(hover, (rowTops[chosen.Row] + r.Y) / unit);
            hover.Width = r.Width / unit; hover.Height = r.Height / unit;
        }
        // Keep just the visible rows and a small margin in the software fallback.
        void Raster(int first, int last)
        {
            first = Math.Max(0, first - 1); last = Math.Min(last + 1, rowTops.Count - 1);
            foreach (var i in rasters.Keys.Where(i => i < first || i > last).ToArray())
            { software.Children.Remove(rasters[i]); rasters.Remove(i); }
            for (int i = first; i <= last; i++)
            {
                if (rasters.ContainsKey(i)) continue;
                var art = new DrawingGroup();
                using (var dc = art.Open())
                {
                    dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, layout.Grid.Width, layout.CellH));
                    PadArt.Page(dc, layout, displayed, i, "");
                }
                var image = new Image { Source = new DrawingImage(art), Stretch = Stretch.Fill, Width = rail.Width, Height = layout.CellH / unit };
                Canvas.SetTop(image, rowTops[i] / unit); software.Children.Add(image); rasters.Add(i, image);
            }
        }
        int FirstRow(int y)
        {
            if (rowTops.Count == 0) return 0;
            int i = rowTops.BinarySearch(y - layout.CellH + 1);
            return Math.Min(rowTops.Count - 1, i < 0 ? ~i : i);
        }
        void PositionRows(int y)
        {
            scroll = y; lift.Y = -y / unit;
            updatingBar = true; bar.Value = y; updatingBar = false;
            int first = FirstRow(y), last = first - 1;
            while (last + 1 < rowTops.Count && rowTops[last + 1] < y + layout.Grid.Height) last++;
            middleRow = (first + last) / 2;
            if (stage != null)
            {
                try { stage.ScrollRows(y, first, last); return; }
                catch (Exception e) { WithoutGpu(e); }
            }
            Raster(first, last);
        }
        void StopScroll()
        {
            if (scrolling.IsRunning) { scrolling.Stop(); CompositionTarget.Rendering -= ScrollFrame; }
            scrollTo = scroll;
        }
        void ScrollTo(int y, bool animate = true)
        {
            StopScroll();
            scrollTo = Math.Min(Limit, Math.Max(0, y));
            if (!animate || !Motion.Enabled || !IsOpen || scroll == scrollTo || Math.Abs(scrollTo - scroll) > layout.Grid.Height)
            { PositionRows(scrollTo); return; }
            scrollFrom = scroll; scrolling.Restart(); CompositionTarget.Rendering += ScrollFrame;
        }
        void ScrollFrame(object sender, EventArgs e)
        {
            double t = Math.Min(1, scrolling.Elapsed.TotalMilliseconds / 155);
            int y = scrollFrom + (int)Math.Round((scrollTo - scrollFrom) * Theme.EaseOut(t));
            if (y != scroll) PositionRows(y);
            if (t >= 1) StopScroll();
        }
        void FocusCell(Cell cell)
        {
            int top = rowTops[cell.Row], bottom = top + layout.CellH;
            int y = top < scrollTo ? top : bottom > scrollTo + layout.Grid.Height ? bottom - layout.Grid.Height : scrollTo;
            if (top <= headerHeight) y = 0;
            if (y != scrollTo) ScrollTo(y);
            Choose(cell, true);
        }
    }
}
