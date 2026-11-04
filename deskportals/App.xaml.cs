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

        protected override void OnExit(ExitEventArgs e)
        {
            DeskPortals.MainWindow._controller?.FlushConfig();
            DeskPortals.MainWindow._controller?.Control?.Stop();
            base.OnExit(e);
        }
    }

}
