using System.ComponentModel;
using System.Diagnostics;
using System.Security.Policy;
using System.Windows;
using Wpf.Ui.Controls;
using Application = System.Windows.Application;
using static DeskPortals.Util.Interop;
using System.Windows.Interop;
using H.Hooks;
using MouseEventArgs = H.Hooks.MouseEventArgs;
using System.Windows.Automation;
namespace DeskPortals
{
    public partial class MainWindow : Window
    {
        bool startOnLogin;
        bool reseted = false;
        private uint _taskbarRestartMessage;
        public static InstanceController _controller;
        private LowLevelMouseHook _lowLevelMouseHook;
        private static bool _doubleClickToHide;
        private DateTime _lastDoubleClickTime = DateTime.MinValue;

        public bool DoubleClickToHide
        {
            get => _doubleClickToHide;
            set
            {
                if (_doubleClickToHide != value)
                {
                    _doubleClickToHide = value;
                    OnDoubleToClickHideChanged();
                }
            }
        }
        private void OnDoubleToClickHideChanged()
        {
            if (_doubleClickToHide)
            {
                _lowLevelMouseHook = new LowLevelMouseHook { AddKeyboardKeys = true };
                _lowLevelMouseHook.DoubleClick += HandleGlobalDoubleClick;
                _lowLevelMouseHook.Start();
            }
            else
            {
                _lowLevelMouseHook.Stop();
            }
        }

        public MainWindow()
        {
            InitializeComponent();

            versionHeader.Header += " " + Process.GetCurrentProcess().MainModule!.FileVersionInfo.FileVersion!.ToString();
            _controller = new InstanceController();
            _controller.InitInstances();
            startOnLogin = _controller.Config.Settings.StartOnLogin;
            AutorunToggle.IsChecked = startOnLogin;
            // if (_controller.reg.KeyExistsRoot("blurBackground")) BlurToggle.IsChecked = (bool)_controller.reg.ReadKeyValueRoot("blurBackground");
            DoubleClickToHide = _controller.Config.Settings.DoubleClickToHide;
            _controller.Control = new ControlService(_controller);
            _controller.Control.Start();
            if (_controller.StartupProblems.Count > 0)
            {
                System.Windows.MessageBox.Show(string.Join("\n\n", _controller.StartupProblems), "deskportals",
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            }
        }
        private void HandleGlobalDoubleClick(object? sender, MouseEventArgs e)
        {
            if (e.Keys.ToString() != "MouseLeft") return;
            if ((DateTime.Now - _lastDoubleClickTime).TotalSeconds < 0.3) return;
            _lastDoubleClickTime = DateTime.Now;

            POINT pt = new POINT { X = e.Position.X, Y = e.Position.Y };
            IntPtr hwndUnderCursor = WindowFromPoint(pt);
            IntPtr desktopListView = GetDesktopListViewHandle();

            if (hwndUnderCursor == desktopListView && !IsDesktopIconHit(pt))
            {
                Application.Current.Dispatcher.Invoke(() =>
                {
                    _controller.ChangeVisibility();
                });
            }
        }

        private static bool IsDesktopIconHit(POINT screenPt)
        {
            var element = AutomationElement.FromPoint(new System.Windows.Point(screenPt.X, screenPt.Y));
            if (element.Current.ControlType == ControlType.ListItem)
            {
                return true;
            }
            return false;
        }

        private void addDesktopFrame_Click(object sender, RoutedEventArgs e)
        {
            _controller.AddInstance();
        }
        private void addUsageMeter_Click(object sender, RoutedEventArgs e)
        {
            _controller.AddMeter();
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
        private static IntPtr GetDesktopListViewHandle()
        {
            IntPtr progman = FindWindow("Progman", null);
            IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);

            if (defView == IntPtr.Zero)
            {
                IntPtr workerw = IntPtr.Zero;
                do
                {
                    workerw = FindWindowEx(IntPtr.Zero, workerw, "WorkerW", null);
                    defView = FindWindowEx(workerw, IntPtr.Zero, "SHELLDLL_DefView", null);
                }
                while (workerw != IntPtr.Zero && defView == IntPtr.Zero);
            }
            return FindWindowEx(defView, IntPtr.Zero, "SysListView32", "FolderView");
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
        private void visitGithub_Buton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ProcessStartInfo sInfo = new ProcessStartInfo($"https://github.com/Jason-ETO/deskportals") { UseShellExecute = true };
                _ = Process.Start(sInfo);
            }
            catch
            {
            }
        }

        private void ExitApp(object sender, RoutedEventArgs e)
        {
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
        protected override void OnClosed(EventArgs e)
        {
            if (_lowLevelMouseHook != null)
            {
                _lowLevelMouseHook.Stop();
            }
            base.OnClosed(e);
        }

    }
}