using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacShell
{
    partial class StartWindow
    {
        List<AppEntry> shown, usedList, scheduled;
        readonly List<Cell> cells = new List<Cell>();
        List<AppEntry> displayed;
        Cell chosen;
        bool filtered;
        int page, section, revision;
        readonly int[] bookmarks = new int[3];
        int Pages { get { return Math.Max(1, (cells.Count + layout.PerPage - 1) / layout.PerPage); } }
        double Position { get { return stage == null ? layout.Width * page : stage.Position; } }
        int Index(Cell cell) { return cell == null || cell.View != null ? -1 : cells.IndexOf(cell); }

        void SearchMode(bool value)
        {
            filtered = value;
            results.Visibility = answer.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            tabs.Visibility = plane.Visibility = value ? Visibility.Hidden : Visibility.Visible;
            if (stage != null) stage.Catalogue(!value);
        }
        void Browse(int target)
        {
            if (open != null) Shut();
            box.Clear(); box.Focus();
            if (target == section) return;
            bookmarks[section] = page;
            section = target; page = bookmarks[section];
            RefreshGrid(true);
        }
        void Indicate(bool animate)
        {
            double from = pill.X;
            pill.BeginAnimation(TranslateTransform.XProperty, null);
            pill.X = section * highlight.Width;
            if (animate && Motion.Enabled) pill.BeginAnimation(TranslateTransform.XProperty, Motion.Tween(from, pill.X, 155));
            for (int i = 0; i < tab.Length; i++) captions[i].Foreground = i == section ? Theme.Text : Theme.SubText;
        }
        public void Again()
        {
            if (down || pressed != null || menu != null || (title != null && title.IsKeyboardFocused) || (stage != null && stage.Turning)) return;
            var was = chosen;
            if (shown == AppIndex.All)
            {
                Old = false;
                if (section == Pins || section == Frequent) RefreshGrid(false);
                else { revision++; Present(false); }
                foreach (var c in inner) ((Image)c.Art).Source = IconOf(c.App);
            }
            else { Fill(); Used(); }
            if (filtered) Show(box.Text.Trim());
            else if (was != null && open == null)
                Choose(cells.FirstOrDefault(c => was.App == null ? c.Pin == was.Pin : c.App != null && c.App.Id == was.App.Id), false);
        }
        public void Fill()
        {
            Old = false;
            if (shown != AppIndex.All) usedList = null;
            shown = AppIndex.All; known.Clear(); foreach (var a in shown) known[a.Id] = a;
            if (!preview) StartPins.Load(delegate { if (!disposed) Old = true; });
            var was = open;
            if (was != null) Shut();
            RefreshGrid(false);
            if (was != null && StartPins.List != null && StartPins.List.Contains(was) && was.Items.Any(known.ContainsKey)) Folder(was);
        }
        int lastUsed;
        void Used()
        {
            if (!AppIndex.Loaded || scheduled == shown || (usedList != null && unchecked(Environment.TickCount - lastUsed) < 15000)) return;
            lastUsed = Environment.TickCount;
            if (preview) { usedList = shown.Take(9).ToList(); return; }
            var snapshot = scheduled = shown;
            worker.Post(delegate
            {
                List<AppEntry> recent;
                try { recent = StartUsed.Find(snapshot).Take(24).ToList(); }
                catch (Exception e) { Log.Error("launcher frequent", e); recent = new List<AppEntry>(); }
                ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    if (disposed || scheduled != snapshot) return;
                    scheduled = null; if (shown != snapshot || (usedList != null && usedList.SequenceEqual(recent))) return;
                    usedList = recent; if (section == Frequent) Old = true;
                }));
            });
        }
        AppEntry FolderArt(StartPin pin)
        {
            int n = layout.Icon;
            var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            using (var dc = v.RenderOpen())
            {
                dc.DrawRoundedRectangle(Theme.Duo(0x4AFFFFFF, 0x220F365B), null, new Rect(0, 0, n, n), n * .23, n * .23);
                int i = 0;
                foreach (var app in pin.Items.Where(known.ContainsKey).Take(4).Select(id => known[id]))
                {
                    var r = new Rect(Math.Round((i % 2 * .42 + .105) * n), Math.Round((i / 2 * .42 + .105) * n), Math.Round(.37 * n), Math.Round(.37 * n));
                    if (IconOf(app) != null) dc.DrawImage(IconOf(app), r);
                    else dc.DrawRoundedRectangle(Theme.Hover, null, r, .08 * n, .08 * n);
                    i++;
                }
            }
            var pic = new RenderTargetBitmap(n, n, 96, 96, PixelFormats.Pbgra32);
            pic.Render(v); pic.Freeze(); return new AppEntry { Name = pin.Folder, Big = pic };
        }
        string Empty()
        {
            if (!AppIndex.Loaded) return "Загрузка программ…";
            if (section == Frequent) return usedList == null ? "Загрузка…" : "Здесь появятся часто используемые программы";
            if (section == Pins)
            {
                if (StartPins.List == null) return StartPins.Failed ? "Не удалось открыть список закреплений" : "Импорт из меню «Пуск»…";
                return "Нажмите правой кнопкой на программу и выберите «Закрепить»";
            }
            return "Программы не найдены";
        }
        void RefreshGrid(bool animate)
        {
            if (open == null) chosen = null;
            cells.Clear(); Indicate(animate);
            if (section == Pins)
            {
                displayed = new List<AppEntry>();
                if (StartPins.List != null) foreach (var pin in StartPins.List)
                {
                    AppEntry a = null;
                    if (pin.IsFolder ? !pin.Items.Any(known.ContainsKey) : !known.TryGetValue(pin.Id, out a)) continue;
                    cells.Add(new Cell { App = a, Pin = pin, Where = "pin" }); displayed.Add(a ?? FolderArt(pin));
                }
            }
            else
            {
                displayed = section == Frequent ? (usedList ?? new List<AppEntry>()) : shown;
                foreach (var a in displayed) cells.Add(new Cell { App = a, Where = section == Frequent ? "used" : "all" });
            }
            page = Math.Min(page, Pages - 1);
            revision++;
            Present(animate);
        }
        void Present(bool animate)
        {
            if (stage != null)
            {
                try
                {
                    stage.SetItems(displayed, "", AppIndex.Loaded, revision, Empty());
                    stage.Turn(page, false); stage.Draw(page); stage.Dots(Pages, page); stage.Catalogue(!filtered);
                    if (animate) stage.Crossfade();
                }
                catch (Exception e) { WithoutGpu(e); }
            }
            Mark();
        }
        void Mark()
        {
            if (layout == null || displayed == null) return;
            if (stage != null) stage.Select(Index(chosen), dragging || panning ? -1 : Index(pressed));
            else Raster();
        }
        // Software fallback and off-screen previews use the exact same label and icon layout.
        void Raster()
        {
            var art = new DrawingGroup();
            using (var dc = art.Open())
            {
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, layout.Width, layout.Height));
                dc.PushTransform(new TranslateTransform(layout.Grid.X, layout.Grid.Y));
                int at = Index(chosen);
                if (at >= 0 && at / layout.PerPage == page)
                    dc.DrawRoundedRectangle(Theme.Hover, null, layout.CellAt(at % layout.PerPage), unit * 16, unit * 16);
                PadArt.Page(dc, layout, displayed, page, Empty()); dc.Pop();
                dc.PushTransform(new TranslateTransform(0, layout.DotsY - 10 * unit));
                PadArt.Dots(dc, layout, layout.Width, 20 * unit, Pages, page); dc.Pop();
            }
            fallback.Source = new DrawingImage(art);
        }
        void Turn(int target, bool glide = true)
        {
            page = Math.Max(0, Math.Min(Pages - 1, target)); chosen = null;
            if (stage != null) { stage.Draw(page); stage.Turn(page, glide); stage.Dots(Pages, page); }
            Mark();
        }
        void BrowseKeys(KeyEventArgs e, Key key, bool plain)
        {
            if (down || dragging) return;
            if (Keyboard.Modifiers == ModifierKeys.Control && key >= Key.D1 && key <= Key.D3) { e.Handled = true; Browse(key - Key.D1); return; }
            if (key == Key.Apps || (key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift))
            { e.Handled = true; if (chosen != null) Menu(chosen, true); return; }
            if (key == Key.Enter) { e.Handled = true; if (chosen != null) Run(chosen); return; }
            int at = Index(chosen), delta;
            switch (key)
            {
                case Key.Home: e.Handled = true; Turn(0); return;
                case Key.End: e.Handled = true; Turn(Pages - 1); return;
                case Key.PageUp: e.Handled = true; Turn(page - 1); return;
                case Key.PageDown: e.Handled = true; Turn(page + 1); return;
                case Key.Left: delta = -1; break;
                case Key.Right: delta = 1; break;
                case Key.Up: delta = -layout.Cols; break;
                case Key.Down: delta = layout.Cols; break;
                case Key.Tab: delta = plain ? 1 : -1; break;
                default: return;
            }
            e.Handled = true;
            if (cells.Count == 0) return;
            int next = at < 0 ? page * layout.PerPage : Math.Max(0, Math.Min(cells.Count - 1, at + delta));
            if (page != next / layout.PerPage) Turn(next / layout.PerPage);
            Choose(cells[next], true);
        }

        PageWheel wheel;
        Cell pressed, into, beside;
        bool down, panning, dragging, after, first, heldPage;
        int edgeSince, edgeDirection, pressTime;
        Point pressAt, pointer;
        Image ghost;
        double dragFrom;
        readonly Queue<KeyValuePair<int, double>> trail = new Queue<KeyValuePair<int, double>>();
        Point Px(Point p) { return new Point(p.X * unit, p.Y * unit); }
        Cell At(Point p)
        {
            int n = layout.Hit(Px(p), Position, cells.Count);
            return n < 0 ? null : cells[n];
        }
        int Dot(Point p)
        {
            if (stage != null) return stage.DotAt(Px(p), Pages);
            if (Pages < 2 || Math.Abs(p.Y * unit - layout.DotsY) > 11 * unit) return -1;
            for (int i = 0; i < Pages; i++)
                if (Math.Abs(p.X * unit - PadArt.DotX(layout, layout.Width, Pages, i)) <= 9 * unit) return i;
            return -1;
        }
        IntPtr Proc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x020E && IsOpen && !filtered && open == null)
            { handled = true; Wheel((short)(w.ToInt64() >> 16)); }
            return IntPtr.Zero;
        }
        void Wheel(int delta)
        {
            if (down || pressed != null || menu != null) return;
            int go = wheel.Step(delta, Environment.TickCount);
            if (go != 0) Turn(page + go);
        }
        void HookGrid()
        {
            win.PreviewMouseWheel += delegate (object s, MouseWheelEventArgs e)
            {
                if (filtered || open != null || !IsOpen) return;
                e.Handled = true; Wheel(-e.Delta);
            };
            plane.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
            {
                e.Handled = true; if (!IsOpen || down) return;
                var p = e.GetPosition(layer);
                if (filtered) { box.Clear(); return; }
                int dot = Dot(p); if (dot >= 0) { Turn(dot); return; }
                if (!plane.CaptureMouse()) return;
                down = true; box.Focus(); heldPage = stage != null && stage.Hold();
                pressAt = p; pressTime = Environment.TickCount; pressed = At(p); trail.Clear(); dragFrom = Position;
                Choose(pressed, false); Mark();
            };
            plane.MouseMove += delegate (object s, MouseEventArgs e)
            {
                if (layout == null || !IsOpen) return;
                Point p = e.GetPosition(layer);
                if (down) { PanOrDrag(p); return; }
                POINT q; Native.GetCursorPos(out q); if (q.X == rest.X && q.Y == rest.Y) return;
                rest = q;
                if (menu == null && (stage == null || !stage.Turning)) Choose(At(p), false);
            };
            plane.MouseLeave += delegate { if (!down && menu == null && open == null) Choose(null, false); };
            plane.MouseLeftButtonUp += delegate (object s, MouseButtonEventArgs e)
            {
                if (!down) return; e.Handled = true;
                Point p = e.GetPosition(layer); var c = pressed; bool pan = panning, sort = dragging;
                if (sort) Drag(p);
                var hit = At(p);
                int go = pan ? Swipe(p) : 0;
                Release(true);
                if (sort) return;
                if (pan || heldPage) Turn(page + go);
                if (pan) return;
                if (c != null && c == hit) Run(c);
                else if (Full && !heldPage && c == null && hit == null && (p - pressAt).Length < 8) Close(true);
            };
            plane.MouseRightButtonUp += delegate (object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (down) { CancelGesture(); return; }
                var c = At(e.GetPosition(layer)); if (c == null) return;
                Choose(c, false); Menu(c);
            };
            plane.LostMouseCapture += delegate { if (down) CancelGesture(); };
            panel.PreviewMouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
            {
                if (filtered && !field.IsMouseOver && !answer.IsMouseOver && !foot.IsMouseOver) { e.Handled = true; box.Clear(); }
            };
        }
        void PanOrDrag(Point p)
        {
            var d = p - pressAt;
            if (!dragging && !panning && d.Length < 7) return;
            // In the pin section drag the icon itself, and swipe from the space between icons.
            if (!panning && pressed != null && (dragging || section == Pins || Math.Abs(d.Y) > Math.Abs(d.X) ||
                unchecked(Environment.TickCount - pressTime) > 240 || Pages == 1)) { Drag(p); return; }
            if (!panning)
            {
                panning = true; chosen = null; Mark();
                page = Math.Max(0, Math.Min(Pages - 1, (int)Math.Round(dragFrom / layout.Width)));
            }
            double x = dragFrom - d.X * unit, max = (Pages - 1) * (double)layout.Width;
            if (x < 0) x *= .35; else if (x > max) x = max + (x - max) * .35;
            if (stage != null) stage.DragTo(x);
            int tick = Environment.TickCount;
            trail.Enqueue(new KeyValuePair<int, double>(tick, p.X));
            while (trail.Count > 1 && unchecked(tick - trail.Peek().Key) > 100) trail.Dequeue();
        }
        int Swipe(Point p)
        {
            double speed = trail.Count < 2 ? 0 : (p.X - trail.Peek().Value) / Math.Max(1, unchecked(Environment.TickCount - trail.Peek().Key));
            if (Math.Abs(speed) > .4) return speed < 0 ? 1 : -1;
            double dx = p.X - pressAt.X;
            return Math.Abs(dx) > width * .3 ? -Math.Sign(dx) : 0;
        }
        void CancelGesture()
        {
            bool snap = down && (panning || heldPage);
            Release(false);
            if (snap) Turn(page);
        }
        void Drag(Point p)
        {
            pointer = p;
            if (!dragging)
            {
                if ((p - pressAt).Length < 6) return;
                dragging = true;
                var src = pressed.App != null ? IconOf(pressed.App) : displayed[Index(pressed)].Big;
                ghost = Picture(Pic); ghost.Source = src; ghost.Opacity = .85; layer.Children.Add(ghost);
                if (pressed.View != null) pressed.View.Opacity = .35;
                Mark();
            }
            Canvas.SetLeft(ghost, p.X - Pic / 2); Canvas.SetTop(ghost, p.Y - Pic / 2); Aim(p);
        }
        Rect Place(FrameworkElement e)
        {
            return new Rect(e.TranslatePoint(new Point(0, 0), layer), new Size(e.ActualWidth, e.ActualHeight));
        }
        Rect Place(Cell c)
        {
            if (c.View != null) return Place(c.View);
            int i = Index(c); var r = layout.CellAt(i % layout.PerPage);
            return new Rect((r.X + layout.Grid.X + layout.Width * (i / layout.PerPage) - Position) / unit,
                (r.Y + layout.Grid.Y) / unit, r.Width / unit, r.Height / unit);
        }
        void TargetBox(Rect r)
        {
            Canvas.SetLeft(drop, r.X); Canvas.SetTop(drop, r.Y); drop.Width = r.Width; drop.Height = r.Height; drop.Visibility = Visibility.Visible;
        }
        void Aim(Point p)
        {
            into = beside = null; first = false; mark.Visibility = drop.Visibility = Visibility.Collapsed;
            if (p.Y < 0 || p.Y > height || p.X < 0 || p.X > width || StartPins.List == null) return;
            IEnumerable<Cell> options;
            if (open != null) { if (!Place(card).Contains(p)) return; options = inner; }
            else if (section != Pins)
            {
                var target = Place(tab[Pins]);
                if (target.Contains(p) && pressed.App != null && !Pinned(pressed.App.Id)) { first = true; TargetBox(target); }
                return;
            }
            else
            {
                if (p.Y * unit < layout.Grid.Y - 8 * unit || p.Y * unit > layout.DotsY) return;
                options = cells.Skip(page * layout.PerPage).Take(layout.PerPage);
            }
            var near = options.OrderBy(c =>
            {
                var r = Place(c); double dx = p.X - (r.X + r.Width / 2), dy = p.Y - (r.Y + r.Height / 2);
                return dx * dx + 4 * dy * dy;
            }).FirstOrDefault();
            if (near == null || near == pressed) return;
            var b = Place(near);
            if (open == null && pressed.App != null && (near.App == null || near.App.Id != pressed.App.Id) &&
                Math.Abs(p.X - (b.X + b.Width / 2)) < b.Width * .29 && Math.Abs(p.Y - (b.Y + b.Height * .4)) < b.Height * .36)
            { into = near; TargetBox(b); return; }
            beside = near; after = p.X > b.X + b.Width / 2;
            mark.Height = b.Height - 8; Canvas.SetLeft(mark, (after ? b.Right + 2 : b.Left - 2) - 1.5);
            Canvas.SetTop(mark, b.Y + 4); mark.Visibility = Visibility.Visible;
        }
        void Edge()
        {
            if (open != null || section != Pins) return;
            int d = pointer.X < 36 ? -1 : pointer.X > width - 36 ? 1 : 0;
            int now = Environment.TickCount;
            if (d != edgeDirection) { edgeSince = now; edgeDirection = d; }
            if (d != 0 && unchecked(now - edgeSince) > 480)
            { edgeSince = now; Turn(page + d, false); Aim(pointer); }
        }
        void Release(bool commit)
        {
            var c = pressed; bool was = dragging;
            pressed = null; down = dragging = panning = false; edgeDirection = 0;
            if (plane.IsMouseCaptured) plane.ReleaseMouseCapture();
            if (c != null && c.View != null)
            {
                if (c.View.IsMouseCaptured) c.View.ReleaseMouseCapture();
                c.View.Opacity = 1;
            }
            if (c != null) Mark();
            if (!was) return;
            layer.Children.Remove(ghost); ghost = null; mark.Visibility = drop.Visibility = Visibility.Collapsed;
            var i = into; var b = beside; bool f = first; into = beside = null; first = false;
            if (!commit || StartPins.List == null || c == null) return;
            bool outside = open != null && c.Where == "folder" && b == null && !Place(card).Contains(pointer) && new Rect(0, 0, width, height).Contains(pointer);
            if (i == null && b == null && !outside && !f) return;
            Move(c.App != null ? c.App.Id : null, c.Pin, i == null ? null : i.Pin, b == null ? null : b.Pin,
                b == null || b.App == null ? null : b.App.Id, after, outside);
            StartPins.Save(); Fill();
            if (f) { Browse(Pins); Turn(Pages - 1, false); }
        }
    }
}
