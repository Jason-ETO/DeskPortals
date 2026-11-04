using DeskPortals;
using DeskPortals.Core.Control;
using DeskPortals.Util;
using System.Diagnostics;
using System.IO;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

/// <summary>Writes %APPDATA%\deskportals\state.json and serves deskportals-cli on \\.\pipe\deskportals.</summary>
public class ControlService
{
    public const string PipeName = "deskportals";
    public static readonly string StatePath = Path.Combine(InstanceController.DataFolder, "state.json");

    private readonly InstanceController _controller;
    private readonly DispatcherTimer _stateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly CancellationTokenSource _stop = new CancellationTokenSource();

    public ControlService(InstanceController controller)
    {
        _controller = controller;
        _stateTimer.Tick += (_, _) =>
        {
            _stateTimer.Stop();
            WriteState(running: true);
        };
        _controller.Errors.Changed += ScheduleState;
    }

    public void Start()
    {
        ScheduleState();
        Task.Run(async () =>
        {
            try
            {
                await PipeServer.RunAsync(PipeName, HandleRequest, _stop.Token);
            }
            catch (Exception ex)
            {
                _controller.Errors.Add($"Control pipe stopped: {ex.Message}");
            }
        });
    }

    /// <summary>Stops the pipe and writes a final state.json with running = false.</summary>
    public void Stop()
    {
        _stop.Cancel();
        _stateTimer.Stop();
        WriteState(running: false);
    }

    /// <summary>Schedules a write of state.json; changes within 500 ms are written together. Any thread.</summary>
    public void ScheduleState()
    {
        if (!_stateTimer.Dispatcher.CheckAccess())
        {
            _stateTimer.Dispatcher.InvokeAsync(ScheduleState);
            return;
        }
        _stateTimer.Stop();
        _stateTimer.Start();
    }

    private void WriteState(bool running)
    {
        try
        {
            StateStore.Save(StatePath, BuildState(running));
        }
        catch (Exception ex)
        {
            // Not added to the error log: that would schedule another write.
            Debug.WriteLine($"Writing state.json failed: {ex.Message}");
        }
    }

    private StateSnapshot BuildState(bool running)
    {
        var state = new StateSnapshot
        {
            UpdatedAt = DateTimeOffset.Now,
            App = new AppInfo
            {
                Version = typeof(ControlService).Assembly.GetName().Version?.ToString(3) ?? "",
                ProcessId = Environment.ProcessId,
                Running = running,
                WriteCommandsEnabled = _controller.Config.Settings.AllowWriteCommands,
            },
            Errors = _controller.Errors.Snapshot(),
        };
        foreach (var window in _controller._subWindows)
        {
            var i = window.Instance;
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            state.Frames.Add(new FrameState
            {
                Id = i.Id,
                Name = i.Name,
                Title = string.IsNullOrEmpty(i.TitleText) ? i.Name : i.TitleText,
                Folder = i.Folder,
                FolderMissing = i.IsFolderMissing,
                Monitor = hwnd == IntPtr.Zero ? "" : Forms.Screen.FromHandle(hwnd).DeviceName,
                X = i.PosX,
                Y = i.PosY,
                Width = i.Width,
                Height = i.Height,
                Locked = i.IsLocked,
                Minimized = i.Minimized,
            });
        }
        foreach (var screen in Forms.Screen.AllScreens)
        {
            state.Monitors.Add(new MonitorState
            {
                DeviceName = screen.DeviceName,
                Primary = screen.Primary,
                Bounds = ToRect(screen.Bounds),
                WorkArea = ToRect(screen.WorkingArea),
                Dpi = MonitorDpi(screen.Bounds),
            });
        }
        return state;
    }

    private static RectState ToRect(System.Drawing.Rectangle r) => new RectState { X = r.X, Y = r.Y, Width = r.Width, Height = r.Height };

    private static int MonitorDpi(System.Drawing.Rectangle bounds)
    {
        const uint MONITOR_DEFAULTTONEAREST = 2;
        const int MDT_EFFECTIVE_DPI = 0;
        var center = new Interop.POINT { X = bounds.X + bounds.Width / 2, Y = bounds.Y + bounds.Height / 2 };
        IntPtr monitor = Interop.MonitorFromPoint(center, MONITOR_DEFAULTTONEAREST);
        return Interop.GetDpiForMonitor(monitor, MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 ? (int)dpiX : 96;
    }

    // Runs on a pipe thread; frames are changed on the UI thread.
    private ControlResponse HandleRequest(ControlRequest request)
    {
        try
        {
            return System.Windows.Application.Current.Dispatcher.Invoke(() => Execute(request));
        }
        catch (Exception ex)
        {
            _controller.Errors.Add($"Command {request.Command} failed: {ex.Message}");
            return ControlResponse.Failure(ex.Message);
        }
    }

    private ControlResponse Execute(ControlRequest r)
    {
        if (!Commands.IsKnown(r.Command)) return ControlResponse.Failure($"Unknown command: {r.Command}");
        if (r.Command == Commands.State) return ControlResponse.Success(BuildState(running: true));
        if (!_controller.Config.Settings.AllowWriteCommands)
        {
            return ControlResponse.Failure("Write commands are off. Turn on \"Allow control commands\" in deskportals Settings.");
        }
        if (r.Command == Commands.Reload)
        {
            if (!_controller.isInitializingInstances) _controller.CheckFrameWindowsLive(true);
            return ControlResponse.Success();
        }

        var frames = _controller._subWindows.Select(w => (w.Instance.Id, w.Instance.Name)).ToList();
        var (id, error) = FrameResolver.Resolve(frames, r.Frame ?? "");
        if (id == null) return ControlResponse.Failure(error!);
        var window = _controller._subWindows.First(w => w.Instance.Id == id);

        switch (r.Command)
        {
            case Commands.Move when r.X != null && r.Y != null:
                window.MoveTo(r.X.Value, r.Y.Value);
                break;
            case Commands.Resize when r.Width > 0 && r.Height > 0:
                window.ResizeTo(r.Width!.Value, r.Height!.Value);
                break;
            case Commands.Lock:
                window.SetLocked(true);
                break;
            case Commands.Unlock:
                window.SetLocked(false);
                break;
            case Commands.Minimize:
                window.SetMinimized(true);
                break;
            case Commands.Restore:
                window.SetMinimized(false);
                break;
            default:
                return ControlResponse.Failure($"Missing or invalid values for {r.Command}.");
        }
        return ControlResponse.Success();
    }
}
