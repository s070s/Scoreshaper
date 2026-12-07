using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GuitarProWizard.Core.Settings;
using Microsoft.Win32;

namespace GuitarProWizard.App;

public partial class App : Application
{
    private bool isShowingProblem;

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
        // The saved look is applied when the window's settings are loaded; until then the defaults show.
        AppLook.Refresh();
        SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.BeginInvoke(AppLook.Refresh);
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
        if (isShowingProblem)
        {
            // The problem dialog itself failed: do not open another one on top of it.
            return;
        }

        bool windowIsOpen = MainWindow is { IsLoaded: true };
        if (windowIsOpen)
        {
            ShowProblemDialog(logPath);
            return;
        }

        string details = logPath.Length > 0 ? $"The details are in {CrashLog.Folder}." : "The details could not be saved.";
        MessageBox.Show($"The app could not start. {details}", ProductInfo.Name, MessageBoxButton.OK, MessageBoxImage.Error);
        Shutdown(1);
    }

    /// <summary>The problem dialog is a window too and can fail itself; then a plain system message box is the last resort.</summary>
    private void ShowProblemDialog(string logPath)
    {
        isShowingProblem = true;
        try
        {
            Dialogs.ShowUnexpectedProblem(logPath);
        }
        catch (Exception error) when (error is InvalidOperationException or System.Windows.Markup.XamlParseException or ArgumentException)
        {
            MessageBox.Show($"{ProductInfo.Name} hit a problem. Nothing in your songs was changed.", ProductInfo.Name, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            isShowingProblem = false;
        }
    }
}
