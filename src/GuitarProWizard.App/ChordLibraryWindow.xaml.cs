using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.App;

/// <summary>
/// The Chord library window (Tools, Harmony): the fingerings of a chord on the strings of the track under the cursor, from <see cref="ChordLibraryState"/>. A click on a fingering (or Enter on it)
/// writes it at the cursor, or at the roll's play line when the piano roll is on screen; Hear strums it with the track's sound. The window stays open, so the next chord can follow.
/// </summary>
public partial class ChordLibraryWindow : Window
{
    private readonly ChordLibraryState state;
    private readonly Func<byte[], string> hear;
    private bool isLoading;

    public ChordLibraryWindow(ChordLibraryState state, Func<byte[], string> hear)
    {
        this.state = state;
        this.hear = hear;
        InitializeComponent();
        isLoading = true;
        RootBox.ItemsSource = ChordLibraryState.RootChoices;
        RootBox.SelectedItem = state.RootName;
        QualityBox.ItemsSource = ChordLibraryState.QualityChoices;
        QualityBox.SelectedItem = state.QualityName;
        ShowInversions();
        isLoading = false;
        ShowRows();
        Loaded += (sender, eventArgs) => RootBox.Focus();
    }

    /// <summary>The inversions the chord has: 0 to one less than its number of tones.</summary>
    private void ShowInversions()
    {
        InversionBox.ItemsSource = Enumerable.Range(0, ChordTones.Offsets(state.Spec).Count).ToList();
        InversionBox.SelectedItem = Math.Min(state.Inversion, InversionBox.Items.Count - 1);
    }

    private void ShowRows()
    {
        SentenceText.Text = state.Sentence;
        FingeringList.ItemsSource = state.Rows;
        ProblemText.Text = "";
    }

    private void OnChordChanged(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (isLoading || RootBox.SelectedItem is not string root || QualityBox.SelectedItem is not string quality)
        {
            return;
        }

        bool isNewKind = quality != state.QualityName;
        state.RootName = root;
        state.QualityName = quality;
        if (isNewKind)
        {
            // The inversion boxes list the new kind's tones; the chord starts on its root.
            isLoading = true;
            state.Inversion = 0;
            ShowInversions();
            isLoading = false;
        }
        else if (InversionBox.SelectedItem is int inversion)
        {
            state.Inversion = inversion;
        }

        state.Refresh();
        ShowRows();
    }

    private void OnLineClick(object sender, MouseButtonEventArgs eventArgs)
    {
        if (sender is FrameworkElement { DataContext: ChordFingering fingering })
        {
            Write(fingering);
        }
    }

    private void OnListKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Enter && FingeringList.SelectedItem is ChordFingering fingering)
        {
            eventArgs.Handled = true;
            Write(fingering);
        }
    }

    private void Write(ChordFingering fingering)
    {
        var result = state.Write(fingering);
        ProblemText.Text = result.Success ? "" : result.Message;
    }

    private void OnHearClick(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is not FrameworkElement { DataContext: ChordFingering fingering })
        {
            return;
        }

        byte[]? bytes = state.HearMidi(fingering);
        ProblemText.Text = bytes is null ? "This fingering cannot be played as sound here." : hear(bytes);
    }
}
