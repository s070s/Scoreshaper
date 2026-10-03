using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace GuitarProWizard.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Graphics-card drawing showed blank/black areas on some machines; software drawing is plenty for this window.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        base.OnStartup(e);
    }
}
