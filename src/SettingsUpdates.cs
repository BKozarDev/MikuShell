using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace MacShell
{
    public partial class SettingsWindow
    {
        internal const int UpdatesTab = 8;
        static readonly Tone Good = Theme.Duo(0xFF63DF8D, 0xFF147839);
        static readonly string[][] updateOptions = {
            new[] { "manual", "Вручную", "Только ручная проверка обновлений" },
            new[] { "ask", "По кнопке", "Устанавливать по кнопке" },
            new[] { "launch", "При запуске", "Устанавливать при следующем запуске" }
        };
        StackPanel updatePanel;
        Border updateBadge;
        UpdateStatus update = new UpdateStatus();
        CancellationTokenSource updateTask;
        string updateError, updateAction;
        int updatePercent = -1, updateQuery;
        MacText percentLabel;
        ColumnDefinition done, remaining;
        bool preparingRestart, updatesClosed, readingUpdate;
        DateTime updatePoll, observedUpdate, observedDownload, observedFailure;
        ImageSource appImage;
        internal static ImageSource AppPicture() { return TrayPicture(Startup.Exe); }

        internal void ShowUpdates()
        {
            Show(UpdatesTab);
            PollUpdates(true);
        }

        void AddUpdateBadge(Panel panel)
        {
            updateBadge = new Border { Background = shown == UpdatesTab ? Theme.OnAccent : (Brush)Theme.Accent, Width = 7, Height = 7, Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(4),
                Visibility = update.Release == null ? Visibility.Collapsed : Visibility.Visible };
            AutomationProperties.SetName(updateBadge, "Доступно обновление");
            panel.Children.Add(updateBadge);
        }

        async void PollUpdates(bool force)
        {
            if (updatesClosed || !Startup.Installed || readingUpdate || updateTask != null ||
                (!force && (!IsVisible || DateTime.UtcNow < updatePoll))) return;
            updatePoll = DateTime.UtcNow.AddSeconds(3);
            var store = UpdateStore.Local;
            try
            {
                var record = File.GetLastWriteTimeUtc(store.Record);
                var archive = File.GetLastWriteTimeUtc(store.Archive);
                var fail = File.GetLastWriteTimeUtc(store.Failure);
                if (!force && record == observedUpdate && archive == observedDownload && fail == observedFailure) return;
                readingUpdate = true;
                int index = updateQuery;
                var status = await Task.Run(() => store.Load());
                if (updatesClosed || index != updateQuery) return;
                observedUpdate = record; observedDownload = archive; observedFailure = fail;
                update = status; updateError = null; PaintUpdates();
            }
            catch (Exception e) { Log.Write("update panel: " + e.GetType().Name); }
            finally { readingUpdate = false; }
        }

        void PaintUpdates()
        {
            if (updateBadge != null) updateBadge.Visibility = update.Release == null ? Visibility.Collapsed : Visibility.Visible;
            if (updatePanel == null || updatesClosed) return;
            updatePanel.Children.Clear();
            percentLabel = null;
            var item = update.Release;
            bool busy = updateTask != null;
            string installed = UpdateRelease.NameOf(UpdateRelease.Installed);
            string title = item != null ? "Доступна MacShell " + item.Number :
                update.Checked != default(DateTime) && updateError == null && !update.Due(DateTime.UtcNow) ?
                "Установлена последняя версия" : "MacShell " + installed;
            var general = new StackPanel { Margin = new Thickness(14, 14, 14, 14) };
            var line = new DockPanel();
            if (appImage == null) appImage = AppPicture();
            line.Children.Add(new Image { Source = appImage, Width = 44, Height = 44, Margin = new Thickness(0, 0, 12, 0) });
            string caption = item != null ? "Установлена " + installed + "   ·   " + (item.Bytes / (1024.0 * 1024)).ToString("0.0") + " МБ"
                : update.Checked == default(DateTime) ? "Стабильные выпуски с GitHub" :
                "Версия " + installed + "   ·   " + update.Checked.ToLocalTime().ToString("dd.MM.yyyy  HH:mm", CultureInfo.CurrentCulture);
            if (busy) caption = updateAction;
            var options = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (busy)
            {
                if (!preparingRestart) options.Children.Add(ActionButton("Отменить", false, () => updateTask?.Cancel()));
            }
            else
            {
                if (item != null)
                {
                    string button = update.Failed ? "Повторить" : update.Ready ? "Перезапустить" : "Обновить";
                    options.Children.Add(ActionButton(button, true, () => RunUpdate(true)));
                }
                else options.Children.Add(ActionButton("Проверить", true, () => RunUpdate(false)));
            }
            DockPanel.SetDock(options, Dock.Right);
            line.Children.Add(options);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            text.Children.Add(Label(title, 14, Theme.Text, FontWeights.SemiBold));
            var note = Label(caption, 12, Theme.SubText);
            note.Margin = new Thickness(0, 4, 0, 0);
            text.Children.Add(note); line.Children.Add(text); general.Children.Add(line);
            if (busy && updatePercent >= 0)
            {
                var progress = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
                percentLabel = Label("", 12, Theme.SubText);
                percentLabel.TextAlignment = TextAlignment.Right; percentLabel.Width = 44;
                DockPanel.SetDock(percentLabel, Dock.Right); progress.Children.Add(percentLabel);
                var track = new Grid { Height = 5, VerticalAlignment = VerticalAlignment.Center };
                track.ColumnDefinitions.Add(done = new ColumnDefinition()); track.ColumnDefinitions.Add(remaining = new ColumnDefinition());
                var under = new Border { Background = Rail, CornerRadius = new CornerRadius(3) };
                Grid.SetColumnSpan(under, 2); track.Children.Add(under);
                track.Children.Add(new Border { Background = Theme.Accent, CornerRadius = new CornerRadius(3) });
                progress.Children.Add(track); general.Children.Add(progress); SetPercent(updatePercent);
            }
            if (!busy && item != null)
            {
                var summary = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
                var check = ActionButton("Проверить снова", false, () => RunUpdate(false));
                DockPanel.SetDock(check, Dock.Right); summary.Children.Add(check);
                var label = Label(update.Ready && config.Updates == "launch" && !update.Failed
                    ? "Пакет готов. Установится при следующем запуске."
                    : "При установке MacShell перезапустится. Настройки сохранятся.", 12, Theme.SubText);
                label.Margin = new Thickness(0, 0, 10, 0); label.VerticalAlignment = VerticalAlignment.Center;
                summary.Children.Add(label); general.Children.Add(summary);
            }
            string error = updateError ?? (update.Failed ? "Обновление прервалось. Проверьте доступ к папке программы и повторите установку." : null);
            if (!busy && error != null)
            {
                var warning = Label(error, 12, Theme.ErrorText);
                warning.Margin = new Thickness(0, 10, 0, 0); general.Children.Add(warning);
            }
            updatePanel.Children.Add(Boxed(general, 0));

            var mode = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
            var bar = new DockPanel();
            var choices = Segments(updateOptions, config.Updates, value =>
            {
                if (config.Updates != value && updateTask == null) { Change(c => c.Updates = value); PaintUpdates(); }
            });
            choices.IsEnabled = !busy; choices.Opacity = busy ? 0.65 : 1;
            DockPanel.SetDock(choices, Dock.Right); bar.Children.Add(choices);
            var header = Label("Установка", 13, Theme.Text, FontWeights.SemiBold);
            header.VerticalAlignment = VerticalAlignment.Center; bar.Children.Add(header); mode.Children.Add(bar);
            var details = Label(config.Updates == "manual" ? "Искать обновления только по кнопке «Проверить»." :
                config.Updates == "launch" ? "Раз в сутки проверять и загружать обновления в фоне. Устанавливать при следующем запуске MacShell." :
                "Раз в сутки искать обновления. Если выйдет новая версия, показать «Что нового». Устанавливать только по кнопке.", 12, Theme.SubText);
            details.Margin = new Thickness(0, 7, 0, 0); mode.Children.Add(details);
            updatePanel.Children.Add(Boxed(mode, 12));

            var notes = new StackPanel { Margin = new Thickness(14, 13, 14, 12) };
            var top = new DockPanel();
            var web = Flat(Label("Выпуски на GitHub  ↗", 12, Theme.AccentText), null, new Thickness(6, 3, 6, 3), 5, "Открыть выпуски на GitHub", OpenReleases);
            DockPanel.SetDock(web, Dock.Right); top.Children.Add(web);
            var heading = Label("Что нового в " + (item?.Number ?? installed), 15, Theme.Text, FontWeights.SemiBold);
            heading.VerticalAlignment = VerticalAlignment.Center; top.Children.Add(heading); notes.Children.Add(top);
            foreach (var part in (item?.Changes ?? UpdateRelease.LocalNotes).Split('\n'))
            {
                string description = part.Trim();
                if (description.Length == 0) continue;
                var row = new DockPanel { Margin = new Thickness(0, 9, 0, 0) };
                if (description.StartsWith("- ", StringComparison.Ordinal))
                {
                    var dot = Label("•", 13, Theme.AccentText, FontWeights.Bold); dot.Width = 16; dot.VerticalAlignment = VerticalAlignment.Top;
                    row.Children.Add(dot); description = description.Substring(2);
                }
                row.Children.Add(Label(description, 13, Theme.Text)); notes.Children.Add(row);
            }
            if (item != null)
            {
                var verified = Label("✓  Подпись выпуска проверена", 12, Good, FontWeights.Medium);
                verified.Margin = new Thickness(0, 11, 0, 0);
                notes.Children.Add(verified);
            }
            updatePanel.Children.Add(Boxed(notes, 12));
        }

        static Button ActionButton(string title, bool primary, Action action)
        {
            var label = Label(title, 12.5, primary ? Theme.OnAccent : Theme.Text, FontWeights.Medium);
            var b = Flat(label, primary ? Theme.Selection : Push, new Thickness(12, 6, 12, 6), 7, title, action);
            b.VerticalAlignment = VerticalAlignment.Center; return b;
        }

        void OpenReleases()
        {
            try { Process.Start(new ProcessStartInfo(UpdateRelease.Web) { UseShellExecute = true }); }
            catch (Exception) { updateError = "Не удалось открыть GitHub в браузере."; PaintUpdates(); }
        }

        void SetPercent(int value)
        {
            updatePercent = value;
            if (percentLabel == null) return;
            percentLabel.Text = value + "%";
            done.Width = new GridLength(value, GridUnitType.Star);
            remaining.Width = new GridLength(100 - value, GridUnitType.Star);
        }

        async void RunUpdate(bool install)
        {
            if (updateTask != null || updatesClosed) return;
            var source = updateTask = new CancellationTokenSource();
            var cancel = source.Token;
            var store = UpdateStore.Local;
            updateQuery++;
            updateError = null; updatePercent = -1; updateAction = install ? "Проверяю пакет…" : "Проверяю обновления…";
            PaintUpdates();
            bool restart = false;
            try
            {
                using (var client = new UpdateClient())
                {
                    if (!install) update = await Task.Run(() => store.Check(client, cancel), cancel);
                    cancel.ThrowIfCancellationRequested();
                    var item = update.Release;
                    if (item == null) return;
                    if ((install && (!update.Ready || update.Failed)) ||
                        (!install && config.Updates == "launch" && !update.Ready && !update.Failed))
                    {
                        updatePercent = 0; updateAction = "Загружаю обновление…"; PaintUpdates();
                        IProgress<int> progress = new Progress<int>(value =>
                        {
                            if (!updatesClosed && updateTask == source && !preparingRestart) SetPercent(value);
                        });
                        await Task.Run(() => store.Download(client, item, progress.Report, cancel), cancel);
                        update = await Task.Run(store.Load);
                    }
                    cancel.ThrowIfCancellationRequested();
                    if (!install) return;
                    preparingRestart = true; updateAction = "Подготовка к перезапуску…"; updatePercent = -1; PaintUpdates();
                    await Task.Run(() => UpdateInstaller.Begin(item, true));
                    restart = true;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Log.Write("update request: " + e.GetType().Name);
                updateError = UpdateStore.Describe(e);
                if (install && update.Ready) update.Failed = true;
            }
            finally
            {
                updateTask = null; preparingRestart = false; source.Dispose();
                if (restart) Close();
                else if (!updatesClosed)
                {
                    var local = UpdateStore.Local;
                    observedUpdate = File.GetLastWriteTimeUtc(local.Record);
                    observedDownload = File.GetLastWriteTimeUtc(local.Archive);
                    observedFailure = File.GetLastWriteTimeUtc(local.Failure);
                    PaintUpdates();
                }
            }
        }
    }
}
