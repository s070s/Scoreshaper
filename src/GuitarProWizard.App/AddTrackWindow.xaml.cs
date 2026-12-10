using System.Windows;
using System.Windows.Controls;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// Asks what a new track is: its instrument (every General MIDI sound, the short list and Drums on top), its name and, for a
/// guitar or bass, its tuning. The name follows the instrument until the musician types one of their own.
/// </summary>
public partial class AddTrackWindow : Window
{
    private readonly Score score;
    private bool isNameTyped;
    private bool isSettingName;

    public AddTrackWindow(Score score)
    {
        this.score = score;
        InitializeComponent();
        InstrumentBox.ItemsSource = AddTrackChoices.InstrumentNames;
        InstrumentBox.SelectedIndex = 0;
        Loaded += (sender, eventArgs) => InstrumentBox.Focus();
    }

    /// <summary>The track to add once the musician pressed Add; null after Cancel.</summary>
    public AddTrackCommand? Command { get; private set; }

    private InstrumentChoice? Instrument => InstrumentBox.SelectedItem is string name ? AddTrackChoices.Find(name) : null;

    private void OnInstrumentChanged(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (Instrument is not { } instrument)
        {
            return;
        }

        var tunings = AddTrackChoices.TuningsFor(instrument.Family);
        TuningBox.ItemsSource = tunings;
        TuningBox.SelectedIndex = tunings.Count > 0 ? 0 : -1;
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
        }
    }

    private void OnAddClick(object sender, RoutedEventArgs eventArgs)
    {
        if (Instrument is not { } instrument)
        {
            ProblemText.Text = "Choose an instrument from the list.";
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
