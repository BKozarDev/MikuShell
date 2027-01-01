using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using ButtonFace = MacShell.MenuBarModule.FlatButton;
using static MacShell.MenuBarModule;

namespace MacShell
{
    sealed partial class ShelfBrowser
    {
        void SaveAndRender(bool top = false) { Save(); Dismiss(); Toolbar(); Filter(top); }
        void Star(ShelfEntry item)
        {
            var info = Prefs.Change(item.Id); info.Star = !info.Star;
            SaveAndRender(!walls && !hidden && info.Star);
        }
        void ToggleHidden(ShelfEntry item)
        {
            Prefs.Change(item.Id).Hidden = !hidden;
            SaveAndRender(); FindPosters();
        }
        void Dismiss()
        {
            bool was = Editing;
            modal.Visibility = Visibility.Collapsed; modal.Child = null; page.IsEnabled = true;
            if (active && was) search.Focus();
        }
        StackPanel Sheet(string title)
        {
            var panel = new StackPanel();
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var close = Tool("\uE711", "Закрыть", Dismiss);
            close.NormalBrush = Brushes.Transparent; close.Width = close.Height = 30;
            DockPanel.SetDock(close, Dock.Right); header.Children.Add(close);
            header.Children.Add(Line(title, 17, true)); panel.Children.Add(header);
            var body = new ScrollViewer { Content = panel, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(234, ActualHeight - 74) };
            body.Resources[typeof(ScrollBar)] = SettingsWindow.ScrollStyle();
            var border = new Border { Padding = new Thickness(18), Background = Theme.Solid, BorderBrush = Theme.Stroke,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(17), Width = Math.Min(418, Math.Max(300, ActualWidth - 34)),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Child = body };
            modal.Child = border; modal.Visibility = Visibility.Visible; page.IsEnabled = false;
            KeyboardNavigation.SetTabNavigation(panel, KeyboardNavigationMode.Cycle);
            close.Focus(); Motion.Card.Play(border); return panel;
        }
        static ButtonFace Row(string title, Action action)
        {
            var button = Control(Line(title, 13, true), title, action);
            button.NormalBrush = Theme.Card; button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Margin = new Thickness(0, 4, 0, 0); button.Height = 37; return button;
        }
        void Options()
        {
            if (hidden) { hidden = false; Toolbar(); Filter(true); return; }
            var panel = Sheet(walls ? "Обои" : "Библиотека");
            int total = Catalog.Items.Count(x => Prefs.Get(x.Id).Hidden);
            panel.Children.Add(Row("Скрытые карточки  ·  " + total, delegate { hidden = true; Dismiss(); Toolbar(); Filter(true); }));
            panel.Children.Add(Row("Обновить список", delegate { Dismiss(); Refresh(); }));
            if (!walls) panel.Children.Add(Row("Игры и папки, добавленные вручную", AddOptions));
        }
        void AccountOptions()
        {
            var panel = Sheet("Чьи обои показывать");
            bool all = Catalog.Accounts.All(x => x.Key != Prefs.Account);
            Action<string, string, bool> add = (id, name, chosen) =>
            {
                int count = Catalog.Items.Count(x => !Prefs.Get(x.Id).Hidden && Catalog.Of(x, id));
                var row = Row(name + "  ·  " + count, delegate { hidden = false; Prefs.Account = id; SaveAndRender(true); });
                if (chosen)
                {
                    var mark = Glyph("\uE73E", 13); mark.Foreground = Theme.Accent; mark.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(mark, Dock.Right);
                    var text = (UIElement)row.Content; row.Content = null; row.Content = new DockPanel { Children = { mark, text } };
                    AutomationProperties.SetItemStatus(row, "Выбрано");
                }
                panel.Children.Add(row);
            };
            add(null, "Все аккаунты", all);
            foreach (var one in Catalog.Accounts) add(one.Key, one.Value + (one.Key == Catalog.Current ? " (текущий)" : ""), one.Key == Prefs.Account);
            var info = Label("Steam хранит обои всех аккаунтов этого компьютера вместе. Встроенные и свои обои показываются с текущим.", 12);
            info.TextWrapping = TextWrapping.Wrap; info.Foreground = Theme.SubText; info.Margin = new Thickness(1, 12, 0, 0); panel.Children.Add(info);
        }
        void AddOptions()
        {
            var panel = Sheet("Добавить в библиотеку");
            panel.Children.Add(Row("Выбрать игру или ярлык…", PickGame));
            panel.Children.Add(Row("Следить за папкой с играми…", PickFolder));
            var info = Label("Перетащите EXE или ярлык в библиотеку. Для автоматического добавления выберите папку только с играми. Удаление из списка не затрагивает файлы.", 12);
            info.TextWrapping = TextWrapping.Wrap; info.Foreground = Theme.SubText; info.Margin = new Thickness(1, 12, 0, 8);
            panel.Children.Add(info);
            foreach (var path in Prefs.Folders.Concat(Prefs.Games).Where(p => !string.IsNullOrWhiteSpace(p)))
            {
                var row = new DockPanel { Height = 35 };
                var remove = Tool("\uE738", "Убрать из списка", delegate
                {
                    Prefs.Folders.Remove(path); Prefs.Games.Remove(path); Save(); Refresh(); AddOptions();
                });
                remove.Width = remove.Height = 28; DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove); var label = Line(path, 12); label.ToolTip = path; row.Children.Add(label); panel.Children.Add(row);
            }
        }
        void PickGame()
        {
            var pick = new OpenFileDialog { Title = "Добавить игру", Filter = "Игры и ярлыки|*.exe;*.lnk", Multiselect = true,
                CheckFileExists = true, DereferenceLinks = false };
            Dialog = true;
            try { if (pick.ShowDialog(Window.GetWindow(this)) == true) Add(pick.FileNames); }
            finally { Dialog = false; }
        }
        sealed class DialogOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; set; }
        }
        void PickFolder()
        {
            var owner = new DialogOwner { Handle = new System.Windows.Interop.WindowInteropHelper(Window.GetWindow(this)).Handle };
            using (var pick = new System.Windows.Forms.FolderBrowserDialog { Description = "Папка с установленными играми", ShowNewFolderButton = false })
            {
                Dialog = true;
                try { if (pick.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK) Add(new[] { pick.SelectedPath }); }
                finally { Dialog = false; }
            }
        }
        void Add(IEnumerable<string> paths)
        {
            bool changed = false;
            foreach (var path in paths)
            {
                if (!ShelfFiles.Local(path)) continue;
                var file = Path.GetFullPath(path);
                if (ShelfFiles.Folder(file) && file.TrimEnd('\\').Length > 3)
                {
                    if (!Prefs.Folders.Contains(file, StringComparer.OrdinalIgnoreCase)) { Prefs.Folders.Add(file); changed = true; }
                }
                else if ((file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) && File.Exists(file))
                {
                    var present = Catalog.Items.FirstOrDefault(x => string.Equals(x.Target, file, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Icon, file, StringComparison.OrdinalIgnoreCase));
                    if (present != null && Prefs.Get(present.Id).Hidden) { Prefs.Change(present.Id).Hidden = false; changed = true; }
                    else if (present == null && !Prefs.Games.Contains(file, StringComparer.OrdinalIgnoreCase)) { Prefs.Games.Add(file); changed = true; }
                }
            }
            Dismiss();
            if (!changed) { Note("Выберите новую игру или локальную папку с играми.", true); return; }
            hidden = Prefs.StarsOnly = false; search.Clear(); Save(); Refresh();
        }
        static TextBox Input(StackPanel panel, string caption, string value)
        {
            var label = Line(caption, 12); label.Margin = new Thickness(1, 6, 1, 5); panel.Children.Add(label);
            var field = Field(); field.Text = value ?? ""; AutomationProperties.SetName(field, caption);
            panel.Children.Add(new Border { Padding = new Thickness(8, 0, 8, 0), Height = 34, Child = field,
                Background = Theme.Card, CornerRadius = new CornerRadius(8), BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1) });
            return field;
        }
        void Edit(ShelfEntry item)
        {
            if (Editing) return;
            var current = Prefs.Get(item.Id);
            var panel = Sheet(item.Label(Prefs));
            panel.Children.Add(Row(StarAction(current.Star), () => Star(item)));
            panel.Children.Add(Row(hidden ? "Вернуть в коллекцию" : "Скрыть карточку", () => ToggleHidden(item)));
            if (walls) return;
            var title = Input(panel, "Название", item.Label(Prefs));
            var genre = Input(panel, "Жанр", current.Genre ?? item.Genre);
            genre.MaxLength = 44;
            var choices = new WrapPanel { Margin = new Thickness(0, 6, 0, 3) };
            foreach (var tag in Catalog.Items.Select(x => x.Category(Prefs)).Where(t => t != "Без жанра").Distinct().Take(8))
            {
                var choice = Control(Label(tag, 12), tag, () => genre.Text = tag, false, 7);
                choice.Height = 26; choice.NormalBrush = Theme.Card; choice.Margin = new Thickness(0, 0, 4, 3);
                choices.Children.Add(choice);
            }
            panel.Children.Add(choices);
            string cover = current.Cover;
            var picture = Line(cover == null ? "Обложка по умолчанию" : Path.GetFileName(cover), 12);
            picture.Margin = new Thickness(1, 8, 0, 3); panel.Children.Add(picture);
            var actions = new UniformGrid { Columns = 2 };
            actions.Children.Add(Row("Выбрать обложку…", delegate
            {
                var pick = new OpenFileDialog { Title = "Обложка игры", Filter = "Изображения|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp", CheckFileExists = true };
                Dialog = true;
                try
                {
                    if (pick.ShowDialog(Window.GetWindow(this)) == true && ShelfFiles.Local(pick.FileName))
                    { cover = pick.FileName; picture.Text = Path.GetFileName(cover); }
                }
                finally { Dialog = false; }
            }));
            actions.Children.Add(Row("Сбросить обложку", delegate { cover = null; picture.Text = "Обложка по умолчанию"; }));
            panel.Children.Add(actions);
            Action apply = delegate
            {
                var edit = Prefs.Change(item.Id);
                edit.Title = title.Text.Trim() == item.Title ? null : ShelfFiles.Title(title.Text, null);
                edit.Genre = genre.Text.Trim() == item.Genre ? null : ShelfFiles.Title(genre.Text, null);
                if (cover != null) Pictures.Remove(ShelfPictures.Key(item, cover, false, true));
                edit.Cover = cover; SaveAndRender(); FindPosters();
            };
            panel.Children.Add(Primary("Сохранить", apply));
            panel.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter && e.OriginalSource is TextBox) { e.Handled = true; apply(); } };
            title.Focus(); title.SelectAll();
        }
    }
}
