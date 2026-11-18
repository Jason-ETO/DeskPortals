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
        ContextMenu ManageFrameContextMenu;
        public SettingsWindow(InstanceController controller, MainWindow window)
        {
            InitializeComponent();
            DeskPortals.Util.Theme.Apply(this);

            this.LocationChanged += Window_LocationChanged;
            this.MinHeight = 0;
            this.MinWidth = 200;
            _window = window;
            _controller = controller;
            // if (_controller.reg.KeyExistsRoot("blurBackground")) blurToggle.IsChecked = (bool)_controller.reg.ReadKeyValueRoot("blurBackground");
            DoubleClickToHideSwitch.IsChecked = _controller.Config.Settings.DoubleClickToHide;
            AllowControlCommandsSwitch.IsChecked = _controller.Config.Settings.AllowWriteCommands;
            ThemeComboBox.SelectedItem = ThemeComboBox.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(i => (string)i.Tag == _controller.Config.Settings.Theme) ?? ThemeComboBox.Items[0];
        }

        private void blurToggle_CheckChanged(object sender, System.Windows.RoutedEventArgs e)
        {
            //   _controller.reg.WriteToRegistryRoot("blurBackground", blurToggle.IsChecked!);
            //   _controller.ChangeBlur((bool)blurToggle.IsChecked!);
        }

        private void ManageFrameButton_Click(object sender, RoutedEventArgs e)
        {
            // Standard Windows look: the popup is outside the window's tree, so it gets the reset styles itself.
            ManageFrameContextMenu = new ContextMenu { PlacementTarget = ManageFrameButton };
            ManageFrameContextMenu.Resources.MergedDictionaries.Add(DeskPortals.Util.Theme.Look());
            List<MenuItem> menuItems = new List<MenuItem>();
            foreach (var frame in _controller._subWindows)
            {
                MenuItem menuItem = new MenuItem { Header = frame.title.Text };

                string originalBorderColor = frame.Instance.BorderColor;
                bool originalBorderState = frame.Instance.BorderEnabled;

                menuItem.Click += (_, _) =>
                {
                    var dialog = new FrameSettingsDialog(frame);
                    dialog.ShowDialog();
                    frame.LoadFiles(frame._currentFolderPath);
                };
                menuItem.MouseEnter += (_, _) =>
                {
                    frame.Instance.BorderEnabled = true;
                    frame.Instance.BorderColor = "#7CFF00";
                };
                menuItem.MouseLeave += (_, _) =>
                {
                    frame.Instance.BorderEnabled = originalBorderState;
                    frame.Instance.BorderColor = originalBorderColor;
                };
                menuItems.Add(menuItem);
            }
            foreach (var item in menuItems)
            {
                ManageFrameContextMenu.Items.Add(item);
            }
            ManageFrameContextMenu.IsOpen = true;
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
            _dWindows.Left = this.Width + this.Left + 10;
            _dWindows.Top = this.Top;
        }
        private void Window_LocationChanged(object sender, EventArgs e)
        {
            if (_dWindows != null)
            {
                _dWindows.Left = this.Width + this.Left + 10;
                _dWindows.Top = this.Top;
            }
        }
        private void ResetDefaultFrameStyleButton_Click(object sender, RoutedEventArgs e)
        {
            _controller.Config.Defaults = new FrameDefaults();
            _controller.SaveConfig();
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

        private void DoubleClickToHideSwitch_Click(object sender, RoutedEventArgs e)
        {
            _controller.Config.Settings.DoubleClickToHide = (bool)DoubleClickToHideSwitch.IsChecked!;
            _controller.SaveConfig();
            _window.DoubleClickToHide = (bool)DoubleClickToHideSwitch.IsChecked!;
        }

        private void ReloadAllFramesButton_Click(object sender, RoutedEventArgs e)
        {
            ReloadAllFramesButton.IsEnabled = false;
            _window.Dispatcher.Invoke(() =>
            {
                _window.TrayIcon.Register();
                if (!_controller.isInitializingInstances)
                    _controller.CheckFrameWindowsLive(true);
            });
            ReloadAllFramesButton.IsEnabled = true;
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
