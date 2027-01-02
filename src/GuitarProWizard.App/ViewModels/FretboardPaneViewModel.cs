using System.Globalization;
using System.Windows.Threading;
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
/// and after an edit once the editing pauses (it reads the whole song).
/// </summary>
/// <param name="runEdit">Runs an edit of the open song and shows it (a click on the board or the keyboard).</param>
/// <param name="step">The Previous beat and Next beat buttons: the cursor goes this many beats on.</param>
/// <param name="hear">Plays a short MIDI (the Hear button) and gives back the plain sentence of why not ("" when it plays).</param>
public sealed partial class FretboardPaneViewModel(Action<Func<EditorScreen, EditResult>> runEdit, Action<int> step, Func<byte[], string> hear) : ObservableObject
{
    private const string NoScaleToHear = "Choose a scale first: there is nothing to play.";
    private const string NotPlayable = "This scale cannot be played as sound here.";

    private Score? score;
    private EditorScreen? shownScreen;
    private Track? shownTrack;
    private const int SongKeyPauseMilliseconds = 1000;

    private readonly KeptSongKey songKey = new();
    private DispatcherTimer? songKeyTimer;
    private int awaitedRevision;
    private Staff? shownStaff;
    private PaneShape? shownShape;
    private int shownRevision;
    private string keptScaleName = PaneHighlight.Off;

    /// <summary>
    /// A copy each time, so <see cref="RefreshScaleChoices"/> shows scales saved or deleted in My scales. The Find box narrows it to the names that have its text in them;
    /// the scale chosen now stays in the list, so narrowing never changes the choice.
    /// </summary>
    public IReadOnlyList<string> ScaleChoices
    {
        get
        {
            var matching = ScaleText.Matching(PaneHighlight.ScaleChoices, ScaleFind);
            return [.. PaneHighlight.ScaleChoices.Where(name => name == ScaleName || matching.Contains(name)), ScaleCatalog.MyScalesLine];
        }
    }

    /// <summary>The last line of the Scale list was chosen: the view opens the My scales window.</summary>
    public event Action? MyScalesPicked;

    /// <summary>The root of the scale the pane shows, 0 (C) when it shows none.</summary>
    public int ShownRoot => CurrentScale()?.Root ?? 0;

    /// <summary>My scales changed: the Scale list is read again.</summary>
    public void RefreshScaleChoices()
    {
        string chosen = ScaleName;
        ScaleName = PaneHighlight.StillListed(chosen);
        if (!string.Equals(ScaleName, chosen, StringComparison.OrdinalIgnoreCase))
        {
            HearProblem = $"The scale {chosen} is gone, so the pane uses {ScaleName}.";
        }

        OnPropertyChanged(nameof(ScaleChoices));
        OnPropertyChanged(nameof(ScaleName)); // after the list, so the box finds its line
        OnPropertyChanged(nameof(ScaleFindLine));
        OnPropertyChanged(nameof(HasScaleFindLine));
        // The scale of this name may have other notes now.
        RebuildHighlight();
    }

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
    [NotifyPropertyChangedFor(nameof(ScaleChoices))]
    [NotifyPropertyChangedFor(nameof(ScaleFindLine))]
    [NotifyPropertyChangedFor(nameof(HasScaleFindLine))]
    private string scaleFind = "";

    public string ScaleFindLine => ScaleText.NoMatchLine(PaneHighlight.ScaleChoices, ScaleFind);

    public bool HasScaleFindLine => ScaleFindLine.Length > 0;

    [ObservableProperty]
    private string scaleName = PaneHighlight.Off;

    /// <summary>The first and last fret that scale and chord marks are drawn on (the two boxes of the pane, 0 to 24).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Frets))]
    private string fretFrom = FretRange.LowestFret.ToString(CultureInfo.InvariantCulture);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Frets))]
    private string fretTo = FretRange.HighestFret.ToString(CultureInfo.InvariantCulture);

    /// <summary>The intervals and the notes of the scale chosen now ("Intervals 1 b2 2 ...  Notes C Db D ..."); empty while no scale is chosen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScale))]
    private string scaleDescription = "";

    /// <summary>Why Hear played nothing, in a plain sentence; empty when it played.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHearProblem))]
    private string hearProblem = "";

    [ObservableProperty]
    private string scaleRoot = PaneHighlight.RootChoices[0];

    [ObservableProperty]
    private string chordName = PaneHighlight.Off;

    [ObservableProperty]
    private string chordRoot = PaneHighlight.RootChoices[0];

    /// <summary>How many notes under the cursor the board cannot show; empty when it shows them all.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLowerNotes))]
    private string lowerNotesLine = "";

    public bool HasLowerNotes => LowerNotesLine.Length > 0;

    public bool HasNoBoard => Board is null;

    public bool HasScale => ScaleDescription.Length > 0;

    public bool HasHearProblem => HearProblem.Length > 0;

    public FretRange Frets => FretRange.Read(FretFrom, FretTo);

    /// <summary>Shows the song under the cursor: the board and keyboard of its track, its notes and the marks. A null screen (no song) empties the pane.</summary>
    public void Refresh(EditorScreen? screen)
    {
        score = screen?.Score;
        shownScreen = screen;
        if (screen is null)
        {
            shownStaff = null;
            shownTrack = null;
            HearProblem = "";
            Board = null;
            Piano = null;
            Notes = [];
            LowerNotesLine = "";
            Pitches = [];
            Highlight = PaneHighlight.None;
            return;
        }

        shownTrack = screen.Score.Tracks[screen.Cursor.Track];
        var staff = screen.Cursor.CurrentStaff;
        // The answer of the Hear button was about the staff shown then.
        if (staff != shownStaff)
        {
            HearProblem = "";
        }

        MakeBoardWhenChanged(staff, screen.History.SongRevision);
        LowerNotesLine = PaneNotes.LowerThanOpenLine(screen);
        Notes = PaneNotes.SpotsAtCursor(screen);
        Pitches = PaneNotes.PitchesAtCursor(screen);
        RebuildHighlight();
    }

    /// <summary>The board and keyboard are made again for another staff, and after an edit that changed what they are made of.</summary>
    private void MakeBoardWhenChanged(Staff staff, int revision)
    {
        // Looking at every note of the staff is left out while only the cursor moves.
        if (staff == shownStaff && revision == shownRevision)
        {
            return;
        }

        var shape = PaneShape.Of(staff);
        bool isSame = staff == shownStaff && shape == shownShape;
        shownStaff = staff;
        shownShape = shape;
        shownRevision = revision;
        if (isSame)
        {
            return;
        }

        Board = Fretboard.Of(staff);
        Piano = PianoKeyboard.ForStaff(staff);
    }

    /// <summary>The pane was shown: "Song key" is read again, as the song may have changed while it was hidden.</summary>
    public void ReadSongKeyAgain() => songKey.Forget();

    public void ClickSpot(FretSpot spot) => runEdit(screen => PaneEntry.ToggleSpot(screen, spot));

    public void ClickKey(int pitch) => runEdit(screen => PaneEntry.TogglePitch(screen, pitch));

    /// <summary>A scale found for the selected notes was clicked: the Scale and Root boxes show it (a scale of My scales or a built-in one).</summary>
    public void UseScale(ScaleChoice choice)
    {
        ChooseScale(choice.Scale.Name);
        ScaleRoot = PaneHighlight.RootChoices[choice.Root];
    }

    /// <summary>The Scale box shows the scale; the Find box is emptied, so it cannot hide it.</summary>
    public void ChooseScale(string name)
    {
        ScaleFind = "";
        ScaleName = name;
    }

    /// <summary>The Hear button: the chosen scale, up one octave, with the sound of the track under the cursor. A scale the strings cannot play is refused in a sentence.</summary>
    [RelayCommand]
    private void HearScale()
    {
        HearProblem = "";
        if (CurrentScale() is not { } choice || shownTrack is null)
        {
            HearProblem = NoScaleToHear;
            return;
        }

        var pitches = PaneSound.ScalePitches(Board, choice, out string problem);
        byte[]? bytes = pitches is null ? null : PaneSound.ScaleMidi(shownTrack, pitches);
        HearProblem = pitches is null ? problem : bytes is null ? NotPlayable : hear(bytes);
    }

    [RelayCommand]
    private void PreviousStep() => step(-1);

    [RelayCommand]
    private void NextStep() => step(1);

    partial void OnScaleNameChanged(string value)
    {
        // A drop-down whose list is made again (the Find box, My scales) lets go of its choice for a moment and says "nothing"; the choice stays.
        if (value is null || value == ScaleCatalog.MyScalesLine)
        {
            ScaleName = keptScaleName;
            if (value is not null)
            {
                MyScalesPicked?.Invoke();
            }

            return;
        }

        keptScaleName = value;
        HearProblem = "";
        songKey.Forget();
        RebuildHighlight();
    }

    partial void OnScaleRootChanged(string value)
    {
        HearProblem = "";
        RebuildHighlight();
    }

    partial void OnChordNameChanged(string value) => RebuildHighlight();

    partial void OnChordRootChanged(string value) => RebuildHighlight();

    private void RebuildHighlight()
    {
        if (score is null)
        {
            return;
        }

        if (ScaleName == PaneHighlight.SongKey)
        {
            KeepSongKeyCurrent();
        }

        Highlight = PaneHighlight.Build(ScaleName, PaneHighlight.RootOf(ScaleRoot), songKey.Scale, ChordName, PaneHighlight.RootOf(ChordRoot), SelectedScale());
        ScaleDescription = CurrentScale() is { } choice ? $"Intervals: {ScaleText.DegreesText(choice.Scale)}.   Notes: {ScaleText.NotesText(choice)}." : "";
    }

    /// <summary>Another song is read at once; after a change of the same song the key is read when the editing pauses.</summary>
    private void KeepSongKeyCurrent()
    {
        if (shownScreen is null || !songKey.IsOutOfDate(shownScreen))
        {
            return;
        }

        if (!songKey.IsOfSong(shownScreen.Score))
        {
            songKey.Read(shownScreen);
            return;
        }

        // A cursor move during the wait does not start it anew.
        if (songKeyTimer?.IsEnabled == true && awaitedRevision == shownScreen.History.SongRevision)
        {
            return;
        }

        if (songKeyTimer is null)
        {
            songKeyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(SongKeyPauseMilliseconds) };
            songKeyTimer.Tick += (_, _) => ReadSongKeyAfterPause();
        }

        awaitedRevision = shownScreen.History.SongRevision;
        songKeyTimer.Stop();
        songKeyTimer.Start();
    }

    private void ReadSongKeyAfterPause()
    {
        songKeyTimer?.Stop();
        if (shownScreen is null || ScaleName != PaneHighlight.SongKey)
        {
            return;
        }

        songKey.Read(shownScreen);
        RebuildHighlight();
    }

    /// <summary>The scale the Scale box shows now: the song's key, the selected notes' scale or a named scale on the root; null for Off.</summary>
    private ScaleChoice? CurrentScale() => PaneHighlight.ScaleOf(ScaleName, PaneHighlight.RootOf(ScaleRoot), songKey.Scale, SelectedScale());

    /// <summary>The scale of the selected notes, read only while "Selected notes" is chosen (it reads the selection).</summary>
    private ScaleChoice? SelectedScale() =>
        ScaleName == PaneHighlight.SelectedNotes && shownScreen is not null ? ScaleFinder.ScaleOfNotes(ScaleFinder.SelectedPitches(shownScreen)) : null;
}
