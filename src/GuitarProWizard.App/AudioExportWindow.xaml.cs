using System.ComponentModel;
using System.Windows;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>
/// The Export as audio window (File menu): the whole song or the selected bars, and a file for each track. Export… asks where to save (through the function it is given,
/// which also builds the files), then the window shows the progress line and the Cancel button becomes Stop; the sound is made on a pool thread, so the window stays alive.
/// Stop, Escape and the close button all stop the export, and a stopped export leaves no file. A problem stays in the window; a finished or stopped export closes it.
/// </summary>
public partial class AudioExportWindow : Window
{
    private readonly string bankPath;
    private readonly Func<AudioChoices, (IReadOnlyList<AudioExportItem>? Items, string Problem)> prepare;
    private Action? stopExport;

    /// <summary>What the export did (read after the window closed with Export).</summary>
    public AudioExportResult Result { get; private set; } = new([], "", false);

    public AudioExportWindow(bool hasSelection, bool hasAddedAudio, bool playsRepeats, string bankPath, Func<AudioChoices, (IReadOnlyList<AudioExportItem>? Items, string Problem)> prepare)
    {
        this.bankPath = bankPath;
        this.prepare = prepare;
        InitializeComponent();
        SelectedBarsButton.IsEnabled = hasSelection;
        WholeSongButton.ToolTip = EditorAudioExport.WholeSongTip(playsRepeats);
        RepeatsText.Text = EditorAudioExport.RepeatsNote(playsRepeats);
        RepeatsText.Visibility = playsRepeats ? Visibility.Collapsed : Visibility.Visible;
        AddedAudioText.Text = BackingAudioText.ExportNote(hasAddedAudio);
        AddedAudioText.Visibility = hasAddedAudio ? Visibility.Visible : Visibility.Collapsed;
        WindowsSoundText.Text = SoundBankFile.ExportWindowNote(SoundDevice.ChoiceOf().Engine);
        WindowsSoundText.Visibility = WindowsSoundText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // A refusal spoke of the choices as they were: All bars, Selected bars and Each track.
        ChoicePanel.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((sender, eventArgs) => ProblemText.Text = ""));
        Loaded += (sender, eventArgs) => WholeSongButton.Focus();
    }

    private bool IsRunning => stopExport is not null;

    private async void OnExportClick(object sender, RoutedEventArgs eventArgs)
    {
        var (items, problem) = prepare(new AudioChoices(SelectedBarsButton.IsChecked == true, EachTrackBox.IsChecked == true));
        ProblemText.Text = problem;
        if (items is null)
        {
            return;
        }

        using var source = new CancellationTokenSource();
        stopExport = source.Cancel;
        ShowRunning(true);
        var token = source.Token;
        void Show(string line) => _ = Dispatcher.BeginInvoke(() => ProgressText.Text = line);
        try
        {
            Result = await Task.Run(() => AudioExportJob.Run(bankPath, items, Show, token));
        }
        finally
        {
            // Also after an unexpected failure: a window that still counts as running can never be closed.
            stopExport = null;
            ShowRunning(false);
        }

        ProblemText.Text = Result.WasStopped ? "" : Result.Problem;
        if (Result.WasStopped || Result.Problem.Length == 0)
        {
            DialogResult = true;
        }
    }

    /// <summary>While the sound is made the window cannot close: Stop (or Escape, or the close button) asks the export to stop, and the window closes when it has.</summary>
    private void OnClosing(object? sender, CancelEventArgs eventArgs)
    {
        if (IsRunning)
        {
            eventArgs.Cancel = true;
            stopExport!();
            CancelButton.IsEnabled = false;
            ProgressText.Text = "Stopping…";
        }
    }

    private void ShowRunning(bool isRunning)
    {
        ChoicePanel.Visibility = isRunning ? Visibility.Collapsed : Visibility.Visible;
        ProgressText.Visibility = isRunning ? Visibility.Visible : Visibility.Collapsed;
        ProgressText.Text = isRunning ? AudioExportJob.ProgressLine(1, 1, 0) : "";
        ExportButton.IsEnabled = !isRunning;
        CancelButton.Content = isRunning ? "Stop" : "Cancel";
        CancelButton.IsEnabled = true;
    }
}
