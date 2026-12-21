using DeskPortals;
using DeskPortals.Core.Control;
using DeskPortals.Core.Monitors;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;

/// <summary>Writes state.json in the data folder (InstanceController.DataFolder) and serves deskportals-cli on \\.\pipe\deskportals.</summary>
public class ControlService
{
    public const string PipeName = "deskportals";
    public static string StatePath => Path.Combine(InstanceController.DataFolder, "state.json");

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
        var monitors = MonitorService.GetMonitors();
        foreach (var window in _controller._subWindows)
        {
            var i = window.Instance;
            var rect = MonitorService.GetRect(window);
            state.Frames.Add(new FrameState
            {
                Id = i.Id,
                Kind = i.Kind,
                Name = i.Name,
                Title = string.IsNullOrEmpty(i.TitleText) ? i.Name : i.TitleText,
                Folder = i.Folder,
                Source = i.Source,
                FolderMissing = i.IsFolderMissing,
                Monitor = rect == null ? "" : Placement.MonitorAt(rect, monitors)?.Id ?? "",
                AssignedMonitor = i.MonitorAssignment?.Id ?? "",
                Parked = i.Parked,
                OffsetX = i.OffsetX,
                OffsetY = i.OffsetY,
                X = i.PosX,
                Y = i.PosY,
                Width = i.Width,
                Height = i.Height,
                Locked = i.IsLocked,
                Minimized = i.Minimized,
                LastLoad = window.LastLoad,
            });
        }
        foreach (var m in monitors)
        {
            state.Monitors.Add(new MonitorState
            {
                Id = m.Id,
                Name = m.Name,
                DeviceName = m.GdiName,
                Primary = m.Primary,
                Bounds = m.Bounds,
                WorkArea = m.WorkArea,
                Dpi = m.Dpi,
            });
        }
        return state;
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
        // Not behind the setting: any process of this user can end the app anyway, and only this way does the tray icon go.
        if (r.Command == Commands.Quit)
        {
            var app = System.Windows.Application.Current;
            // After the reply has been sent.
            app.Dispatcher.BeginInvoke(() => app.Windows.OfType<MainWindow>().First().Quit(), System.Windows.Threading.DispatcherPriority.Background);
            return ControlResponse.Success();
        }
        if (!_controller.Config.Settings.AllowWriteCommands)
        {
            return ControlResponse.Failure("Write commands are off. Turn on \"Allow control commands\" in DeskPortals Settings.");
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
            case Commands.Move when r.X != null && r.Y != null && r.Monitor != null:
                var (monitor, monitorError) = MonitorResolver.Resolve(MonitorService.GetMonitors(), r.Monitor);
                if (monitor == null) return ControlResponse.Failure(monitorError!);
                _controller.Monitors.AssignTo(window, monitor, r.X.Value, r.Y.Value);
                break;
            case Commands.Move when r.X != null && r.Y != null:
                if (!CentreOnAnyMonitor(window, r.X.Value, r.Y.Value))
                {
                    return ControlResponse.Failure(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                        $"{r.X} {r.Y} puts the frame's centre off every monitor. Nothing moved."));
                }
                window.MoveTo(r.X.Value, r.Y.Value);
                _controller.Monitors.AssignFromPosition(window);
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

    // x/y are desktop DIPs as in DeskPortalsWindow.MoveTo: physical pixels divided by the window's DPI scale.
    private static bool CentreOnAnyMonitor(DeskPortalsWindow window, double x, double y)
    {
        var rect = MonitorService.GetRect(window);
        if (rect == null) return true;
        double scale = DeskPortals.Util.Interop.GetDpiForWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle) / 96.0;
        var target = new RectState { X = (int)Math.Round(x * scale), Y = (int)Math.Round(y * scale), Width = rect.Width, Height = rect.Height };
        return Placement.CentreOnAnyMonitor(target, MonitorService.GetMonitors());
    }
}
