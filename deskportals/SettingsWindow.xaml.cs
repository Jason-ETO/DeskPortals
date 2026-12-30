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

        private readonly HashSet<DeskPortalsWindow> _selected = new();
        private Action? _restoreBorder;
        private DeskPortalsWindow? SourceFrame => (StyleSource.SelectedItem as ComboBoxItem)?.Tag as DeskPortalsWindow;

        private void BuildFrameList()
        {
            _restoreBorder?.Invoke();
            var source = SourceFrame;
            StyleSource.Items.Clear();
            StyleSource.Items.Add(new ComboBoxItem { Content = "Default style" });
            StyleSource.SelectedIndex = 0;
            FrameList.Children.Clear();
            _selected.IntersectWith(_controller._subWindows);
            foreach (var frame in _controller._subWindows)
            {
                var item = new ComboBoxItem { Content = frame.title.Text, Tag = frame };
                StyleSource.Items.Add(item);
                if (source == frame) StyleSource.SelectedItem = item;
                var panel = new DockPanel { Margin = new Thickness(6, 4, 6, 4) };
                var tick = new System.Windows.Controls.CheckBox
                {
                    IsChecked = _selected.Contains(frame), Width = 32, MinWidth = 0, Height = 32,
                    Padding = new Thickness(0), Tag = frame
                };
                System.Windows.Automation.AutomationProperties.SetName(tick, "Select " + frame.title.Text);
                tick.Click += (_, _) =>
                {
                    if (tick.IsChecked == true) _selected.Add(frame);
                    else _selected.Remove(frame);
                    UpdateSelection();
                };
                panel.Children.Add(tick);
                var row = new System.Windows.Controls.Button
                {
                    Style = (Style)FindResource("FrameRow"),
                    Content = frame.title.Text,
                    Tag = frame.Instance.IsHtml ? "Page" : "Folder"
                };

                row.Click += (_, _) => EditFrames(new[] { frame });
                row.MouseEnter += (_, _) =>
                {
                    _restoreBorder?.Invoke();
                    var color = frame.Instance.BorderColor;
                    var enabled = frame.Instance.BorderEnabled;
                    _restoreBorder = () =>
                    {
                        _restoreBorder = null;
                        frame.Instance.BorderColor = color;
                        frame.Instance.BorderEnabled = enabled;
                    };
                    frame.Instance.BorderEnabled = true;
                    frame.Instance.BorderColor = "#7CFF00";
                };
                row.MouseLeave += (_, _) => _restoreBorder?.Invoke();
                panel.Children.Add(row);
                FrameList.Children.Add(panel);
            }
            UpdateSelection();
            if (FrameList.Children.Count == 0)
            {
                FrameList.Children.Add(new TextBlock { Text = "No frames yet.", Opacity = 0.7 });
            }
        }

        private void ArrangeButton_Click(object sender, RoutedEventArgs e) => LayoutWindow.Open(_controller);

        private void UpdateSelection()
        {
            int n = _selected.Count;
            SelectAll.IsEnabled = _controller._subWindows.Any();
            SelectAll.IsChecked = n == 0 ? false : n == _controller._subWindows.Count() ? true : null;
            EditSelected.Content = $"Edit selected ({n})";
            ApplyStyle.Content = $"Apply to selected ({n})";
            EditSelected.IsEnabled = ApplyStyle.IsEnabled = n > 0;
        }

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            bool all = _selected.Count != _controller._subWindows.Count();
            _selected.Clear();
            if (all) _selected.UnionWith(_controller._subWindows);
            foreach (var panel in FrameList.Children.OfType<DockPanel>())
                ((System.Windows.Controls.CheckBox)panel.Children[0]).IsChecked = all;
            UpdateSelection();
        }

        private void EditSelected_Click(object sender, RoutedEventArgs e) =>
            EditFrames(_controller._subWindows.Where(_selected.Contains).ToArray());

        private void EditFrames(DeskPortalsWindow[] frames)
        {
            _restoreBorder?.Invoke();
            if (frames.Length == 0) return;
            new FrameSettingsDialog(frames[0], frames.Skip(1)) { Owner = this }.ShowDialog();
            foreach (var frame in frames) frame.LoadFiles(frame._currentFolderPath);
        }

        private void StyleSource_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            SaveStyleButton.IsEnabled = SourceFrame != null;

        private void ApplyStyle_Click(object sender, RoutedEventArgs e)
        {
            _restoreBorder?.Invoke();
            var source = SourceFrame?.Instance;
            // The default style holds only the FrameDefaults settings; the others stay as each frame has them.
            var props = source != null ? null
                : FrameSettingsDialog.SyncedProps.Where(n => typeof(FrameDefaults).GetProperty(n) != null).ToArray();
            source ??= new Instance("Default Style", true);
            foreach (var frame in _selected)
            {
                FrameSettingsDialog.CopyStyle(source, frame, props);
                frame.LoadFiles(frame._currentFolderPath);
            }
            StyleStatus.Text = $"Applied style to {_selected.Count} frames.";
        }

        private void SaveStyleButton_Click(object sender, RoutedEventArgs e)
        {
            _restoreBorder?.Invoke();
            var source = SourceFrame?.Instance;
            if (source == null) return;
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
            var dialog = new AboutWindow { Owner = this };
            dialog.ShowDialog();
        }

    }
}
