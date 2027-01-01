// The part of the settings window for the weather: the city is found by its name.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MacShell
{
    public partial class SettingsWindow
    {
        Border weatherHost; TextBox weatherBox;
        internal void ShowWeather()
        {
            Show(1); Action go = delegate { Dispatcher.BeginInvoke(new Action(delegate { if (shown != 1 || weatherHost == null) return; weatherHost.BringIntoView(); if (weatherBox != null) weatherBox.Focus(); }), System.Windows.Threading.DispatcherPriority.Loaded); };
            if (IsLoaded) go(); else Loaded += delegate { go(); };
        }
        FrameworkElement CalendarAndWeather()
        {
            var p = new StackPanel(); p.Children.Add(WeatherRow()); p.Children.Add(new Border { Height = 1, Background = Theme.Rule, Margin = new Thickness(14, 0, 14, 0) }); p.Children.Add(CalendarRow()); return p;
        }
        FrameworkElement WeatherRow()
        {
            return CityRow("Город для погоды", "Введите название и нажмите Enter, затем выберите город из списка.",
                "Погоду даёт бесплатный сервис Open-Meteo. Он получает то, что вы ищете, а потом только примерные координаты города. Сам город хранится на этом компьютере в зашифрованном виде.",
                WeatherStore.Place, p => { WeatherStore.Save(p); return p == null ? "Город убран." : "Готово. Погода появится в верхней полосе."; }, ref weatherHost, b => weatherBox = b);
        }
        // A town, found by its name. keep: null for none; gives back what to say.
        FrameworkElement CityRow(string title, string text, string about, Func<WeatherPlace> chosen, Func<WeatherPlace, string> keep, ref Border field, Action<TextBox> made)
        {
            var host = field = new Border(); string said = ""; bool bad = false; int run = 0;
            Action paint = null; paint = delegate
            {
                var now = chosen(); var p = new StackPanel { Margin = new Thickness(14, 11, 14, 13) }; p.Children.Add(Words(title, text));
                if (now != null)
                {
                    var row = new DockPanel { Margin = new Thickness(0, 9, 0, 0) }; var off = Flat(Label("Убрать", 12, Theme.Text), Push, new Thickness(10, 3, 10, 3), 5, "Убрать город", delegate { run++; Keep(keep, null, ref said, ref bad); paint(); }); DockPanel.SetDock(off, Dock.Right); row.Children.Add(off);
                    var t = Label(now.Name + (now.Region == "" ? "" : ", " + now.Region), 13, Theme.Text, FontWeights.SemiBold); t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TipWhenTrimmed = true; t.Margin = new Thickness(0, 0, 12, 0); row.Children.Add(t); p.Children.Add(row);
                }
                var line = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) }; var box = new TextBox { Width = 230, FontSize = 13, Padding = new Thickness(6, 4, 6, 4), Background = Push, Foreground = Theme.Text, CaretBrush = Theme.Text, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), MaxLength = 80, VerticalContentAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(box, "Название города"); made(box); line.Children.Add(box);
                var note = Label(said, 12, bad ? (Brush)Theme.ErrorText : Theme.SubText); note.Margin = new Thickness(0, 7, 0, 0); note.Visibility = said == "" ? Visibility.Collapsed : Visibility.Visible; var found = new StackPanel();
                Action<string, bool> say = delegate (string s, bool wrong) { note.Text = s; note.Foreground = wrong ? (Brush)Theme.ErrorText : Theme.SubText; note.Visibility = s == "" ? Visibility.Collapsed : Visibility.Visible; };
                Action find = async delegate
                {
                    string name = box.Text.Trim(); int mine = ++run; found.Children.Clear(); if (name.Length < 2) { say("Введите хотя бы две буквы.", false); return; } say("Ищу…", false); List<WeatherPlace> l;
                    try { l = await System.Threading.Tasks.Task.Run(() => WeatherService.Find(name)); }
                    catch (WeatherException e) { if (mine == run) say(e.Message, true); return; }
                    catch (Exception e) { Log.Write("weather: search: " + e.GetType().Name); if (mine == run) say("Не удалось найти город.", true); return; }
                    if (mine != run) return; say(l.Count == 0 ? "Такого города не нашлось. Проверьте название." : "", false);
                    foreach (var x in l)
                    {
                        var place = x; var t = new StackPanel(); t.Children.Add(Label(x.Name, 13, Theme.Text)); if (x.Region != "") t.Children.Add(Label(x.Region, 12, Theme.SubText));
                        var b = Flat(t, null, new Thickness(8, 4, 8, 5), 6, x.Name + ", " + x.Region, delegate { run++; Keep(keep, place, ref said, ref bad); paint(); }); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(-8, found.Children.Count == 0 ? 7 : 0, 0, 0); found.Children.Add(b);
                    }
                };
                box.KeyDown += delegate (object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; find(); } };
                var ok = Flat(Label("Найти", 13, Theme.Text), Push, new Thickness(14, 5, 14, 5), 6, "Найти город", delegate { find(); }); ok.Margin = new Thickness(8, 0, 0, 0); line.Children.Add(ok); p.Children.Add(line); p.Children.Add(note); p.Children.Add(found);
                var safe = Label(about, 12, Theme.SubText); safe.Margin = new Thickness(0, 9, 0, 0); p.Children.Add(safe);
                host.Child = p;
            };
            paint(); return host;
        }
        void Keep(Func<WeatherPlace, string> keep, WeatherPlace p, ref string said, ref bool bad)
        {
            try { said = keep(p); bad = false; } catch (WeatherException e) { bad = true; said = e.Message; } catch (Exception e) { Log.Write("weather: not saved: " + e.GetType().Name); bad = true; said = "Не получилось сохранить."; }
        }
    }
}
