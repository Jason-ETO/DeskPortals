using DeskPortals.Properties;
using Microsoft.Win32;
using System.Diagnostics;
using System.Windows;
using Application = System.Windows.Application;

namespace DeskPortals
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
#if !DEBUG
            if (Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName).Length > 1)
            {

                var dialog = new Wpf.Ui.Controls.MessageBox
                {
                    Title = "deskportals",
                    Content = Lang.DeskPortals_AlreadyRunning,
                };

                var result = dialog.ShowDialogAsync();

                if (result.Result == Wpf.Ui.Controls.MessageBoxResult.None)
                {
                    Application.Current.Shutdown();
                }
            }
#endif
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Critical;
            base.OnStartup(e);
        }
    }

}
