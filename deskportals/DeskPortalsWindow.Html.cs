using DeskPortals.Core.Html;
using DeskPortals.Util;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Path = System.IO.Path;

namespace DeskPortals
{
    /// <summary>
    /// HTML frames (decision 2026-11-23): a WebView2 page instead of a folder. WebView2 cannot draw in a layered
    /// (see-through) window, so these frames use an opaque window; the title bar, moving, parking and location
    /// profiles are the same as for folder frames.
    /// </summary>
    public partial class DeskPortalsWindow
    {
        // One WebView2 environment, with cookies, logins and cache in the data folder, shared by all HTML frames.
        private static Task<CoreWebView2Environment>? _webEnvironment;
        private WebView2? _webView;
        private FileSystemWatcher? _pageWatcher;
        private DispatcherTimer? _pageReloadTimer;

        private CoreWebView2? Page => _webView?.CoreWebView2;

        private const string PageClickMessage = "deskportals:click";
        private const string PageClickScript =
            "addEventListener('mousedown', () => chrome.webview.postMessage('" + PageClickMessage + "'), true);";

        /// <summary>Sets up an HTML frame. Called from the constructor, before the window handle exists.</summary>
        private void SetupHtml()
        {
            AllowsTransparency = false;
            AllowDrop = false;
            Opacity = 1;   // window opacity needs a layered window
            showFolder.Visibility = Visibility.Hidden;
            showFolderInGrid.Visibility = Visibility.Hidden;
            htmlPanel.Visibility = Visibility.Visible;
            ApplyPageBackground();
            UpdateHtmlLayout();
            UpdateTitle();
            DataContext = this;
            _ = StartPageAsync();
        }

        /// <summary>Keeps the page below the title bar and off the resize edges (the page's own window covers them).</summary>
        private void UpdateHtmlLayout()
        {
            htmlPanel.Margin = new Thickness(5, titleBar.Height, 5, 5);
        }

        /// <summary>The background behind a page that sets none, and around it: follows the app theme.</summary>
        public void ApplyPageBackground()
        {
            var color = DeskPortals.Util.Theme.IsDark ? Color.FromRgb(0x20, 0x20, 0x20) : Colors.White;
            Background = new SolidColorBrush(color);
            if (_webView != null)
            {
                _webView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(color.R, color.G, color.B);
            }
        }

        private async Task StartPageAsync()
        {
            try
            {
                _webEnvironment ??= CoreWebView2Environment.CreateAsync(null, Path.Combine(InstanceController.DataFolder, "webview2"));
                var environment = await _webEnvironment;
                _webView = new WebView2();
                ApplyPageBackground();
                _webView.Visibility = _isMinimized ? Visibility.Collapsed : Visibility.Visible;
                htmlPanel.Children.Add(_webView);
                await _webView.EnsureCoreWebView2Async(environment);
                var page = _webView.CoreWebView2;
                page.Settings.AreDefaultContextMenusEnabled = false;
                page.Settings.AreDevToolsEnabled = false;
                page.Settings.IsStatusBarEnabled = false;
                // Links and pop-ups always open in the frame.
                page.NewWindowRequested += (_, e) =>
                {
                    e.Handled = true;
                    if (e.Uri.StartsWith("http", StringComparison.OrdinalIgnoreCase) || e.Uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                    {
                        page.Navigate(e.Uri);
                    }
                };
                page.WebMessageReceived += (_, e) =>
                {
                    if (e.TryGetWebMessageAsString() == PageClickMessage) Dispatcher.BeginInvoke(FocusPage);
                };
                await page.AddScriptToExecuteOnDocumentCreatedAsync(PageClickScript);
                page.DocumentTitleChanged += (_, _) => UpdateTitle();
                page.HistoryChanged += (_, _) => PathToBackButton.Visibility = page.CanGoBack ? Visibility.Visible : Visibility.Collapsed;
                page.SourceChanged += (_, _) =>
                {
                    if (Instance.RememberLastPage) Instance.LastPage = page.Source;
                    UpdateTitle();
                };
                string? start = Instance.RememberLastPage && !string.IsNullOrEmpty(Instance.LastPage)
                    ? Instance.LastPage : HtmlSource.ToUri(Instance.Source);
                if (start == null)
                {
                    ShowPageMessage($"Not a file or web address: {Instance.Source}");
                    return;
                }
                page.Navigate(start);
                WatchPageFile();
                if (_isMinimized) SuspendPage();
            }
            catch (WebView2RuntimeNotFoundException ex)
            {
                ShowPageMessage("HTML frames need the Microsoft Edge WebView2 Runtime, which is not installed.");
                MainWindow._controller?.Errors.Add($"HTML frame {Instance.Name}: WebView2 Runtime missing: {ex.Message}");
            }
            catch (Exception ex)
            {
                ShowPageMessage($"The page could not be shown: {ex.Message}");
                MainWindow._controller?.Errors.Add($"HTML frame {Instance.Name} failed: {ex.Message}");
            }
        }

        private void ShowPageMessage(string message)
        {
            if (_webView != null)
            {
                htmlPanel.Children.Remove(_webView);
                _webView.Dispose();
                _webView = null;
            }
            htmlMessage.Text = message;
            htmlMessage.Foreground = DeskPortals.Util.Theme.IsDark ? Brushes.White : Brushes.Black;
            htmlMessage.Visibility = Visibility.Visible;
        }

        /// <summary>Reloads a local page when a file in its folder changes (its own file, styles, scripts).</summary>
        private void WatchPageFile()
        {
            _pageWatcher?.Dispose();
            _pageWatcher = null;
            if (!Uri.TryCreate(HtmlSource.ToUri(Instance.Source), UriKind.Absolute, out var uri) || !uri.IsFile) return;
            string? folder = Path.GetDirectoryName(uri.LocalPath);
            if (folder == null || !Directory.Exists(folder)) return;
            try
            {
                _pageWatcher = new FileSystemWatcher(folder)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                    IncludeSubdirectories = false,
                    EnableRaisingEvents = true,
                };
                FileSystemEventHandler changed = (_, _) => Dispatcher.BeginInvoke(SchedulePageReload);
                _pageWatcher.Changed += changed;
                _pageWatcher.Created += changed;
                _pageWatcher.Deleted += changed;
                _pageWatcher.Renamed += (_, _) => Dispatcher.BeginInvoke(SchedulePageReload);
            }
            catch (Exception ex)
            {
                MainWindow._controller?.Errors.Add($"Watching {folder} for HTML frame {Instance.Name} failed: {ex.Message}");
            }
        }

        // Editors save in several steps; reload once they are done.
        private void SchedulePageReload()
        {
            if (_pageReloadTimer == null)
            {
                _pageReloadTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                _pageReloadTimer.Tick += (_, _) =>
                {
                    _pageReloadTimer.Stop();
                    // Only a local page reloads; the frame may have navigated to a web page since.
                    if (Page?.Source.StartsWith("file:", StringComparison.OrdinalIgnoreCase) == true) Page.Reload();
                };
            }
            _pageReloadTimer.Stop();
            _pageReloadTimer.Start();
        }

        private void ReloadPage()
        {
            try
            {
                Page?.Reload();
            }
            catch (Exception ex)
            {
                MainWindow._controller?.Errors.Add($"Reloading HTML frame {Instance.Name} failed: {ex.Message}");
            }
        }

        /// <summary>A minimized frame hides and suspends its page; expanding shows (and so resumes) it.</summary>
        private void SetPageShown(bool shown)
        {
            if (_webView == null) return;
            _webView.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            if (!shown) SuspendPage();
        }

        private void SuspendPage()
        {
            // TrySuspendAsync needs the page hidden; WebView2 sees the visibility change after layout.
            Dispatcher.BeginInvoke(async () =>
            {
                try
                {
                    if (_isMinimized && Page != null) await Page.TrySuspendAsync();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Suspending the page failed: {ex.Message}");
                }
            }, DispatcherPriority.Background);
        }

        /// <summary>Title-bar double-click: a local page shows in Explorer, a web page opens in the default browser.</summary>
        private void ShowPageOutside()
        {
            string? address = Page?.Source ?? HtmlSource.ToUri(Instance.Source);
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return;
            try
            {
                if (uri.IsFile)
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{uri.LocalPath}\"") { UseShellExecute = true });
                }
                else
                {
                    Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                MainWindow._controller?.Errors.Add($"Opening {address} failed: {ex.Message}");
            }
        }

        private void AddHtmlMenu(NativeMenu menu)
        {
            menu.Add("Change file or URL...", ChangePageSource);
            menu.Add("Refresh", ReloadPage);
            menu.Add("Remember last page", () =>
            {
                Instance.RememberLastPage = !Instance.RememberLastPage;
                Instance.LastPage = Instance.RememberLastPage ? Page?.Source : null;
            }, Instance.RememberLastPage);
        }

        private void ChangePageSource()
        {
            var dialog = new HtmlSourceDialog(Instance.Source);
            if (dialog.ShowDialog() != true) return;
            Instance.Source = dialog.Source;
            Instance.Name = HtmlSource.DisplayName(dialog.Uri);
            Instance.TitleText = "";   // like Change folder: the title follows the new page (decision 2026-11-18)
            Instance.LastPage = Instance.RememberLastPage ? dialog.Uri : null;
            if (Page != null)
            {
                Page.Navigate(dialog.Uri);
                WatchPageFile();
            }
            else
            {
                htmlMessage.Visibility = Visibility.Collapsed;
                _ = StartPageAsync();
            }
            UpdateTitle();
        }

        /// <summary>
        /// A click in the page gives it the keyboard. The click goes to WebView2's own window (another process),
        /// so the frame's Window_PreviewMouseDown (TakeKeyboard) does not see it, and Chromium's windows send no
        /// WM_PARENTNOTIFY; a script in each page reports its mouse-downs instead (PageClickScript).
        /// </summary>
        private void FocusPage()
        {
            if (_webView == null) return;
            TakeKeyboard();
            // WPF puts its own focus back while it handles the activation, so focus the page after that.
            Dispatcher.BeginInvoke(FocusPageWindow, DispatcherPriority.ApplicationIdle);
        }

        /// <summary>
        /// Focuses Chromium's page window directly: WPF sees the WebView2 control as focused already, so
        /// _webView.Focus() would not pass the focus on to the page.
        /// </summary>
        private void FocusPageWindow()
        {
            if (_webView == null) return;
            IntPtr pageWindow = IntPtr.Zero;
            var name = new System.Text.StringBuilder(64);
            Interop.EnumChildWindows(_webView.Handle, (child, _) =>
            {
                name.Clear();
                Interop.GetClassName(child, name, name.Capacity);
                if (name.ToString() != "Chrome_RenderWidgetHostHWND") return true;
                pageWindow = child;
                return false;
            }, IntPtr.Zero);
            if (pageWindow != IntPtr.Zero) Interop.SetFocus(pageWindow);
            else _webView.Focus();
        }

        private void HtmlGoBack()
        {
            if (Page?.CanGoBack == true) Page.GoBack();
        }

        private void CloseHtml()
        {
            _pageWatcher?.Dispose();
            _pageReloadTimer?.Stop();
            _webView?.Dispose();
        }
    }
}
