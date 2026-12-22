using DeskPortals.Core.Html;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace DeskPortals.Util
{
    /// <summary>
    /// The HTA bridge (decision 2026-11-23): .hta pages in HTML frames get a stand-in for the ActiveX objects an
    /// HTA uses most, as Windows trusts a double-clicked .hta. Script (below) defines window.ActiveXObject with
    /// Scripting.FileSystemObject (FileExists, OpenTextFile for reading: ReadAll, Close), WScript.Shell (Run without
    /// waiting) and MSXML2.ServerXMLHTTP / MSXML2.XMLHTTP (no CORS limits). Other ActiveX objects throw.
    /// The page calls this host object synchronously, so a request blocks the app's UI thread until it ends.
    /// </summary>
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.AutoDual)]
    public class HtaBridge
    {
        private static readonly HttpClient Http = new()
        {
            Timeout = Timeout.InfiniteTimeSpan,
            // ServerXMLHTTP's own User-Agent, used when the page sets none (some servers refuse requests without one).
            DefaultRequestHeaders = { { "User-Agent", "Mozilla/4.0 (compatible; Win32; WinHttp.WinHttpRequest.5)" } },
        };
        private readonly Func<string?> _pageSource;
        private readonly Action<bool>? _setFrameVisible;

        /// <param name="pageSource">The frame's current page address; the bridge answers only .hta pages.</param>
        public HtaBridge(Func<string?> pageSource, Action<bool>? setFrameVisible = null)
        {
            _pageSource = pageSource;
            _setFrameVisible = setFrameVisible;
        }

        /// <summary>Lets a page hide its whole frame while it has nothing to show, and bring it back.</summary>
        public void SetFrameVisible(bool visible)
        {
            CheckHta();
            _setFrameVisible?.Invoke(visible);
        }

        public bool FileExists(string path)
        {
            CheckHta();
            return File.Exists(path);
        }

        public string ReadText(string path)
        {
            CheckHta();
            return File.ReadAllText(path);
        }

        /// <summary>WScript.Shell.Run: the first word (or quoted part) is the program, the rest its arguments.</summary>
        public int Run(string command, int windowStyle, bool wait)
        {
            CheckHta();
            // Waiting would freeze every frame (the call runs on the UI thread) until the program ends.
            if (wait) throw new NotSupportedException("WScript.Shell.Run cannot wait in a frame");
            string cmd = Environment.ExpandEnvironmentVariables(command).Trim();
            string file, args;
            if (cmd.StartsWith('"'))
            {
                int end = cmd.IndexOf('"', 1);
                file = end < 0 ? cmd.Trim('"') : cmd[1..end];
                args = end < 0 ? "" : cmd[(end + 1)..].Trim();
            }
            else
            {
                int space = cmd.IndexOf(' ');
                file = space < 0 ? cmd : cmd[..space];
                args = space < 0 ? "" : cmd[(space + 1)..].Trim();
            }
            var style = windowStyle switch
            {
                0 => ProcessWindowStyle.Hidden,
                2 or 6 or 7 => ProcessWindowStyle.Minimized,
                3 => ProcessWindowStyle.Maximized,
                _ => ProcessWindowStyle.Normal,
            };
            Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true, WindowStyle = style })?.Dispose();
            return 0;
        }

        /// <summary>One HTTP request for MSXML2.ServerXMLHTTP. Headers: a JSON array of [name, value] pairs.
        /// Returns JSON {status, statusText, text}.</summary>
        public string Request(string method, string url, string headersJson, string body, int timeoutMs)
        {
            CheckHta();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            {
                throw new ArgumentException($"Not a web address: {url}");
            }
            using var request = new HttpRequestMessage(new HttpMethod(method), uri);
            if (body.Length > 0) request.Content = new StringContent(body);
            foreach (var pair in JsonSerializer.Deserialize<string[][]>(headersJson) ?? [])
            {
                // An empty value adds no header (the page may set one as a placeholder).
                if (pair.Length != 2 || pair[1].Length == 0) continue;
                if (request.Headers.TryAddWithoutValidation(pair[0], pair[1])) continue;
                if (request.Content != null)
                {
                    request.Content.Headers.Remove(pair[0]);
                    request.Content.Headers.TryAddWithoutValidation(pair[0], pair[1]);
                }
            }
            using var cancel = new CancellationTokenSource(timeoutMs > 0 ? timeoutMs : 60000);
            using var response = Http.Send(request, cancel.Token);
            using var reader = new StreamReader(response.Content.ReadAsStream(cancel.Token));
            return JsonSerializer.Serialize(new { status = (int)response.StatusCode, statusText = response.ReasonPhrase ?? "", text = reader.ReadToEnd() });
        }

        // The host object belongs to the frame, not the page: refuse any page that is not a local .hta.
        private void CheckHta()
        {
            if (!HtmlSource.IsHta(_pageSource())) throw new UnauthorizedAccessException("Only .hta pages can use ActiveX objects");
        }

        /// <summary>Runs in every document of an HTML frame; only a top-level local .hta page gets ActiveXObject.</summary>
        public const string Script = """
            (function () {
              if (window !== window.top || location.protocol !== 'file:' || !/\.hta$/i.test(location.pathname)) return;
              var host = chrome.webview.hostObjects.sync.hta;

              window.deskportalsFrame = { setVisible: function (visible) { host.SetFrameVisible(!!visible); } };

              function TextStream(text) { this._text = text; }
              TextStream.prototype.ReadAll = function () { var t = this._text; this._text = ''; return t; };
              TextStream.prototype.Close = function () {};

              function FileSystemObject() {}
              FileSystemObject.prototype.FileExists = function (path) { return host.FileExists(String(path)); };
              FileSystemObject.prototype.OpenTextFile = function (path, mode) {
                if (mode !== undefined && mode !== 1) throw new Error('OpenTextFile can only read in a frame');
                return new TextStream(host.ReadText(String(path)));
              };

              function Shell() {}
              Shell.prototype.Run = function (command, style, wait) {
                return host.Run(String(command), style === undefined ? 1 : Number(style), !!wait);
              };

              function XmlHttp() {
                this.readyState = 0; this.status = 0; this.statusText = ''; this.responseText = '';
                this._headers = []; this._timeout = 0;
              }
              XmlHttp.prototype.open = function (method, url) {
                this._method = String(method); this._url = String(url); this._headers = []; this.readyState = 1;
              };
              XmlHttp.prototype.setRequestHeader = function (name, value) { this._headers.push([String(name), String(value)]); };
              XmlHttp.prototype.setTimeouts = function () {
                var total = 0;
                for (var i = 0; i < arguments.length; i++) if (arguments[i] > 0) total += arguments[i];
                this._timeout = total;
              };
              XmlHttp.prototype.setOption = function () {};
              XmlHttp.prototype.send = function (body) {
                var r = JSON.parse(host.Request(this._method, this._url, JSON.stringify(this._headers),
                  body == null ? '' : String(body), this._timeout));
                this.status = r.status; this.statusText = r.statusText; this.responseText = r.text; this.readyState = 4;
                if (typeof this.onreadystatechange === 'function') this.onreadystatechange();
              };

              window.ActiveXObject = function (progId) {
                var id = String(progId).toLowerCase();
                if (id === 'scripting.filesystemobject') return new FileSystemObject();
                if (id === 'wscript.shell') return new Shell();
                if (/^msxml2\.(server)?xmlhttp(\.\d\.\d)?$/.test(id)) return new XmlHttp();
                throw new Error('ActiveX object ' + progId + ' is not available in a frame');
              };
            })();
            """;
    }
}
