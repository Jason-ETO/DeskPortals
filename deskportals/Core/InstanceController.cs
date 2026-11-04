using DeskPortals;
using DeskPortals.Core.Config;
using System.Diagnostics;
using System.IO;
using System.Windows.Interop;
using System.Windows.Threading;

public class InstanceController
{
    public static readonly string DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "deskportals");
    public static readonly string ConfigPath = Path.Combine(DataFolder, "config.json");
    public static readonly string ShortcutsFolder = Path.Combine(DataFolder, "shortcuts");
    public AppConfig Config = new AppConfig();
    private readonly DispatcherTimer _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _readOnly;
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
        LoadConfig();
    }

    private void LoadConfig()
    {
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
                Debug.WriteLine($"DeskFrame import failed: {ex.Message}");
                _readOnly = true;
            }
        }
        try
        {
            Config = ConfigStore.Load(ConfigPath) ?? new AppConfig();
        }
        catch (InvalidDataException ex)
        {
            Debug.WriteLine($"Invalid config.json, starting with a new one: {ex.Message}");
            Config = new AppConfig();
            try
            {
                File.Move(ConfigPath, $"{ConfigPath}.bad-{DateTime.Now:yyyyMMdd-HHmmss}");
            }
            catch (Exception moveEx)
            {
                Debug.WriteLine($"Could not set aside config.json: {moveEx.Message}");
                _readOnly = true;
            }
        }
        catch (Exception ex)
        {
            // Unreadable (for example locked): run with defaults and do not overwrite it.
            Debug.WriteLine($"Could not read config.json: {ex.Message}");
            Config = new AppConfig();
            _readOnly = true;
        }
    }

    /// <summary>Schedules a write of config.json; changes within 500 ms are written together.</summary>
    public void SaveConfig()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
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
            Debug.WriteLine($"Writing config.json failed: {ex.Message}");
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
                if (!Path.Exists(temp.Folder))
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
            Debug.WriteLine($"ERROR loading frames: {ex.Message}");
        }
        isInitializingInstances = false;
    }
}