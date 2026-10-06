using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Graphics-card drawing showed blank/black areas on some machines; software drawing is plenty for this window.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        DispatcherUnhandledException += OnUnexpectedError;
        // Problems on background threads cannot be shown or survived, but their details are saved before the app ends.
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            CrashLog.Write((Exception)eventArgs.ExceptionObject, "background work (the app had to close)");
        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
        {
            CrashLog.Write(eventArgs.Exception, "background task");
            eventArgs.SetObserved();
        };
        base.OnStartup(e);
    }

    /// <summary>
    /// Last safety net for the window: an unexpected problem is shown, and the app stays open. A problem before the
    /// window could open is shown too, and then the app ends, so it never keeps running without a window.
    /// </summary>
    private void OnUnexpectedError(object sender, DispatcherUnhandledExceptionEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        string logPath = CrashLog.Write(eventArgs.Exception, "window");
        string details = logPath.Length > 0 ? $"\n\nThe details are saved in {logPath}" : "";
        bool windowIsOpen = MainWindow is { IsLoaded: true };
        if (windowIsOpen)
        {
            Dialogs.ShowProblem($"Something went wrong, but the app is still running.\n\n{eventArgs.Exception.Message}{details}");
            return;
        }

        MessageBox.Show($"The app could not start.\n\n{eventArgs.Exception.Message}{details}", ProductInfo.Name, MessageBoxButton.OK, MessageBoxImage.Error);
        Shutdown(1);
    }
}
