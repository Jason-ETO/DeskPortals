using DeskPortals.Core.Html;
using DeskPortals.Util;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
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
            var color = DeskPortals.Util.Theme.IsDark ? Color.FromRgb(0x1F, 0x1F, 0x1F) : Color.FromRgb(0xFA, 0xFA, 0xFA); // the HTML frames' page tokens
            Background = new SolidColorBrush(color);
            if (_webView != null)
            {
                _webView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(color.R, color.G, color.B);
                // The page's light/dark follows the app's theme setting (Follow system leaves it to Windows).
                if (_webView.CoreWebView2 != null)
                {
                    _webView.CoreWebView2.Profile.PreferredColorScheme = DeskPortals.Util.Theme.Mode switch
                    {
                        DeskPortals.Util.Theme.Dark => CoreWebView2PreferredColorScheme.Dark,
                        DeskPortals.Util.Theme.Light => CoreWebView2PreferredColorScheme.Light,
                        _ => CoreWebView2PreferredColorScheme.Auto
                    };
                }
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
                page.Settings.AreDefaultContextMenusEnabled = true;
                // Right-click offers only what copying needs (Copy, Copy link, Select all); on anything else no menu shows.
                page.ContextMenuRequested += (_, e) =>
                {
                    var items = e.MenuItems;
                    for (int i = items.Count - 1; i >= 0; i--)
                    {
                        if (items[i].Name is not ("copy" or "selectAll" or "copyLinkLocation")) items.RemoveAt(i);
                    }
                    if (items.Count == 0) e.Handled = true;
                };
                page.Settings.AreDevToolsEnabled = false;
                page.Settings.IsStatusBarEnabled = false;
                // Links and pop-ups open in the frame; a Ctrl+click on a web link (Chromium asks for a new tab) opens
                // it in the default browser.
                page.NewWindowRequested += (_, e) =>
                {
                    e.Handled = true;
                    if ((Interop.GetAsyncKeyState(0x11) & 0x8000) != 0 // VK_CONTROL
                        && Uri.TryCreate(e.Uri, UriKind.Absolute, out var link) && (link.Scheme == Uri.UriSchemeHttp || link.Scheme == Uri.UriSchemeHttps))
                    {
                        OpenInBrowser(link);
                        return;
                    }
                    if (e.Uri.StartsWith("http", StringComparison.OrdinalIgnoreCase) || e.Uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                    {
                        page.Navigate(e.Uri);
                    }
                };
                // .hta files: shown as HTML (WebView2 would download them) with the HTA bridge (decision 2026-11-23).
                page.AddWebResourceRequestedFilter("file://*", CoreWebView2WebResourceContext.Document);
                // Yahoo's chart data (hourly rates) sends no CORS header: the app fetches it for the page and adds one.
                page.AddWebResourceRequestedFilter("https://query*.finance.yahoo.com/*", CoreWebView2WebResourceContext.All);
                page.WebResourceRequested += async (_, e) =>
                {
                    if (HtmlSource.IsAllowedWebData(e.Request.Uri) && e.Request.Method == "GET")
                    {
                        await ServeWebDataAsync(environment, e);
                        return;
                    }
                    if (!HtmlSource.IsHta(e.Request.Uri)) return;
                    try
                    {
                        var html = new MemoryStream(File.ReadAllBytes(new Uri(e.Request.Uri).LocalPath));
                        e.Response = environment.CreateWebResourceResponse(html, 200, "OK", "Content-Type: text/html");
                    }
                    catch (Exception ex)
                    {
                        MainWindow._controller?.Errors.Add($"HTML frame {Instance.Name}: reading {e.Request.Uri} failed: {ex.Message}");
                    }
                };
                page.AddHostObjectToScript("hta", new HtaBridge(() => Page?.Source, visible => SetHiddenByPage(!visible)));
                // A reloaded or changed page starts visible, so a broken page never leaves an invisible frame.
                page.NavigationStarting += (_, _) => SetHiddenByPage(false);
                await page.AddScriptToExecuteOnDocumentCreatedAsync(HtaBridge.Script);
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

        private static readonly HttpClient WebData = new()
        {
            Timeout = TimeSpan.FromSeconds(15),
            DefaultRequestHeaders = { { "User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)" } },
        };

        /// <summary>Answers a page's request for allowed web data (HtmlSource.IsAllowedWebData) with the data plus a CORS header.</summary>
        private async Task ServeWebDataAsync(CoreWebView2Environment environment, CoreWebView2WebResourceRequestedEventArgs e)
        {
            var deferral = e.GetDeferral();
            try
            {
                using var reply = await WebData.GetAsync(e.Request.Uri);
                var body = new MemoryStream(await reply.Content.ReadAsByteArrayAsync());
                e.Response = environment.CreateWebResourceResponse(body, (int)reply.StatusCode,
                    reply.ReasonPhrase ?? "", "Content-Type: application/json\r\nAccess-Control-Allow-Origin: *");
            }
            catch (Exception ex)
            {
                e.Response = environment.CreateWebResourceResponse(new MemoryStream(), 502, "Bad Gateway", "Access-Control-Allow-Origin: *");
                MainWindow._controller?.Errors.Add($"HTML frame {Instance.Name}: reading {e.Request.Uri} failed: {ex.Message}");
            }
            finally
            {
                deferral.Complete();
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

        private bool _hiddenByPage;

        private void SetHiddenByPage(bool hidden)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (hidden == _hiddenByPage) return;
                _hiddenByPage = hidden;
                ShowWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle, hidden ? 0 : 8); // SW_HIDE, SW_SHOWNA
            });
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int command);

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

        private static void OpenInBrowser(Uri link)
        {
            try
            {
                Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MainWindow._controller?.Errors.Add($"Opening {link} failed: {ex.Message}");
            }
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

        /// <summary>Ctrl+C: the page gets no keyboard, so the frame copies the page's selected text itself.</summary>
        private async void CopyPageSelection()
        {
            try
            {
                if (Page == null) return;
                var json = await Page.ExecuteScriptAsync("window.getSelection().toString()");
                var text = System.Text.Json.JsonSerializer.Deserialize<string>(json);
                if (!string.IsNullOrEmpty(text)) System.Windows.Clipboard.SetText(text);
            }
            catch (Exception ex)
            {
                MainWindow._controller?.Errors.Add($"Copying text in HTML frame {Instance.Name} failed: {ex.Message}");
            }
        }

        private async void SelectAllInPage()
        {
            try
            {
                if (Page != null) await Page.ExecuteScriptAsync("document.execCommand('selectAll')");
            }
            catch (Exception ex)
            {
                MainWindow._controller?.Errors.Add($"Selecting text in HTML frame {Instance.Name} failed: {ex.Message}");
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
        }
    }
}
