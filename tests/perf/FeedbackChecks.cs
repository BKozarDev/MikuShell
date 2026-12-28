#if CURRENT
using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace MacShell
{
    static partial class Perf
    {
        static void FeedbackChecks()
        {
            const string repo = "https://github.com/fallenqwe/MacShell/issues";
            string opened = null, copied = null;
            var win = new SettingsWindow(delegate { });
            var view = (FrameworkElement)win.Content;
            var root = new Border { Background = win.Background, UseLayoutRounding = true };
            win.Content = null; root.Child = view; TextElementFontForTiles(root);
            try
            {
                var tabs = ((Panel)Get(win, "side")).Children.OfType<RadioButton>().ToList();
                var tab = tabs.FirstOrDefault(t => AutomationProperties.GetName(t) == "Обратная связь");
                Check(tab != null, "missing feedback entry in Settings");
                Set(win, "feedbackOpen", (Action<string>)(uri => opened = uri));
                Set(win, "feedbackCopy", (Action<string>)(value => copied = value));
                var config = (Config)Get(win, "config");
                Action draw = () => Layout(root, 784, 561);
                Func<StackPanel> page = () => (StackPanel)Get(win, "page");
                Func<string, TextBox> field = name => Children<TextBox>(page()).Single(x => AutomationProperties.GetName(x) == name);
                Func<string, Button> button = name => Children<Button>(page()).Single(x => AutomationProperties.GetName(x) == name);
                win.Show(tabs.IndexOf(tab)); draw();
                Check(!button("Продолжить на GitHub").IsEnabled && opened == null && copied == null, "premature feedback");
                const string title = "Пуск & Dock #1 + поиск";
                const string text = "При клике на «Пуск» на втором мониторе исчезает Dock.\r\nОжидал, что он останется на месте. 👾 &labels=test";
                field("Заголовок").Text = title;
                field("Описание").Text = "  ";
                Check(!button("Продолжить на GitHub").IsEnabled, "whitespace message");
                field("Описание").Text = text; draw();
                Check(opened == null && copied == null, "draft left MacShell while typing");
                Press(page(), "Предпросмотр"); draw();
                Check(Children<MacText>(page()).Any(x => x.Text.Contains(title)) && opened == null, "missing local preview");
                Press(page(), "Редактировать");
                foreach (var theme in new[] { "dark", "light" })
                {
                    config.Colours = theme; typeof(SettingsWindow).GetMethod("Dress", Fields).Invoke(win, null);
                    root.Background = win.Background; draw();
                    Check(field("Заголовок").Text == title && field("Описание").Text == text, "lost draft on theme change");
                    field("Заголовок").Text = "Поиск в игровой библиотеке";
                    field("Описание").Text = "После очистки поиска теряется положение в списке. Хотелось бы вернуться к той же игре.";
                    draw(); Snapshot(root, "feedback-" + theme);
                    field("Заголовок").Text = title; field("Описание").Text = text;
                }
                Press(page(), "Продолжить на GitHub");
                Check(opened.StartsWith(repo + "/new?title=") && copied == null && !opened.Contains("#") && opened.Split('&').Length == 2, "unexpected feedback target or query injection");
                string decoded = Uri.UnescapeDataString(opened);
                Check(decoded.Contains("[Ошибка] " + title) && decoded.Contains(text.Replace("\r\n", "\n")) && decoded.Contains("MacShell " + UpdateRelease.NameOf(UpdateRelease.Installed)), "draft encoding or version");
                opened = null;
                win.Show(0); win.Show(tabs.IndexOf(tab)); draw();
                Press(page(), "Предложить идею"); draw();
                field("Описание").Text = new string('я', 900); draw();
                Check(copied == null && opened == null, "long draft copied without click");
                Press(page(), "Скопировать и открыть GitHub");
                Check(copied != null && copied.Contains(new string('я', 900)) && !opened.Contains("&body=") &&
                      Uri.UnescapeDataString(opened).Contains("[Идея] " + title), "long feedback handoff");
                opened = null; Set(win, "feedbackCopy", (Action<string>)(value => { throw new InvalidOperationException(); }));
                Press(page(), "Скопировать и открыть GitHub");
                Check(opened == null && Children<MacText>(page()).Any(x => x.Text.Contains("буфер обмена")), "browser opened after failed copy");
                Press(page(), "Все обращения"); Check(opened == repo, "wrong inbox");
                Set(win, "feedbackOpen", (Action<string>)(uri => { throw new InvalidOperationException(); }));
                Press(page(), "Все обращения"); draw();
                Check(Children<MacText>(page()).Any(x => x.Text.Contains("Не удалось")) && field("Заголовок").Text == title, "no recovery from browser failure");
            }
            finally { win.Close(); }
        }
    }
}
#endif
