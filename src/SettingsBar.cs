// The part of the settings window for the clock and the keyboard layout in the bar.
using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace MacShell
{
    public partial class SettingsWindow
    {
        Border clockHost; TextBox clockBox;
        internal void ShowClock()
        {
            Show(1); Action go = delegate { Dispatcher.BeginInvoke(new Action(delegate { if (shown != 1 || clockHost == null) return; var p = clockHost.Parent as FrameworkElement; (p ?? clockHost).BringIntoView(); }), System.Windows.Threading.DispatcherPriority.Loaded); };
            if (IsLoaded) go(); else Loaded += delegate { go(); };
        }
        FrameworkElement ClockRow()
        {
            var p = new StackPanel(); var g = new Grid { Margin = new Thickness(14, 11, 14, 4) }; var w = Words("Секунды в часах", "Время вида 15:13:42 вместо 15:13."); w.Margin = new Thickness(0, 0, 54, 0); g.Children.Add(w);
            var knob = new Switch { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; knob.Show(config.ClockSeconds); AutomationProperties.SetName(knob, "Секунды в часах"); knob.Click += delegate { bool on = knob.IsChecked == true; Change(c => c.ClockSeconds = on); }; g.Children.Add(knob); p.Children.Add(g);
            p.Children.Add(CityRow("Время другого города", "Появится рядом с вашими часами. Введите название и нажмите Enter, затем выберите город из списка.", "Город ищет бесплатный сервис Open-Meteo. Он получает только то, что вы ввели.",
                () => config.ClockZone == "" ? null : new WeatherPlace { Name = config.ClockCity }, KeepClock, ref clockHost, b => clockBox = b)); return p;
        }
        string KeepClock(WeatherPlace p)
        {
            string zone = p == null ? "" : OtherClock.Zone(p.Zone); if (zone == null) throw new WeatherException("Windows не знает часовой пояс этого города. Выберите другой рядом с ним.");
            Change(c => { c.ClockZone = zone; c.ClockCity = p == null ? "" : p.Name; }); if (config.ClockZone != zone) throw new WeatherException("Не получилось сохранить."); return p == null ? "Второе время убрано." : "Готово. Время появится рядом с часами.";
        }
        FrameworkElement LayoutRow()
        {
            var p = new StackPanel { Margin = new Thickness(14, 11, 14, 12) }; p.Children.Add(Words("Раскладка клавиатуры", "Что делает левая кнопка мыши на «РУ» и «EN» в полосе. Правая делает второе."));
            var s = Segments(new[] { new[] { "next", "Переключает", "Левая кнопка переключает раскладку" }, new[] { "list", "Открывает список", "Левая кнопка открывает список раскладок" } }, config.LayoutList ? "list" : "next", delegate (string id) { Change(c => c.LayoutList = id == "list"); RefreshExtra(); });
            s.HorizontalAlignment = HorizontalAlignment.Left; s.Margin = new Thickness(0, 9, 0, 0); p.Children.Add(s); return p;
        }
    }
}
