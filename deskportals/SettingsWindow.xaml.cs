using DeskPortals.Core.Config;
using System.Windows;
using System.Windows.Controls;
namespace DeskPortals
{
    public partial class SettingsWindow : Window
    {
        InstanceController _controller;
        DeskPortalsWindow _dWindows;
        Instance _instance;
        MainWindow _window;
        public SettingsWindow(InstanceController controller, MainWindow window)
        {
            InitializeComponent();
            DeskPortals.Util.Theme.ApplyFluentDialog(this);

            this.LocationChanged += Window_LocationChanged;
            this.MinHeight = 0;
            this.MinWidth = 200;
            _window = window;
            _controller = controller;
            // if (_controller.reg.KeyExistsRoot("blurBackground")) blurToggle.IsChecked = (bool)_controller.reg.ReadKeyValueRoot("blurBackground");
            AllowControlCommandsSwitch.IsChecked = _controller.Config.Settings.AllowWriteCommands;
            ThemeComboBox.SelectedItem = ThemeComboBox.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(i => (string)i.Tag == _controller.Config.Settings.Theme) ?? ThemeComboBox.Items[0];
            BuildFrameList();
            Activated += (_, _) => BuildFrameList();
        }

        // One row per frame: its name and a Settings button. Pointing at a row outlines that frame in green.
        private void BuildFrameList()
        {
            FrameList.Children.Clear();
            foreach (var frame in _controller._subWindows)
            {
                var name = new TextBlock { Text = frame.title.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                var kind = new TextBlock { Text = frame.Instance.IsHtml ? "Page" : "Folder", Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 12, 0) };
                var open = new System.Windows.Controls.Button { Content = "Settings", Height = 32, MinWidth = 96, Padding = new Thickness(12, 0, 12, 0) };
                DockPanel.SetDock(open, Dock.Right);
                DockPanel.SetDock(kind, Dock.Right);
                var row = new DockPanel { Margin = new Thickness(0, 4, FrameList.Children.Count % 2 == 0 ? 12 : 0, 4), Background = System.Windows.Media.Brushes.Transparent };
                row.Children.Add(open);
                row.Children.Add(kind);
                row.Children.Add(name);

                string originalBorderColor = frame.Instance.BorderColor;
                bool originalBorderState = frame.Instance.BorderEnabled;
                open.Click += (_, _) =>
                {
                    var dialog = new FrameSettingsDialog(frame);
                    dialog.ShowDialog();
                    frame.LoadFiles(frame._currentFolderPath);
                };
                row.MouseEnter += (_, _) =>
                {
                    originalBorderColor = frame.Instance.BorderColor;
                    originalBorderState = frame.Instance.BorderEnabled;
                    frame.Instance.BorderEnabled = true;
                    frame.Instance.BorderColor = "#7CFF00";
                };
                row.MouseLeave += (_, _) =>
                {
                    frame.Instance.BorderEnabled = originalBorderState;
                    frame.Instance.BorderColor = originalBorderColor;
                };
                FrameList.Children.Add(row);
            }
            if (FrameList.Children.Count == 0)
            {
                FrameList.Children.Add(new TextBlock { Text = "No frames yet.", Opacity = 0.7 });
            }
        }

        private void ArrangeButton_Click(object sender, RoutedEventArgs e) => LayoutWindow.Open(_controller);

        // All frames share one style, so the first frame's style becomes the default for new frames.
        private void SaveStyleButton_Click(object sender, RoutedEventArgs e)
        {
            var source = _controller._subWindows.FirstOrDefault()?.Instance;
            if (source == null)
            {
                StyleStatus.Text = "There is no frame to take the style from.";
                return;
            }
            foreach (var target in typeof(FrameDefaults).GetProperties())
            {
                var value = typeof(Instance).GetProperty(target.Name)?.GetValue(source);
                if (target.PropertyType == typeof(string)) value = value?.ToString();
                target.SetValue(_controller.Config.Defaults, value);
            }
            _controller.SaveConfig();
            StyleStatus.Text = "Saved. New frames start with this style.";
        }

        private void DefaultFrameStyleButton_Click(object sender, RoutedEventArgs e)
        {
            if (_dWindows != null) _dWindows.Close();

            _instance = new Instance("Default Style", true);
            _instance.SettingDefault = true;
            _instance.Folder = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

            _dWindows = new DeskPortalsWindow(_instance);
            _dWindows.addFolder.Visibility = Visibility.Hidden;
            _dWindows.showFolder.Visibility = Visibility.Visible;
            _dWindows.title.Visibility = Visibility.Visible;
            _dWindows.WindowBorder.Visibility = Visibility.Visible;
            _dWindows.Show();
            PositionSample();
        }

        private void Window_LocationChanged(object sender, EventArgs e) => PositionSample();

        private void PositionSample()
        {
            if (_dWindows == null) return;
            var source = PresentationSource.FromVisual(this);
            if (source == null) return;
            var screen = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
            var area = Rect.Transform(new Rect(screen.WorkingArea.X, screen.WorkingArea.Y,
                screen.WorkingArea.Width, screen.WorkingArea.Height), source.CompositionTarget.TransformFromDevice);
            double x = Left + ActualWidth + 12;
            if (x + _dWindows.ActualWidth > area.Right)
                x = Left - _dWindows.ActualWidth - 12;
            _dWindows.Left = Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - _dWindows.ActualWidth));
            _dWindows.Top = Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - _dWindows.ActualHeight));
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_dWindows != null)
            {
                _dWindows.Close();
            }
        }
        private void AllowControlCommandsSwitch_Click(object sender, RoutedEventArgs e)
        {
            _controller.Config.Settings.AllowWriteCommands = (bool)AllowControlCommandsSwitch.IsChecked!;
            _controller.SaveConfig();
        }

        private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_controller == null || ThemeComboBox.SelectedItem is not ComboBoxItem item) return;
            string theme = (string)item.Tag;
            if (theme == _controller.Config.Settings.Theme) return;
            _controller.Config.Settings.Theme = theme;
            _controller.SaveConfig();
            DeskPortals.Util.Theme.Set(theme);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void AboutButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new AboutWindow(this.Top, this.Left, this.Height, this.Width);
            dialog.ShowDialog();
        }

    }
}
