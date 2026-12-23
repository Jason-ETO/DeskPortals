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
        // Held for the app's lifetime; a second copy of the exe cannot create it, whatever the exe is named.
        private static Mutex? _singleInstanceMutex;

        protected override void OnStartup(StartupEventArgs e)
        {
#if !DEBUG
            _singleInstanceMutex = new Mutex(true, @"Local\deskportals", out bool createdNew);
            if (!createdNew)
            {

                var dialog = new Wpf.Ui.Controls.MessageBox
                {
                    Title = "DeskPortals",
                    Content = Lang.DeskPortals_AlreadyRunning,
                };

                // Always quit after the message, whichever button closed it: a second copy that kept running
                // would read and write the same config.json as the first one.
                _ = dialog.ShowDialogAsync().Result;
                Application.Current.Shutdown();
                return;
            }
            _ = Task.Run(BundleCache.Trim);
#endif
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Critical;
            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            DeskPortals.MainWindow._controller?.FlushConfig();
            DeskPortals.MainWindow._controller?.Control?.Stop();
            DeskPortals.Util.IconCache.Shared.Flush();
            base.OnExit(e);
        }
    }

}
