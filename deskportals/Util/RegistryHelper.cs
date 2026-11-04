using Microsoft.Win32;
using System.Diagnostics;

/// <summary>Autostart via the HKCU Run key. Settings are in config.json, not the registry.</summary>
public class RegistryHelper
{
    public void AddToAutoRun(string appName, string appPath)
    {
        try
        {
            // CreateSubKey: the Run key does not exist on every system (for example fresh CI images).
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", true))
            {
                key.SetValue(appName, appPath);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Error adding to autorun: " + ex.Message);
        }
    }

    public void RemoveFromAutoRun(string appName)
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", true)!)
            {
                key.DeleteValue(appName, false);
            }

        }
        catch (Exception ex)
        {
            Debug.WriteLine("Error removing from autorun: " + ex.Message);
        }
    }
}
