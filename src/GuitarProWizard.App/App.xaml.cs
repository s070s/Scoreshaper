using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using Microsoft.Win32;

#if DEMO
// The file details of the exe say which edition was built (release/make-release.ps1 checks them).
[assembly: System.Reflection.AssemblyDescription(ProductInfo.DemoFileNote)]
#endif

namespace GuitarProWizard.App;

public partial class App : Application
{
    // The page and large-step buttons of scroll bars and sliders are parts of the framework's templates without a name.
    private static readonly Dictionary<ICommand, string> PartButtonNames = new()
    {
        [ScrollBar.PageUpCommand] = "Page up",
        [ScrollBar.PageDownCommand] = "Page down",
        [ScrollBar.PageLeftCommand] = "Page left",
        [ScrollBar.PageRightCommand] = "Page right",
        [Slider.DecreaseLarge] = "Less",
        [Slider.IncreaseLarge] = "More",
    };

    // One name for Full and Demo: both use the same settings folder.
    private const string OneWindowName = @"Local\" + ProductInfo.Name + "-one-window";
    private const int AnyProcess = -1;
    private static readonly TimeSpan ClosingWait = TimeSpan.FromSeconds(3);

    private OneWindow? oneWindow;
    private bool isShowingProblem;

    /// <summary>The sound stops and Windows' MIDI output is let go when the app closes.</summary>
    protected override void OnExit(ExitEventArgs e)
    {
        MidiInputHub.Close();
        SoundDevice.Close();
        PerfLog.MemoryMark("app closing");
        oneWindow?.Dispose();
        base.OnExit(e);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        PerfLog.StartupMark("app starting");
        // Windows lets only the program just started bring a window forward, so it passes that right on to the open one.
        AllowSetForegroundWindow(AnyProcess);
        oneWindow = OneWindow.TryTake(OneWindowName, ClosingWait);
        if (oneWindow is null)
        {
            // Ends here: Shutdown would still open the main window, which reads the settings and offers the backup copies.
            Environment.Exit(0);
        }

        oneWindow.WhenAskedToShow(() => Dispatcher.BeginInvoke(ComeForward));
        // Graphics-card drawing showed blank/black areas on some machines; software drawing is plenty for this window.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        DispatcherUnhandledException += OnUnexpectedError;
        // Problems on background threads cannot be shown or survived, but their details are saved before the app ends.
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            CrashLog.Write((Exception)eventArgs.ExceptionObject, CrashLog.BackgroundCloseWhere);
        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
        {
            CrashLog.Write(eventArgs.Exception, "background task");
            eventArgs.SetObserved();
        };
        // The saved look is applied when the window's settings are loaded; until then the defaults show.
        AppLook.Refresh();
        // "My scales": every scale list offers the saved scales after the built-in ones.
        ScaleCatalog.UseCustomScales(new CustomScaleStore());
        // The size change, not Loaded: a class handler for Loaded is never called (measured), and a part button is sized when it is drawn.
        EventManager.RegisterClassHandler(typeof(RepeatButton), FrameworkElement.SizeChangedEvent, new RoutedEventHandler(NamePartButton));
        SecondPressGuard.Register();
        SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.BeginInvoke(AppLook.Refresh);
        // A sign key is shown with its character, not with the name of its place.
        KeyCharacters.OfKeyboard = KeyboardCharacters.Of;
        base.OnStartup(e);
        // Once the first window has been drawn and the app is idle; the first song then does not pay for them.
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, StartWarmUps);
    }

    /// <summary>A second start of ScoreShaper shows this window instead.</summary>
    private void ComeForward()
    {
        if (MainWindow is not { } window)
        {
            return;
        }

        if (window.WindowState == WindowState.Minimized)
        {
            SystemCommands.RestoreWindow(window);
        }

        window.Activate();
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    /// <summary>
    /// alphaTab's shared tables are filled by the static constructors of ScoreReader (an import, an export and a MIDI write of a small song) and
    /// SheetRenderer (a small drawing); together about 1 s, which the first opened song of a session paid for. They run here on a pool thread, in the
    /// order SheetRenderer needs (it uses ScoreReader), so a song opened meanwhile only waits for what is still running, and never in a cycle.
    /// The sound output is opened beside them on its own thread.
    /// </summary>
    private static void StartWarmUps()
    {
        Task.Run(() =>
        {
            RuntimeHelpers.RunClassConstructor(typeof(ScoreReader).TypeHandle);
            RuntimeHelpers.RunClassConstructor(typeof(SheetRenderer).TypeHandle);
        });
        // Windows' MIDI output opens in about 400 ms; opened here, the first Play does not wait for it (as MidiInputHub does for a keyboard).
        Task.Run(() => SoundDevice.IsAvailable);
    }

    /// <summary>A screen reader says the name of a button; a scroll bar's or slider's own page buttons get one here, so none is read as just "button".</summary>
    private static void NamePartButton(object sender, RoutedEventArgs eventArgs)
    {
        var button = (RepeatButton)sender;
        if (AutomationProperties.GetName(button).Length == 0 && button.Command is { } command && PartButtonNames.TryGetValue(command, out string? name))
        {
            AutomationProperties.SetName(button, name);
        }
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
            MessageBox.Show($"{ProductInfo.Name} hit a problem. {Dialogs.StillRunningText()}", ProductInfo.Name, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            isShowingProblem = false;
        }
    }
}
