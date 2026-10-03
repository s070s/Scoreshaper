using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace GuitarProWizard.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Graphics-card drawing showed blank/black areas on some machines; software drawing is plenty for this window.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        DispatcherUnhandledException += OnUnexpectedError;
        base.OnStartup(e);
    }

    /// <summary>Last safety net for the window: an unexpected problem is shown, and the app stays open.</summary>
    private void OnUnexpectedError(object sender, DispatcherUnhandledExceptionEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        Dialogs.ShowProblem($"Something went wrong, but the app is still running.\n\n{eventArgs.Exception.Message}");
    }
}
