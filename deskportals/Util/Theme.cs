using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;
using Application = System.Windows.Application;

namespace DeskPortals.Util
{
    /// <summary>
    /// Light / dark / follow-system look (decision 2026-11-18) for the standard dialogs (SystemLook.xaml or
    /// DarkLook.xaml), native menus (frame menu, file menu) and the WPF UI parts (tray menu, About).
    /// Frames are not themed: they draw their own colours over the wallpaper.
    /// </summary>
    public static class Theme
    {
        public const string System = "System", Light = "Light", Dark = "Dark";

        private static readonly Uri LightUri = new("pack://application:,,,/deskportals;component/SystemLook.xaml");
        private static readonly Uri DarkUri = new("pack://application:,,,/deskportals;component/DarkLook.xaml");
        private static string _mode = System;
        private static bool _listening;

        /// <summary>The WPF UI tray menu, themed together with the dialogs.</summary>
        public static FrameworkElement? TrayMenu { get; set; }

        public static string Mode => _mode;

        public static bool IsDark => _mode == Dark || (_mode == System && SystemUsesDarkApps());

        public static void Set(string? mode)
        {
            _mode = mode == Light || mode == Dark ? mode : System;
            if (!_listening)
            {
                _listening = true;
                SystemEvents.UserPreferenceChanged += (_, e) =>
                {
                    if (_mode == System && e.Category == UserPreferenceCategory.General)
                    {
                        Application.Current?.Dispatcher.BeginInvoke(ApplyAll);
                    }
                };
            }
            ApplyAll();
        }

        /// <summary>The control styles for the current theme, for windows and popups that are not themed yet.</summary>
        public static ResourceDictionary Look() => new() { Source = IsDark ? DarkUri : LightUri };

        /// <summary>Themes a standard dialog. Call after InitializeComponent; open dialogs are re-themed on a change.</summary>
        public static void Apply(Window window)
        {
            var merged = window.Resources.MergedDictionaries;
            foreach (var old in merged.Where(d => d.Source == LightUri || d.Source == DarkUri).ToList())
            {
                merged.Remove(old);
            }
            merged.Insert(0, Look());

            // The title bar needs the window handle. Creating it here, before Show, would make WPF treat the
            // window as created-but-not-shown, and Activate() would then throw, so wait for it instead.
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetDarkTitleBar(hwnd, IsDark);
            }
            else
            {
                void OnSourceInitialized(object? sender, EventArgs e)
                {
                    window.SourceInitialized -= OnSourceInitialized;
                    SetDarkTitleBar(new WindowInteropHelper(window).Handle, IsDark);
                }
                window.SourceInitialized += OnSourceInitialized;
            }
        }

        /// <summary>Themes a WPF UI element (tray menu, About window) with the matching WPF UI colours.</summary>
        public static void ApplyFluent(FrameworkElement element)
        {
            var merged = element.Resources.MergedDictionaries;
            foreach (var old in merged.OfType<ThemesDictionary>().ToList())
            {
                merged.Remove(old);
            }
            merged.Add(new ThemesDictionary { Theme = IsDark ? ApplicationTheme.Dark : ApplicationTheme.Light });
        }

        /// <summary>Themes a dialog with the WPF UI (Fluent) controls instead of the standard Windows look.</summary>
        public static void ApplyFluentDialog(Window window)
        {
            ApplyFluent(window);
            ApplyTokens(window);
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetDarkTitleBar(hwnd, IsDark);
            }
            else
            {
                void OnSourceInitialized(object? sender, EventArgs e)
                {
                    window.SourceInitialized -= OnSourceInitialized;
                    SetDarkTitleBar(new WindowInteropHelper(window).Handle, IsDark);
                }
                window.SourceInitialized += OnSourceInitialized;
            }
        }

        // The colour set of the HTML frames (docs/HTML-FRAMES-STYLE.md), so Settings looks like them.
        private static void ApplyTokens(FrameworkElement element)
        {
            bool dark = IsDark;
            global::System.Windows.Media.SolidColorBrush B(string hex) => new((global::System.Windows.Media.Color)global::System.Windows.Media.ColorConverter.ConvertFromString(hex));
            var page = dark ? "#1F1F1F" : "#FAFAFA"; var card = dark ? "#292929" : "#FFFFFF";
            var hover = dark ? "#3D3D3D" : "#F5F5F5"; var pressed = dark ? "#1F1F1F" : "#E0E0E0";
            var fg1 = dark ? "#FFFFFF" : "#242424"; var fg2 = dark ? "#D6D6D6" : "#424242"; var fg3 = dark ? "#ADADAD" : "#616161";
            var stroke = dark ? "#3D3D3D" : "#E0E0E0"; var strokeControl = dark ? "#666666" : "#D1D1D1";
            var brand = dark ? "#479EF5" : "#0F6CBD";
            var r = element.Resources;
            r["ApplicationBackgroundBrush"] = B(page);
            r["CardBackgroundFillColorDefaultBrush"] = B(card);
            r["CardStrokeColorDefaultBrush"] = B(stroke);
            r["TextFillColorPrimaryBrush"] = B(fg1);
            r["TextFillColorSecondaryBrush"] = B(fg2);
            r["TextFillColorTertiaryBrush"] = B(fg3);
            r["ControlFillColorDefaultBrush"] = B(card);
            r["ControlFillColorSecondaryBrush"] = B(hover);
            r["ControlFillColorTertiaryBrush"] = B(pressed);
            r["ControlStrokeColorDefaultBrush"] = B(strokeControl);
            r["AccentFillColorDefaultBrush"] = B(brand);
            // The dialogs that still name SystemColors (Frame Settings) get the same colours.
            r[global::System.Windows.SystemColors.ControlBrushKey] = B(page);
            r[global::System.Windows.SystemColors.ControlTextBrushKey] = B(fg1);
            r[global::System.Windows.SystemColors.WindowBrushKey] = B(card);
            r[global::System.Windows.SystemColors.WindowTextBrushKey] = B(fg1);
            r[global::System.Windows.SystemColors.ControlDarkBrushKey] = B(strokeControl);
            r[global::System.Windows.SystemColors.ControlLightBrushKey] = B(hover);
            r[global::System.Windows.SystemColors.GrayTextBrushKey] = B(fg3);
            r[global::System.Windows.SystemColors.HighlightBrushKey] = B(brand);
            r[global::System.Windows.SystemColors.HighlightTextBrushKey] = B("#FFFFFF");
            r[global::System.Windows.SystemColors.MenuHighlightBrushKey] = B(brand);
            r[global::System.Windows.SystemColors.HighlightColorKey] = (global::System.Windows.Media.Color)global::System.Windows.Media.ColorConverter.ConvertFromString(brand);
        }

        private static void ApplyAll()
        {
            SetNativeMenus(IsDark);
            DeskPortals.Core.FileItem.UsePalette(IsDark);
            foreach (var frame in MainWindow._controller?._subWindows ?? new List<DeskPortalsWindow>())
            {
                frame.RefreshItemPalette();
            }
            if (TrayMenu != null)
            {
                ApplyFluent(TrayMenu);
            }
            foreach (Window window in Application.Current.Windows)
            {
                if (window is SettingsWindow || window is FrameSettingsDialog || window is LayoutWindow)
                {
                    ApplyFluentDialog(window);
                }
                else if (window is AboutWindow)
                {
                    ApplyFluent(window);
                }
            }
        }

        // Windows' "Choose your default app mode": AppsUseLightTheme = 0 means dark.
        private static bool SystemUsesDarkApps()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
            }
            catch
            {
                return false;
            }
        }

        private static void SetDarkTitleBar(IntPtr hwnd, bool dark)
        {
            int on = dark ? 1 : 0;
            // DWMWA_USE_IMMERSIVE_DARK_MODE is 20 on Windows 10 2004 and later, 19 before.
            if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int));
            }
        }

        // Native popup menus follow the process's preferred app mode (undocumented uxtheme exports, Windows 10 1903+,
        // the same calls Notepad++ and others use). Older Windows lacks them; the menus then stay light.
        private static void SetNativeMenus(bool dark)
        {
            try
            {
                SetPreferredAppMode(dark ? 2 /* ForceDark */ : 3 /* ForceLight */);
                FlushMenuThemes();
            }
            catch (EntryPointNotFoundException)
            {
            }
        }

        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", EntryPoint = "#135")] private static extern int SetPreferredAppMode(int mode);
        [DllImport("uxtheme.dll", EntryPoint = "#136")] private static extern void FlushMenuThemes();
    }
}
