using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using AlphaTab.Model;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App;

/// <summary>
/// The Sound list: every General MIDI sound in its family (Drums on top for a new track), a Find box that narrows it as Find a song does, and a click on a line plays
/// a short chord with that sound. Add track also asks the new track's name (it follows the sound until the musician types one) and, for a guitar or bass, its tuning.
/// The Sound line of one track's menu opens the same window for that track: no name, tuning or Drums, and the chord is on the track's middle note.
/// </summary>
public partial class AddTrackWindow : Window, IDisposable
{
    private readonly Score score;
    private readonly Track? soundOf;
    private readonly SongPlayer player = new() { LogsPlays = false };
    private bool isNameTyped;
    private bool isSettingName;

    /// <summary>The Add track window (<paramref name="soundOf"/> null), or the Sound window of that track.</summary>
    public AddTrackWindow(Score score, Track? soundOf = null)
    {
        this.score = score;
        this.soundOf = soundOf;
        InitializeComponent();
        player.Finished += _ => player.Stop();
        Closed += (sender, eventArgs) => Dispose();
        if (soundOf is not null)
        {
            Title = "Sound";
            NamePanel.Visibility = Visibility.Collapsed;
            // The tuning is for a new track only; the Sound window changes the sound and keeps the strings, so its tuning list stayed empty.
            TuningPanel.Visibility = Visibility.Collapsed;
            OkButton.Content = "Change";
            AutomationProperties.SetName(OkButton, "Change");
        }

        int program = soundOf is null ? AddTrackChoices.DefaultProgram : (int)soundOf.PlaybackInfo.Program;
        ShowLines(AddTrackChoices.Lines(IsNewTrack).FirstOrDefault(line => line.Choice.Family != InstrumentFamily.Drums && line.Choice.Program == program));
        Loaded += (sender, eventArgs) => FindBox.Focus();
    }

    private bool IsNewTrack => soundOf is null;

    /// <summary>The track to add once the musician pressed Add; null after Cancel (and in the Sound window).</summary>
    public AddTrackCommand? Command { get; private set; }

    /// <summary>The General MIDI program chosen in the Sound window once the musician pressed Change; null after Cancel (and in the Add track window).</summary>
    public int? SoundProgram { get; private set; }

    private SoundLine? Selected => SoundList.SelectedItem as SoundLine;

    /// <summary>Stops a chord that is still sounding and deletes its temporary MIDI.</summary>
    public void Dispose()
    {
        player.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Shows the lines with the Find text in their name, keeping <paramref name="select"/> (or else the line that was selected, or else the first line) selected.</summary>
    private void ShowLines(SoundLine? select)
    {
        var keep = select ?? Selected;
        var lines = AddTrackChoices.Matching(IsNewTrack, FindBox.Text).ToList();
        var view = new ListCollectionView(lines);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SoundLine.Group)));
        SoundList.ItemsSource = view;
        ProblemText.Text = lines.Count == 0 ? $"No sound matches \"{FindBox.Text.Trim()}\"." : "";
        SoundList.SelectedItem = lines.FirstOrDefault(line => line == keep) ?? lines.FirstOrDefault();
        if (SoundList.SelectedItem is not null)
        {
            SoundList.ScrollIntoView(SoundList.SelectedItem);
        }
    }

    private void OnFindChanged(object sender, TextChangedEventArgs eventArgs)
    {
        if (IsInitialized && SoundList is not null)
        {
            ShowLines(null);
        }
    }

    /// <summary>A click on a line plays the chord with its sound (no sound while the mouse is only over it).</summary>
    private void OnLineClick(object sender, MouseButtonEventArgs eventArgs) => PlayLine(sender);

    /// <summary>Space on a line plays it too, so a sound can be heard without the mouse.</summary>
    private void OnLineKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key != Key.Space)
        {
            return;
        }

        eventArgs.Handled = true;
        PlayLine(sender);
    }

    private void PlayLine(object sender)
    {
        if (sender is not ListBoxItem { DataContext: SoundLine line })
        {
            return;
        }

        byte[]? bytes = AddTrackChoices.PreviewMidi(soundOf, line.Choice);
        if (bytes is not null)
        {
            player.Play(SoundTimeline.From(bytes), TimeSpan.Zero, []);
        }
    }

    private void OnSoundChanged(object sender, SelectionChangedEventArgs eventArgs)
    {
        // A chosen sound answers the red line; an empty list keeps the sentence that no sound matches.
        if (Selected is not null)
        {
            ProblemText.Text = "";
        }

        if (!IsNewTrack || Selected?.Choice is not { } instrument)
        {
            return;
        }

        var tunings = AddTrackChoices.TuningsFor(instrument.Family);
        var chosen = TuningBox.SelectedItem as TuningChoice;
        TuningBox.ItemsSource = tunings;
        TuningBox.SelectedIndex = AddTrackChoices.IndexOfTuning(tunings, chosen);
        TuningPanel.Visibility = tunings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!isNameTyped)
        {
            isSettingName = true;
            NameBox.Text = AddTrackChoices.FreeName(score, instrument.Name);
            isSettingName = false;
        }
    }

    private void OnNameChanged(object sender, TextChangedEventArgs eventArgs)
    {
        if (!isSettingName)
        {
            isNameTyped = NameBox.Text.Trim().Length > 0;
            ProblemText.Text = "";
        }
    }

    private void OnOkClick(object sender, RoutedEventArgs eventArgs)
    {
        if (Selected?.Choice is not { } instrument)
        {
            ProblemText.Text = "Choose a sound from the list.";
            return;
        }

        if (!IsNewTrack)
        {
            SoundProgram = instrument.Program;
            DialogResult = true;
            return;
        }

        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            ProblemText.Text = "Give the track a name.";
            return;
        }

        var tuning = TuningBox.SelectedItem as TuningChoice;
        Command = new AddTrackCommand(instrument.Family, instrument.Program, NameBox.Text.Trim(), tuning?.LowToHigh);
        DialogResult = true;
    }
}
