using System.ComponentModel;
using System.Diagnostics;
using System.Security.Policy;
using System.Windows;
using Wpf.Ui.Controls;
using Application = System.Windows.Application;
using static DeskPortals.Util.Interop;
using System.Windows.Interop;
namespace DeskPortals
{
    public partial class MainWindow : Window
    {
        bool startOnLogin;
        bool reseted = false;
        private uint _taskbarRestartMessage;
        public static InstanceController _controller;
        public MainWindow()
        {
            InitializeComponent();

            _controller = new InstanceController();
            _controller.InitInstances();
            startOnLogin = _controller.Config.Settings.StartOnLogin;
            AutorunToggle.IsChecked = startOnLogin;
            // if (_controller.reg.KeyExistsRoot("blurBackground")) BlurToggle.IsChecked = (bool)_controller.reg.ReadKeyValueRoot("blurBackground");
            DeskPortals.Util.Theme.TrayMenu = TrayIcon.Menu;
            DeskPortals.Util.Theme.Set(_controller.Config.Settings.Theme);
            _controller.Control = new ControlService(_controller);
            _controller.Control.Start();
            if (_controller.StartupProblems.Count > 0)
            {
                System.Windows.MessageBox.Show(string.Join("\n\n", _controller.StartupProblems), "DeskPortals",
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            }
        }
        private void addDesktopFrame_Click(object sender, RoutedEventArgs e)
        {
            _controller.AddInstance();
        }
        private void addHtmlFrame_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new HtmlSourceDialog();
            if (dialog.ShowDialog() == true)
            {
                _controller.AddHtmlFrame(dialog.Source, dialog.Uri);
            }
        }
        private void Window_Initialized(object sender, EventArgs e)
        {
            this.ShowInTaskbar = false;
            this.Width = 0;
            this.Height = 0;
            this.ResizeMode = ResizeMode.NoResize;
            this.WindowStyle = WindowStyle.None;
            this.Visibility = Visibility.Collapsed;
            this.Left = -500;
            this.Top = -500;

            CloseHide();
        }
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = (int)GetWindowLong(hwnd, GWL_EXSTYLE);
            exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            SetWindowLong(hwnd, GWL_EXSTYLE, (IntPtr)exStyle);
        }
        private void CloseHide()
        {
            Task.Run(() =>
            {
                Thread.Sleep(100);
                Application.Current.Dispatcher.Invoke(() =>
                {
                    this.Close();
                });
            });
        }
        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            e.Cancel = true;
            this.Hide();
        }

        //private void BlurToggle_CheckChanged(object sender, System.Windows.RoutedEventArgs e)
        //{
        //    _controller.reg.WriteToRegistryRoot("blurBackground", BlurToggle.IsChecked!);
        //    _controller.ChangeBlur((bool)BlurToggle.IsChecked!);
        //}
        private void AutorunToggle_CheckChanged(object sender, RoutedEventArgs e)
        {
            if ((bool)AutorunToggle.IsChecked!)
            {

                _controller.reg.AddToAutoRun("deskportals", Process.GetCurrentProcess().MainModule!.FileName);
            }
            else
            {
                _controller.reg.RemoveFromAutoRun("deskportals");
            }
            _controller.Config.Settings.StartOnLogin = (bool)AutorunToggle.IsChecked!;
            _controller.SaveConfig();
        }
        private void ExitApp(object sender, RoutedEventArgs e) => Quit();

        // Takes the tray icon away first: a process that just ends leaves a dead icon until the mouse passes over it.
        public void Quit()
        {
            TrayIcon.Unregister();
            Application.Current.Shutdown();
        }

        private void Settings_Button_Click(object sender, RoutedEventArgs e)
        {
            new SettingsWindow(_controller, this).Show();
        }
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _taskbarRestartMessage = RegisterWindowMessage("TaskbarCreated");
            var hwndSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            hwndSource.AddHook(WndProc);
        }
        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == _taskbarRestartMessage)
            {
                // always recreate on UI thread
                Application.Current.Dispatcher.Invoke(() =>
                {
                    TrayIcon.Register();
                    if (!_controller.isInitializingInstances)
                        _controller.CheckFrameWindowsLive();
                });
            }
            if (msg == 0x007E) // WM_DISPLAYCHANGE   
            {
                if (!_controller.isInitializingInstances)
                {
                    // System.Windows.Forms.MessageBox.Show("ee");

                    _controller.CheckFrameWindowsLive();
                    Thread.Sleep(200);
                    DummyWindow();
                    reseted = true;
                    _controller.Control?.ScheduleState();
                }
                _controller.Monitors.SchedulePlaceAll();
            }
            if (msg == 0x001A || msg == 0x02E0) // WM_SETTINGCHANGE (work area), WM_DPICHANGED (scaling)
            {
                _controller.Monitors.SchedulePlaceAll();
            }
            if (msg == 0x001C && reseted) // WM_WININICHANGE  
            {
                if (!_controller.isInitializingInstances)
                {

                    reseted = false;
                    _controller.CheckFrameWindowsLive();
                    Thread.Sleep(200);
                    DummyWindow();
                }
            }
            return IntPtr.Zero;
        }
        private void DummyWindow()
        {
            var window = new DeskPortalsWindow(new Instance("empty", false))
            {
                MinHeight = 1,
                MinWidth = 1,
                Height = 1,
                Width = 1,
                Opacity = 0,
            };
            window.Show();
            window.Close();
        }
    }
}