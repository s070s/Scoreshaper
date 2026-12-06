using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GuitarProWizard.Core.Settings;
using Microsoft.Win32;

namespace GuitarProWizard.App;

public partial class App : Application
{
    private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const double CursorFillOpacity = 0.14;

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
        UseScoreColoursOfWindowsTheme();
        SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.BeginInvoke(UseScoreColoursOfWindowsTheme);
        base.OnStartup(e);
    }

    /// <summary>Raised after the score colours are set again (the Windows light or dark setting changed), so drawn music is drawn again.</summary>
    public static event Action? ScoreColoursChanged;

    /// <summary>
    /// The theme has no amber and no accent at 14 %, so App.xaml holds each fixed score colour for light and for dark. This
    /// copies the pair that matches the Windows light or dark setting (the one the theme follows) to the plain key and
    /// makes the accent brushes from the Windows accent colour.
    /// </summary>
    private void UseScoreColoursOfWindowsTheme()
    {
        bool isDark = WindowsAppsUseDarkTheme();
        string suffix = isDark ? "Dark" : "Light";
        Color accent = isDark ? SystemColors.AccentColorLight2 : SystemColors.AccentColorDark1;
        Resources["ScoreNoteBrush"] = Resources[$"ScoreNote{suffix}Brush"];
        Resources["ScoreStaffLineBrush"] = Resources[$"ScoreStaffLine{suffix}Brush"];
        Resources["ScoreUnsureBrush"] = Resources[$"ScoreUnsure{suffix}Brush"];
        Resources["ScorePlayingBrush"] = FrozenBrush(accent, 1);
        Resources["ScoreCursorBoxBrush"] = FrozenBrush(accent, 1);
        Resources["ScoreCursorFillBrush"] = FrozenBrush(accent, CursorFillOpacity);
        ScoreColoursChanged?.Invoke();
    }

    private static SolidColorBrush FrozenBrush(Color color, double opacity)
    {
        var brush = new SolidColorBrush(color) { Opacity = opacity };
        brush.Freeze();
        return brush;
    }

    private static bool WindowsAppsUseDarkTheme()
    {
        using RegistryKey? personalizeKey = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath);
        return personalizeKey?.GetValue("AppsUseLightTheme") is 0;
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
