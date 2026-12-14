using AlphaTab.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The fretboard and keyboard pane under the music: what the two controls draw (the fretboard of the cursor's track, the keyboard, the notes under the cursor,
/// the scale and chord marks) and what a click does. The rules are in Core (Fretboard, PianoKeyboard, PaneHighlight, PaneEntry); this class only holds the
/// choices of the drop-downs and passes clicks on. "Song key" is read from the song when the pane is shown, when it is chosen and when another song opens,
/// not after every edit (it reads the whole song).
/// </summary>
/// <param name="runEdit">Runs an edit of the open song and shows it (a click on the board or the keyboard).</param>
/// <param name="step">The Previous beat and Next beat buttons: the cursor goes this many beats on.</param>
public sealed partial class FretboardPaneViewModel(Action<Func<EditorScreen, EditResult>> runEdit, Action<int> step) : ObservableObject
{
    private Score? score;
    private Score? songKeyRead;
    private ScaleChoice songScale = new(ScaleTable.All[0], 0);
    private Staff? shownStaff;

    /// <summary>A copy each time, so <see cref="RefreshScaleChoices"/> shows scales saved or deleted in My scales.</summary>
    public IReadOnlyList<string> ScaleChoices => [.. PaneHighlight.ScaleChoices];

    /// <summary>My scales changed: the Scale list is read again.</summary>
    public void RefreshScaleChoices() => OnPropertyChanged(nameof(ScaleChoices));

    public IReadOnlyList<string> ChordChoices => PaneHighlight.ChordChoices;

    public IReadOnlyList<string> RootChoices => PaneHighlight.RootChoices;

    /// <summary>The fretboard of the cursor's track; null for a track without strings (the keyboard still shows).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoBoard))]
    private Fretboard? board;

    [ObservableProperty]
    private PianoKeyboard? piano;

    [ObservableProperty]
    private IReadOnlyList<FretSpot> notes = [];

    [ObservableProperty]
    private IReadOnlyList<int> pitches = [];

    [ObservableProperty]
    private PaneHighlight highlight = PaneHighlight.None;

    [ObservableProperty]
    private string scaleName = PaneHighlight.Off;

    [ObservableProperty]
    private string scaleRoot = PaneHighlight.RootChoices[0];

    [ObservableProperty]
    private string chordName = PaneHighlight.Off;

    [ObservableProperty]
    private string chordRoot = PaneHighlight.RootChoices[0];

    public bool HasNoBoard => Board is null;

    /// <summary>Shows the song under the cursor: the board and keyboard of its track, its notes and the marks. A null screen (no song) empties the pane.</summary>
    public void Refresh(EditorScreen? screen)
    {
        score = screen?.Score;
        if (screen is null)
        {
            shownStaff = null;
            Board = null;
            Piano = null;
            Notes = [];
            Pitches = [];
            Highlight = PaneHighlight.None;
            return;
        }

        var staff = screen.Score.Tracks[screen.Cursor.Track].Staves[0];
        if (staff != shownStaff)
        {
            shownStaff = staff;
            Board = Fretboard.Of(staff);
            Piano = PianoKeyboard.ForStaff(staff);
        }

        Notes = PaneNotes.SpotsAtCursor(screen);
        Pitches = PaneNotes.PitchesAtCursor(screen);
        RebuildHighlight();
    }

    /// <summary>The pane was shown: "Song key" is read again, as the song may have changed while it was hidden.</summary>
    public void ReadSongKeyAgain() => songKeyRead = null;

    public void ClickSpot(FretSpot spot) => runEdit(screen => PaneEntry.ToggleSpot(screen, spot));

    public void ClickKey(int pitch) => runEdit(screen => PaneEntry.TogglePitch(screen, pitch));

    [RelayCommand]
    private void PreviousStep() => step(-1);

    [RelayCommand]
    private void NextStep() => step(1);

    partial void OnScaleNameChanged(string value)
    {
        songKeyRead = null;
        RebuildHighlight();
    }

    partial void OnScaleRootChanged(string value) => RebuildHighlight();

    partial void OnChordNameChanged(string value) => RebuildHighlight();

    partial void OnChordRootChanged(string value) => RebuildHighlight();

    private void RebuildHighlight()
    {
        if (score is null)
        {
            return;
        }

        if (ScaleName == PaneHighlight.SongKey && songKeyRead != score)
        {
            songScale = PaneHighlight.SongScaleOf(score);
            songKeyRead = score;
        }

        Highlight = PaneHighlight.Build(ScaleName, PaneHighlight.RootOf(ScaleRoot), songScale, ChordName, PaneHighlight.RootOf(ChordRoot));
    }
}
