using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MacShell
{
    public partial class SettingsWindow
    {
        // The preview follows the saved order even if a client is disabled.
        // Crossing the Dock changes sides. Keep the switches and scroll position alive.
        FrameworkElement WidgetOptions()
        {
            var host = new Border();
            void Update(Action<Config> change) { Change(change); Paint(); }

            FrameworkElement Mode(string name, string hint, bool second, string[] a, string[] b, Action<Config, bool> set)
            {
                var row = new DockPanel { Margin = new Thickness(0, 9, 0, 2) };
                var select = Segments(new[] { a, b }, second ? b[0] : a[0], id => Update(c => set(c, id == b[0])));
                DockPanel.SetDock(select, Dock.Right); row.Children.Add(select);
                row.Children.Add(Words(name, hint));
                return row;
            }
            FrameworkElement Tile(string id, int index)
            {
                bool dock = id == "dock";
                var name = dock ? "Dock" : id == "discord" ? "Discord" : id == "telegram" ? "Telegram" : id == "spotify" ? "Spotify" : "Яндекс";
                var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                FrameworkElement icon = dock ? (FrameworkElement)AppMark.Image(26) : id == "telegram" ? WidgetArt.Telegram(26) :
                    id == "discord" ? WidgetArt.Discord(26) : id == "spotify" ? WidgetArt.Spotify(26) : WidgetArt.Yandex(26);
                icon.HorizontalAlignment = HorizontalAlignment.Center; p.Children.Add(icon);
                var label = Label(name, 11.5, dock ? Theme.AccentText : Theme.Text, FontWeights.SemiBold);
                label.Margin = new Thickness(0, 3, 0, 3); label.HorizontalAlignment = HorizontalAlignment.Center;
                p.Children.Add(label);
                if (!dock)
                {
                    var keys = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                    foreach (int step in new[] { -1, 1 })
                    {
                        var text = "Сдвинуть " + (id == "yandex" ? "Яндекс Музыку" : name) + (step < 0 ? " влево" : " вправо");
                        var arrow = new MacText { Text = step < 0 ? "\uE76B" : "\uE76C", FontFamily = Theme.Icons,
                            FontSize = 11, Foreground = Theme.Text, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                        var key = Flat(arrow, Push, new Thickness(0), 6, text, () => Update(c => c.MoveWidget(id, step)));
                        key.Width = 26; key.Height = 22; key.Margin = new Thickness(1.5, 0, 1.5, 0); key.ToolTip = text;
                        if (index + step < 0 || index + step >= config.WidgetOrder.Length) { key.IsEnabled = false; key.Opacity = .28; }
                        keys.Children.Add(key);
                    }
                    p.Children.Add(keys);
                }
                return new Border { Child = p, CornerRadius = new CornerRadius(9), Margin = new Thickness(2, 0, 2, 0),
                    Padding = new Thickness(0, 8, 0, 8), Background = dock ? Theme.Duo(0x302A94FF, 0x150079FF) : Theme.Hover };
            }
            void Paint()
            {
                var p = new StackPanel { Margin = new Thickness(14, 10, 14, 11) };
                var top = new DockPanel();
                var reset = Flat(Label("Сбросить порядок", 12, Theme.AccentText), null, new Thickness(6, 3, 6, 3), 5,
                    "Вернуть порядок по умолчанию", () => Update(c => c.WidgetOrder = Config.DefaultWidgets.Split(',')));
                DockPanel.SetDock(reset, Dock.Right); top.Children.Add(reset);
                top.Children.Add(Label("Расположение виджетов", 13, Theme.Text, FontWeights.SemiBold)); p.Children.Add(top);
                p.Children.Add(Label("Стрелками перемещайте виджеты, в том числе на другую сторону Dock.", 12, Theme.SubText));
                var preview = new UniformGrid { Rows = 1, Columns = config.WidgetOrder.Length, Margin = new Thickness(-2, 10, -2, 0) };
                for (int i = 0; i < config.WidgetOrder.Length; i++) preview.Children.Add(Tile(config.WidgetOrder[i], i));
                p.Children.Add(preview);
                p.Children.Add(Mode("По центру экрана", config.CenterPanel ? "Dock и виджеты как единое целое." : "Виджеты по бокам от Dock.", config.CenterPanel,
                    new[] { "dock", "Dock", "Центрировать Dock" }, new[] { "panel", "Вся панель", "Центрировать всю панель" }, (c, v) => c.CenterPanel = v));
                p.Children.Add(new Border { Height = 1, Background = Theme.Rule, Margin = new Thickness(0, 9, 0, 0) });
                p.Children.Add(Mode("Telegram", config.TelegramExpanded ? "Название и статус рядом со значком." : "Значок со счётчиком сообщений.", config.TelegramExpanded,
                    new[] { "icon", "Сжатый", "Сжатый Telegram" }, new[] { "full", "Развёрнутый", "Развёрнутый Telegram" }, (c, v) => c.TelegramExpanded = v));
                p.Children.Add(Mode("Discord", config.DiscordCompact ? "Обложка канала и три кнопки." : "Название канала, участники и кнопки.", config.DiscordCompact,
                    new[] { "full", "Полный", "Полный Discord" }, new[] { "compact", "Сокращённый", "Сокращённый Discord" }, (c, v) => c.DiscordCompact = v));
                p.Children.Add(Mode("Повтор и перемешивание", config.PlayerModes ? "Кнопки видны на виджетах плееров." : "В медиатеке Spotify эти кнопки есть всегда.", config.PlayerModes,
                    new[] { "off", "Выкл.", "Выключить повтор и перемешивание на виджетах" }, new[] { "on", "Вкл.", "Включить повтор и перемешивание на виджетах" }, (c, v) => c.PlayerModes = v));
                host.Child = p;
            }
            Paint();
            return host;
        }
    }
}
