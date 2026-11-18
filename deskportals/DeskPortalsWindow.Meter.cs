using DeskPortals.Core.Usage;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace DeskPortals
{
    // Claude usage meter: a frame of kind "meter" shows %APPDATA%\deskportals\claude-usage.json
    // (written by tools\claude-statusline.ps1) instead of a folder. It moves, locks and parks like other frames.
    public partial class DeskPortalsWindow
    {
        private static readonly string UsagePath = Path.Combine(InstanceController.DataFolder, ClaudeUsage.FileName);
        private static readonly Brush MeterBarBrush = FrozenBrush("#FF4CC2FF");
        private static readonly Brush MeterHighBrush = FrozenBrush("#FFFF6B6B");
        private static readonly Brush MeterExpiredBrush = FrozenBrush("#FF8A8A8A");
        private const double MeterGreyedOpacity = 0.45;

        private FileSystemWatcher? _usageWatcher;
        private readonly DispatcherTimer _meterReadTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        private readonly DispatcherTimer _meterClockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        private ClaudeUsage? _usage;
        private int _meterReadRetries;

        private static Brush FrozenBrush(string color)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }

        private void SetupMeter()
        {
            AllowDrop = false;
            addFolder.Visibility = Visibility.Hidden;
            meterPanel.Visibility = Visibility.Visible;
            meterPanel.Margin = new Thickness(12, titleBar.Height + 8, 12, 8);
            try
            {
                TextElement.SetForeground(meterPanel, new SolidColorBrush((Color)ColorConverter.ConvertFromString(Instance.ListViewFontColor)));
            }
            catch
            {
                TextElement.SetForeground(meterPanel, System.Windows.Media.Brushes.White);
            }
            title.Text = string.IsNullOrEmpty(Instance.TitleText) ? Instance.Name : Instance.TitleText;
            DataContext = this;

            // Debounce: the status line script may write several times in a row.
            _meterReadTimer.Tick += (_, _) =>
            {
                _meterReadTimer.Stop();
                ReadUsage();
            };
            // Re-checks reset times (greys out a window whose reset time has passed) and the day shown with times.
            _meterClockTimer.Tick += (_, _) => ShowUsage();

            try
            {
                Directory.CreateDirectory(InstanceController.DataFolder);
                _usageWatcher = new FileSystemWatcher(InstanceController.DataFolder)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                    IncludeSubdirectories = false,
                };
                _usageWatcher.Changed += OnUsageFileChanged;
                _usageWatcher.Created += OnUsageFileChanged;
                _usageWatcher.Deleted += OnUsageFileChanged;
                _usageWatcher.Renamed += OnUsageFileChanged;
                _usageWatcher.EnableRaisingEvents = true;
            }
            catch (Exception ex)
            {
                MainWindow._controller?.Errors.Add($"Watching {ClaudeUsage.FileName} failed: {ex.Message}");
            }
            Closed += (_, _) =>
            {
                _usageWatcher?.Dispose();
                _meterReadTimer.Stop();
                _meterClockTimer.Stop();
            };

            ReadUsage();
            _meterClockTimer.Start();
        }

        // Watcher thread. The script writes a temp file and moves it over claude-usage.json (a rename).
        private void OnUsageFileChanged(object sender, FileSystemEventArgs e)
        {
            bool ours = string.Equals(e.Name, ClaudeUsage.FileName, StringComparison.OrdinalIgnoreCase)
                || (e is RenamedEventArgs r && string.Equals(r.OldName, ClaudeUsage.FileName, StringComparison.OrdinalIgnoreCase));
            if (!ours) return;
            Dispatcher.BeginInvoke(() =>
            {
                _meterReadRetries = 0;
                _meterReadTimer.Stop();
                _meterReadTimer.Start();
            });
        }

        private void ReadUsage()
        {
            try
            {
                _usage = File.Exists(UsagePath) ? ClaudeUsage.Parse(File.ReadAllText(UsagePath)) : null;
            }
            catch (IOException) when (_meterReadRetries < 5)
            {
                // The file is being replaced: keep the shown values and read again shortly.
                _meterReadRetries++;
                _meterReadTimer.Start();
                return;
            }
            catch (Exception ex)
            {
                _usage = null;
                MainWindow._controller?.Errors.Add($"Reading {ClaudeUsage.FileName} failed: {ex.Message}");
            }
            ShowUsage();
        }

        private void ShowUsage()
        {
            bool any = _usage != null && (_usage.FiveHour != null || _usage.SevenDay != null);
            meterContent.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            meterNoData.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            if (!any) return;

            var now = DateTimeOffset.Now;
            var zone = TimeZoneInfo.Local;
            ShowUsageWindow(_usage!.FiveHour, now, zone, meterFiveHourRow, meterFiveHourPercent, meterFiveHourUsed, meterFiveHourFree, meterFiveHourBar, meterFiveHourReset);
            ShowUsageWindow(_usage.SevenDay, now, zone, meterSevenDayRow, meterSevenDayPercent, meterSevenDayUsed, meterSevenDayFree, meterSevenDayBar, meterSevenDayReset);
            meterAsOf.Text = UsageText.AsOf(_usage.UpdatedAt, now, zone);
        }

        private static void ShowUsageWindow(UsageWindow? w, DateTimeOffset now, TimeZoneInfo zone, Grid row, TextBlock percent,
            ColumnDefinition used, ColumnDefinition free, Border bar, TextBlock reset)
        {
            if (w == null)
            {
                row.Opacity = MeterGreyedOpacity;
                percent.Text = "-";
                used.Width = new GridLength(0, GridUnitType.Star);
                free.Width = new GridLength(1, GridUnitType.Star);
                reset.Text = "no data";
                return;
            }
            bool expired = UsageText.IsExpired(w, now);
            double fill = UsageText.Fill(w);
            row.Opacity = expired ? MeterGreyedOpacity : 1;
            percent.Text = UsageText.Percent(w);
            used.Width = new GridLength(fill, GridUnitType.Star);
            free.Width = new GridLength(1 - fill, GridUnitType.Star);
            bar.Background = expired ? MeterExpiredBrush : w.UsedPercentage >= 90 ? MeterHighBrush : MeterBarBrush;
            reset.Text = UsageText.Reset(w, now, zone);
        }
    }
}
