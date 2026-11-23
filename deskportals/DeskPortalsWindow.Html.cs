using DeskPortals.Core.Html;
using DeskPortals.Util;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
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
            Deactivated += Window_Deactivated;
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

        // True while the frame is a normal top-level window so its page can take the keyboard (DetachForTyping).
        private bool _pageDetached;

        /// <summary>
        /// A click in the page gives it the keyboard (decision 2026-11-23: detach while in use). The page cannot
        /// get the keyboard while the frame is a child of the desktop window (Explorer's process): Windows refuses
        /// to move the focus into the page's windows. So the frame becomes a normal top-level window at the same
        /// place, in front, and goes back onto the desktop layer when it loses activation (Window_Deactivated) or
        /// when its title bar is dragged. The click itself goes to WebView2's window, so a script in each page
        /// reports it (PageClickScript).
        /// </summary>
        private void FocusPage()
        {
            if (_webView == null) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (_webView == null) return;
                if (!_pageDetached) DetachForTyping();
                var hwnd = new WindowInteropHelper(this).Handle;
                Interop.SetForegroundWindow(hwnd);
                Activate();
                // WPF may count the control as focused already; clear it so Focus() passes the focus to the page.
                Keyboard.ClearFocus();
                _webView.Focus();
            }, DispatcherPriority.ApplicationIdle);
        }

        private void DetachForTyping()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (!Interop.GetWindowRect(hwnd, out Interop.RECT rect)) return;
            TakeTransitionSnapshot();
            ShowTransitionCover(rect);
            _pageDetached = true;
            // Style first: SetParent(null) on a window that is still WS_CHILD makes it a child of the desktop window.
            long style = Interop.GetWindowLong(hwnd, Interop.GWL_STYLE).ToInt64();
            style = (style & ~(long)Interop.WS_CHILD) | 0x80000000L;   // WS_POPUP
            Interop.SetWindowLong(hwnd, Interop.GWL_STYLE, new IntPtr(style));
            Interop.SetParent(hwnd, IntPtr.Zero);
            // No show animation for the now top-level window (DWMWA_TRANSITIONS_FORCEDISABLED).
            int disable = 1;
            Interop.DwmSetWindowAttribute(hwnd, 3, ref disable, sizeof(int));
            long exStyle = Interop.GetWindowLong(hwnd, Interop.GWL_EXSTYLE).ToInt64() & ~(long)Interop.WS_EX_NOACTIVATE;
            Interop.SetWindowLong(hwnd, Interop.GWL_EXSTYLE, new IntPtr(exStyle));
            // Same place on screen: as a desktop child its position was relative to the desktop window.
            Interop.SetWindowPos(hwnd, IntPtr.Zero, rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top,
                Interop.SWP_NOACTIVATE | 0x0020 /* SWP_FRAMECHANGED */);
        }

        private System.Windows.Forms.NativeWindow? _cover;
        private DispatcherTimer? _coverTimer;

        /// <summary>
        /// Covers the frame with its picture while it leaves the desktop layer. For about 30 ms after the parent change
        /// Windows shows the window before WPF has drawn it (the default background, or nothing), and nothing drawn
        /// inside the window shows in time (CI measured it). The cover is a separate topmost, click-through layered
        /// window, filled atomically by UpdateLayeredWindow, and goes away once the frame has repainted.
        /// </summary>
        private void ShowTransitionCover(Interop.RECT rect)
        {
            if (_transitionSnapshot == null) return;
            HideTransitionCover();
            int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
            var cover = new System.Windows.Forms.NativeWindow();
            cover.CreateHandle(new System.Windows.Forms.CreateParams
            {
                X = rect.Left,
                Y = rect.Top,
                Width = width,
                Height = height,
                Style = unchecked((int)0x80000000),   // WS_POPUP
                // WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOPMOST
                ExStyle = 0x00080000 | 0x00000080 | 0x08000000 | 0x00000020 | 0x00000008,
            });
            IntPtr screenDc = Cover.GetDC(IntPtr.Zero);
            IntPtr memoryDc = Cover.CreateCompatibleDC(screenDc);
            IntPtr bitmap = _transitionSnapshot.GetHbitmap();
            IntPtr old = Cover.SelectObject(memoryDc, bitmap);
            try
            {
                var position = new Interop.POINT { X = rect.Left, Y = rect.Top };
                var source = new Interop.POINT();
                var size = new Cover.SIZE { cx = width, cy = height };
                var blend = new Cover.BLENDFUNCTION { SourceConstantAlpha = 255 };
                Cover.UpdateLayeredWindow(cover.Handle, screenDc, ref position, ref size, memoryDc, ref source, 0, ref blend, 4 /* ULW_OPAQUE */);
            }
            finally
            {
                Cover.SelectObject(memoryDc, old);
                Cover.DeleteObject(bitmap);
                Cover.DeleteDC(memoryDc);
                Cover.ReleaseDC(IntPtr.Zero, screenDc);
            }
            Cover.ShowWindow(cover.Handle, 4 /* SW_SHOWNOACTIVATE */);
            _cover = cover;
            if (_coverTimer == null)
            {
                _coverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                _coverTimer.Tick += (_, _) => HideTransitionCover();
            }
            _coverTimer.Stop();
            _coverTimer.Start();
        }

        private void HideTransitionCover()
        {
            _coverTimer?.Stop();
            _cover?.DestroyHandle();
            _cover = null;
        }

        private static class Cover
        {
            [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
            [StructLayout(LayoutKind.Sequential)]
            public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
            [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
            [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
            [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
            [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
            [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
            [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
            [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
            [DllImport("user32.dll")]
            public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref Interop.POINT pptDst, ref SIZE psize,
                IntPtr hdcSrc, ref Interop.POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        }

        /// <summary>Puts a detached HTML frame back onto the desktop layer, behind other windows.</summary>
        private void ReattachToDesktop()
        {
            if (!_pageDetached) return;
            TakeTransitionSnapshot();
            SetAsDesktopChild();   // clears _pageDetached
            KeepWindowBehind();
        }

        private void Window_Deactivated(object? sender, EventArgs e)
        {
            if (_pageDetached) Dispatcher.BeginInvoke(ReattachToDesktop);
        }

        // The frame as it looked just before it left or rejoined the desktop layer (see EraseHtmlBackground).
        private System.Drawing.Bitmap? _transitionSnapshot;
        private DispatcherTimer? _snapshotTimer;

        /// <summary>
        /// Takes a picture of the frame, page included. A window that changes parent gets a new surface, which
        /// Windows fills (white) before WPF and the page have painted it again: the flash. Until they have, the
        /// background is erased with this picture instead (decision 2026-11-23).
        /// </summary>
        private void TakeTransitionSnapshot()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (!Interop.GetWindowRect(hwnd, out Interop.RECT rect)) return;
            int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
            if (width <= 0 || height <= 0) return;
            var bitmap = new System.Drawing.Bitmap(width, height);
            using (var g = System.Drawing.Graphics.FromImage(bitmap))
            {
                IntPtr hdc = g.GetHdc();
                try
                {
                    Interop.PrintWindow(hwnd, hdc, 2);   // PW_RENDERFULLCONTENT: includes the page
                }
                finally
                {
                    g.ReleaseHdc(hdc);
                }
            }
            _transitionSnapshot?.Dispose();
            _transitionSnapshot = bitmap;
            if (_snapshotTimer == null)
            {
                _snapshotTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                _snapshotTimer.Tick += (_, _) =>
                {
                    _snapshotTimer.Stop();
                    _transitionSnapshot?.Dispose();
                    _transitionSnapshot = null;
                };
            }
            _snapshotTimer.Stop();
            _snapshotTimer.Start();
        }

        /// <summary>WM_ERASEBKGND of an HTML frame: the transition picture, else the page background colour.</summary>
        private void EraseHtmlBackground(IntPtr hdc)
        {
            using var g = System.Drawing.Graphics.FromHdc(hdc);
            if (_transitionSnapshot != null)
            {
                g.DrawImageUnscaled(_transitionSnapshot, 0, 0);
            }
            else
            {
                var c = ((SolidColorBrush)Background).Color;
                g.Clear(System.Drawing.Color.FromArgb(c.R, c.G, c.B));
            }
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
            _transitionSnapshot?.Dispose();
            HideTransitionCover();
        }
    }
}
