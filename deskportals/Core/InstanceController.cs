using DeskPortals;
using DeskPortals.Core.Config;
using DeskPortals.Core.Control;
using System.Diagnostics;
using System.IO;
using System.Windows.Interop;
using System.Windows.Threading;

public class InstanceController
{
    private static readonly string AppDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "deskportals");
    /// <summary>The folder of deskportals.exe, or %APPDATA%\deskportals when that folder is read-only.</summary>
    public static string DataFolder { get; private set; } = AppDataFolder;
    public static string ConfigPath => Path.Combine(DataFolder, "config.json");
    public static string ShortcutsFolder => Path.Combine(DataFolder, "shortcuts");
    public AppConfig Config = new AppConfig();
    private readonly DispatcherTimer _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _readOnly;

    /// <summary>Recent errors, shown in state.json.</summary>
    public readonly ErrorLog Errors = new ErrorLog();

    /// <summary>Import and config.json problems found at startup; shown to the user once.</summary>
    public readonly List<string> StartupProblems = new List<string>();

    public ControlService? Control;
    public readonly MonitorService Monitors;
    public bool isInitializingInstances = false;
    public List<Instance> Instances = new List<Instance>();
    public RegistryHelper reg = new RegistryHelper();
    public List<DeskPortalsWindow> _subWindows = new List<DeskPortalsWindow>();
    public List<IntPtr> _subWindowsPtr = new List<IntPtr>();
    private bool Visible = true;

    public InstanceController()
    {
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            WriteConfig();
        };
        Monitors = new MonitorService(this);
        LoadConfig();
    }

    /// <summary>Picks the data folder and moves the data from %APPDATA%\deskportals there once.</summary>
    private void ChooseDataFolder()
    {
        string exeFolder = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        string folder = DataLocation.Choose(exeFolder, AppDataFolder, IsWritable);
        try
        {
            if (DataLocation.Migrate(AppDataFolder, folder, out string? cleanupError) && cleanupError != null)
            {
                Errors.Add(cleanupError);
            }
            DataFolder = folder;
        }
        catch (Exception ex)
        {
            ReportStartupProblem($"Moving the settings from {AppDataFolder} to {folder} failed: {ex.Message} " +
                $"DeskPortals uses {AppDataFolder} this session and tries again at the next start.");
        }
        DeskPortals.Util.IconCache.Shared.Open(DataFolder);
    }

    private static bool IsWritable(string folder)
    {
        try
        {
            using (File.Create(Path.Combine(folder, $".write-test-{Guid.NewGuid():N}"), 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void LoadConfig()
    {
        ChooseDataFolder();
        if (!File.Exists(ConfigPath))
        {
            try
            {
                DeskFrameImport.Run(ConfigPath, ShortcutsFolder);
            }
            catch (Exception ex)
            {
                // The DeskFrame registry key is only deleted after a successful import. Do not write
                // config.json this session, so the import is tried again on the next start.
                ReportStartupProblem($"Importing the DeskFrame settings failed: {ex.Message} The DeskFrame registry settings were kept. " +
                    "DeskPortals will try again at the next start and does not save changes until then.");
                _readOnly = true;
            }
        }
        try
        {
            Config = ConfigStore.Load(ConfigPath) ?? new AppConfig();
        }
        catch (InvalidDataException ex)
        {
            Config = new AppConfig();
            string badPath = $"{ConfigPath}.bad-{DateTime.Now:yyyyMMdd-HHmmss}";
            try
            {
                File.Move(ConfigPath, badPath);
                ReportStartupProblem($"{ex.Message} It was renamed to {Path.GetFileName(badPath)} and DeskPortals started with empty settings.");
            }
            catch (Exception moveEx)
            {
                ReportStartupProblem($"{ex.Message} It could not be renamed ({moveEx.Message}), so DeskPortals does not save changes this session.");
                _readOnly = true;
            }
        }
        catch (Exception ex)
        {
            // Unreadable (for example locked): run with defaults and do not overwrite it.
            ReportStartupProblem($"Could not read config.json: {ex.Message} DeskPortals started with empty settings and does not save changes this session.");
            Config = new AppConfig();
            _readOnly = true;
        }
    }

    private void ReportStartupProblem(string message)
    {
        StartupProblems.Add(message);
        Errors.Add(message);
    }

    /// <summary>Schedules a write of config.json (and state.json); changes within 500 ms are written together. Any thread.</summary>
    public void SaveConfig()
    {
        if (!_saveTimer.Dispatcher.CheckAccess())
        {
            _saveTimer.Dispatcher.InvokeAsync(SaveConfig);
            return;
        }
        _saveTimer.Stop();
        _saveTimer.Start();
        Control?.ScheduleState();
    }

    /// <summary>Writes a scheduled save now.</summary>
    public void FlushConfig()
    {
        if (!_saveTimer.IsEnabled) return;
        _saveTimer.Stop();
        WriteConfig();
    }

    private void WriteConfig()
    {
        if (_readOnly) return;
        Config.Frames = Instances
            .Where(i => !i.SettingDefault && !string.IsNullOrEmpty(i.Name) && i.Name != "empty" && i.Folder != null)
            .Select(i => i.ToConfig())
            .ToList();
        try
        {
            ConfigStore.Save(ConfigPath, Config);
        }
        catch (Exception ex)
        {
            Errors.Add($"Writing config.json failed: {ex.Message}");
        }
    }

    private void InitDetails()
    {
        if (Config.Settings.BlurBackground != null)
        {
            ChangeBlur(Config.Settings.BlurBackground.Value);
        }
    }
    public void AddInstance()
    {
        var existingEmptyInstance = Instances.FirstOrDefault(instance => instance.Name == "empty");

        if (existingEmptyInstance != null)
        {
            Instances.Remove(existingEmptyInstance);
        }

        Instances.Add(new Instance("empty", false));
        var subWindow = new DeskPortalsWindow(Instances.Last());
        subWindow.ChangeBackgroundOpacity(Instances.Last().Opacity);
        _subWindows.Add(subWindow);
        subWindow.Show();
        _subWindowsPtr.Add(new WindowInteropHelper(subWindow).Handle);
        InitDetails();
    }
    /// <summary>Adds an HTML frame (tray menu) that shows the given file or URL (decision 2026-11-23).</summary>
    public void AddHtmlFrame(string source, string uri)
    {
        var instance = new Instance("empty", false) { Kind = FrameKind.Html, Folder = "", Source = source };
        instance.Name = DeskPortals.Core.Html.HtmlSource.DisplayName(uri);
        instance.Width = 400;
        instance.Height = 300;
        Instances.Add(instance);
        var subWindow = new DeskPortalsWindow(instance);
        subWindow.ChangeBackgroundOpacity(instance.Opacity);
        _subWindows.Add(subWindow);
        subWindow.Show();
        _subWindowsPtr.Add(new WindowInteropHelper(subWindow).Handle);
        InitDetails();
        Monitors.AssignFromPosition(subWindow);
        SaveConfig();
    }
    public void RemoveInstance(Instance instance, DeskPortalsWindow window)
    {
        Instances.Remove(instance);
        _subWindows.Remove(window);
        SaveConfig();
    }
    public void ChangeBlur(bool toBlur)
    {
        foreach (DeskPortalsWindow window in _subWindows)
        {
            window.BackgroundType(toBlur);
        }
    }

    public void ChangeBackgroundOpacity(int num)
    {
        foreach (DeskPortalsWindow window in _subWindows)
        {
            window.ChangeBackgroundOpacity(num);
        }
    }
    public void CheckFrameWindowsLive(bool forceFullReload = false)
    {
        int closedCount = 0;
        foreach (var window in _subWindows)
        {
            if (new WindowInteropHelper(window).Handle == IntPtr.Zero) closedCount++;
        }
        if (forceFullReload || (_subWindows.Count != 0 && !isInitializingInstances))
        {
            if (forceFullReload || closedCount == _subWindows.Count)
            {
                FlushConfig();
                foreach (var window in _subWindows)
                {
                    window.Close();
                }
                _subWindows.Clear();
                _subWindowsPtr.Clear();
                Instances.Clear();
                InitInstances();
            }
            if (closedCount != _subWindows.Count)
            {
                foreach (var window in _subWindows)
                {
                    window.AdjustPosition();
                }
            }
        }
    }
    public void ChangeVisibility()
    {
        if (Visible)
        {
            foreach (var window in _subWindows)
            {
                window.Hide();
            }
            Visible = false;
        }
        else
        {
            foreach (var window in _subWindows)
            {
                window.Show();
            }
            Visible = true;
        }
    }
    public void InitInstances()
    {
        isInitializingInstances = true;
        Debug.WriteLine("Init...");
        try
        {
            foreach (var frame in Config.Frames)
            {
                Instance temp = Instance.FromConfig(frame);
                if (!temp.IsHtml && !Path.Exists(temp.Folder))
                {
                    temp.IsFolderMissing = true;
                }
                Instances.Add(temp);
            }
            Debug.WriteLine("Showing windows...");
            foreach (var Instance in Instances)
            {
                var subWindow = new DeskPortalsWindow(Instance);
                _subWindows.Add(subWindow);
                subWindow.ChangeBackgroundOpacity(Instance.Opacity);
                subWindow.Show();
                _subWindowsPtr.Add(new WindowInteropHelper(subWindow).Handle);
                InitDetails();
            }
            foreach (var window in _subWindows)
            {
                window.HandleWindowMove(true);
                if (window.WonRight != null)
                {
                    window.WonRight.HandleWindowMove(false);
                }
                if (window.WonLeft != null)
                {
                    window.WonLeft.HandleWindowMove(false);
                }
            }
            if (Instances.Count == 0)
            {
                AddInstance();
            }
            Debug.WriteLine("Showing windows DONE");
        }
        catch (Exception ex)
        {
            Errors.Add($"Loading frames failed: {ex.Message}");
        }
        isInitializingInstances = false;
        Monitors.PlaceAll();
        Control?.ScheduleState();
    }
}