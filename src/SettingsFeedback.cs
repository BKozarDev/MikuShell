using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MacShell
{
    // Only a draft in the current Settings window. No user data is saved to
    // settings, logs or a background queue. GitHub handles login and publishing.
    sealed class FeedbackDraft
    {
        internal const string Inbox = "https://github.com/fallenqwe/MacShell/issues";
        internal const int Limit = 3000;
        internal string Kind = "Ошибка", Subject = "", Message = "";
        internal string Title { get { return "[" + Kind + "] " + Subject.Trim(); } }
        internal string Version { get { return "MacShell " + UpdateRelease.NameOf(UpdateRelease.Installed); } }
        internal string Body { get { return Message.Trim().Replace("\r\n", "\n").Replace('\r', '\n') + "\n\n" + Version; } }
        internal bool Ready { get { return !string.IsNullOrWhiteSpace(Message) && !string.IsNullOrWhiteSpace(Subject); } }

        // The browser handoff goes through Windows ShellExecute. Keep it below
        // legacy URL limits, including percent-encoded Cyrillic and emoji.
        internal string Link(out bool copy)
        {
            copy = false;
            if (!Ready) return null;
            string first = Inbox + "/new?title=" + Uri.EscapeDataString(Title);
            string link = first + "&body=" + Uri.EscapeDataString(Body);
            copy = link.Length > 1900;
            return copy ? first : link;
        }
    }

    public partial class SettingsWindow
    {
        internal const int FeedbackTab = UpdatesTab + 1;
        readonly FeedbackDraft feedback = new FeedbackDraft();
        Action<string> feedbackOpen = link => Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
        Action<string> feedbackCopy = Clipboard.SetText;

        static Border FeedbackInput(string name, string hint, string initial, bool multiline, Action<string> edit, out Action<string> setHint)
        {
            var box = new TextBox
            {
                Text = initial, FontFamily = Theme.Font, FontSize = 14, Foreground = Theme.Text, CaretBrush = Theme.Text,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0),
                MaxLength = multiline ? FeedbackDraft.Limit : 100, AcceptsReturn = multiline,
                TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center,
                VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden
            };
            box.Resources[typeof(ScrollBar)] = ScrollStyle();
            AutomationProperties.SetName(box, name); AutomationProperties.SetHelpText(box, hint);
            var tip = Label(hint, 13.5, Theme.SubText);
            setHint = value => { tip.Text = value; AutomationProperties.SetHelpText(box, value); };
            tip.Opacity = .82; tip.Margin = new Thickness(2, 0, 0, 0); tip.IsHitTestVisible = false;
            if (multiline) tip.VerticalAlignment = VerticalAlignment.Top;
            tip.Visibility = initial.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var wrap = new Border
            {
                Child = new Grid { Children = { tip, box } }, Height = multiline ? 120 : 36,
                Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(9, 7, 9, 7),
                CornerRadius = new CornerRadius(8), Background = Theme.Duo(0xFF222224, 0xFFF5F5F8),
                BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1)
            };
            box.TextChanged += delegate
            {
                tip.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                edit(box.Text);
            };
            box.GotKeyboardFocus += delegate { wrap.BorderBrush = Theme.Accent; };
            box.LostKeyboardFocus += delegate { wrap.BorderBrush = Theme.Stroke; };
            wrap.MouseLeftButtonDown += delegate { box.Focus(); };
            return wrap;
        }

        void BuildFeedback(MacText title)
        {
            var status = Label("", 12.5, Theme.SubText);
            status.Margin = new Thickness(1, 9, 1, 0);
            void Report(string text, bool error = false)
            {
                status.Text = text; status.Foreground = error ? Theme.ErrorText : Theme.SubText;
                status.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            }
            void Open(string url)
            {
                try { feedbackOpen(url); }
                catch { Report("Не удалось открыть GitHub. Проверьте браузер по умолчанию и повторите попытку.", true); }
            }
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            title.Margin = new Thickness(2, 0, 0, 0);
            var inbox = ActionButton("Все обращения", false, () => Open(FeedbackDraft.Inbox));
            DockPanel.SetDock(inbox, Dock.Right); header.Children.Add(inbox); header.Children.Add(title);
            page.Children.Add(header);
            var form = new StackPanel { Margin = new Thickness(16, 14, 16, 16) };
            page.Children.Add(Boxed(form, 0));
            var edit = new StackPanel(); form.Children.Add(edit);
            var preview = new StackPanel { Visibility = Visibility.Collapsed }; form.Children.Add(preview);
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var count = Label("", 12, Theme.SubText);
            var primary = ActionButton("Продолжить на GitHub", true, delegate
            {
                bool copy; string url = feedback.Link(out copy);
                if (url == null) return;
                if (copy)
                {
                    try { feedbackCopy(feedback.Body); }
                    catch { Report("Не удалось скопировать текст. Проверьте буфер обмена и повторите попытку.", true); return; }
                }
                Report(copy ? "Описание скопировано. Вставьте его в текст обращения на GitHub с помощью Ctrl+V." :
                    "Проверьте черновик в браузере. Публикацию нужно подтвердить на GitHub.");
                Open(url);
            });
            var toggle = ActionButton("Предпросмотр", false, delegate { });
            toggle.Margin = new Thickness(0, 1, 8, 1);
            void Rename(Button button, string name)
            {
                ((MacText)button.Content).Text = name;
                AutomationProperties.SetName(button, name);
            }
            var handoff = Label("", 12, Theme.SubText);
            handoff.Margin = new Thickness(0, 7, 0, 0);
            void Changed()
            {
                Report("");
                bool copy; feedback.Link(out copy);
                count.Text = feedback.Message.Length + " / " + FeedbackDraft.Limit;
                Rename(primary, copy ? "Скопировать и открыть GitHub" : "Продолжить на GitHub");
                handoff.Text = copy ? "Длинное описание скопируется в буфер обмена. Вставьте его в GitHub с помощью Ctrl+V." : "";
                handoff.Visibility = copy ? Visibility.Visible : Visibility.Collapsed;
                primary.IsEnabled = toggle.IsEnabled = feedback.Ready;
                primary.Opacity = toggle.Opacity = feedback.Ready ? 1 : Theme.DisabledOpacity;
            }
            toggle.Click += delegate
            {
                bool show = preview.Visibility != Visibility.Visible;
                preview.Children.Clear();
                if (show)
                {
                    preview.Children.Add(Label(feedback.Title, 16, Theme.Text, FontWeights.SemiBold));
                    var text = Label(feedback.Body, 14, Theme.Text);
                    text.Margin = new Thickness(0, 12, 0, 0);
                    var reader = new ScrollViewer { Content = text, MaxHeight = 218, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                    reader.Resources[typeof(ScrollBar)] = ScrollStyle();
                    preview.Children.Add(reader);
                }
                preview.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                edit.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
                Rename(toggle, show ? "Редактировать" : "Предпросмотр");
                scroll.ScrollToTop();
            };

            var kinds = new[] { new[] { "Ошибка", "Ошибка", "Сообщить об ошибке" },
                new[] { "Идея", "Идея", "Предложить идею" }, new[] { "Вопрос", "Вопрос", "Задать вопрос" } };
            var selector = new Border { HorizontalAlignment = HorizontalAlignment.Right };
            var topic = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            topic.Children.Add(Label("Тип обращения", 13, Theme.Text, FontWeights.SemiBold)); topic.Children.Add(selector);
            edit.Children.Add(topic);
            var heading = Label("Заголовок", 13, Theme.Text, FontWeights.SemiBold);
            edit.Children.Add(heading);
            edit.Children.Add(FeedbackInput("Заголовок", "Коротко о главном", feedback.Subject, false, value => { feedback.Subject = value; Changed(); }, out _));
            var details = new Grid { Margin = new Thickness(0, 13, 0, 0) };
            details.Children.Add(Label("Описание", 13, Theme.Text, FontWeights.SemiBold));
            count.HorizontalAlignment = HorizontalAlignment.Right; details.Children.Add(count); edit.Children.Add(details);
            var message = FeedbackInput("Описание", "", feedback.Message, true, value => { feedback.Message = value; Changed(); }, out var setHint);
            edit.Children.Add(message);
            void SelectKind(string kind)
            {
                feedback.Kind = kind;
                selector.Child = Segments(kinds, kind, SelectKind);
                string tip = kind == "Ошибка" ? "Что вы сделали, что произошло и чего ожидали?" :
                    kind == "Идея" ? "Что вы предлагаете и в какой ситуации это пригодится?" :
                    "Что вы хотите узнать о MacShell?";
                setHint(tip);
                Changed();
            }
            SelectKind(feedback.Kind);

            var info = new DockPanel { Margin = new Thickness(1, 15, 1, 0) };
            info.Children.Add(new MacText { Text = "\uE774", FontFamily = Theme.Icons, FontSize = 17, Foreground = Theme.AccentText,
                Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Top });
            var explanation = new StackPanel();
            explanation.Children.Add(Label("Обращение будет видно всем", 13, Theme.Text, FontWeights.SemiBold));
            var note = Label("Уберите личные данные. GitHub получит текст и версию " + feedback.Version +
                ". Войдите в GitHub и подтвердите публикацию в браузере.", 12.5, Theme.SubText);
            note.Margin = new Thickness(0, 4, 0, 0);
            explanation.Children.Add(note); explanation.Children.Add(handoff);
            info.Children.Add(explanation); page.Children.Add(info);
            actions.Children.Add(toggle); actions.Children.Add(primary); page.Children.Add(actions); page.Children.Add(status);
        }
    }
}
