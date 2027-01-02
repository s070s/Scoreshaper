using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R2-U06-002: the selection stays on its notes and beats when a tool changes their string or their place, and undo gives it back.</summary>
public class KeptSelectionTests
{
    private static EditorScreen Open(string alphaTex) => LowerStaffSongs.Open(TestSongs.FromAlphaTex(alphaTex));

    private static void SelectAllNotesOfBar(EditorScreen screen, int bar) =>
        screen.Selection.SelectNotes(screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Notes).ToList());

    /// <summary>String and pitch of every selected note, in the order of the selection.</summary>
    private static List<(int String, int Pitch)> SelectedNotes(EditorScreen screen) =>
    [
        .. screen.Selection.Items.SelectMany(item =>
        {
            var place = item.Position;
            var beat = screen.Score.Tracks[place.Track].Staves[place.Staff].Bars[place.Bar].Voices[place.Voice].Beats[place.Beat];
            return beat.Notes.Where(note => item.IsWholeBeat || item.NoteKey == (note.IsStringed ? (int)note.String : (int)note.RealValue));
        }).Select(note => (note.IsStringed ? (int)note.String : 0, (int)note.RealValue)),
    ];

    private static List<int> SelectedPitches(EditorScreen screen) => [.. SelectedNotes(screen).Select(note => note.Pitch)];

    private static List<(int Bar, int Beat)> SelectedBeats(EditorScreen screen) =>
        [.. screen.Selection.Items.Select(item => (item.Position.Bar, item.Position.Beat)).Order()];

    private static List<(int Bar, int Beat)> Beats(int bar, int count) => [.. Enumerable.Range(0, count).Select(beat => (bar, beat))];

    private static EditorTool Tool(string id) => EditorTools.Registry.ForId(id)!;

    [Fact]
    public void TransposeOverAStringChange_ThenRepeatLast_MovesTheSameNotes_AndEachUndoGivesTheSelectionBack()
    {
        using var folder = new TempFolder("keptselection");
        using var screen = Open(":4 1.3 3.3 0.2 3.1 | 1.3 r r r |");
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("semitones", "-2"));
        screen.Selection.SelectNotes(ScoreFacts.AllNotes(screen.Score).Take(4));
        var first = screen.Selection.Items;
        var pitches = SelectedPitches(screen);
        var song = EditTestHelper.SavedContent(screen.Score);

        Assert.True(runner.Run(Tool("transpose"), screen).Success);
        Assert.Equal(pitches.Select(pitch => pitch - 2), SelectedPitches(screen));
        var afterOne = screen.Selection.Items;
        Assert.True(runner.Run(Tool(RepeatLastTool.Id), screen).Success);
        Assert.Equal(pitches.Select(pitch => pitch - 4), SelectedPitches(screen));

        Assert.True(screen.Undo().Success);
        Assert.Equal(afterOne, screen.Selection.Items);
        Assert.True(screen.Undo().Success);
        Assert.Equal(first, screen.Selection.Items);
        Assert.Equal(song, EditTestHelper.SavedContent(screen.Score));

        Assert.True(screen.Redo().Success);
        Assert.Equal(pitches.Select(pitch => pitch - 2), SelectedPitches(screen));
    }

    [Fact]
    public void Refret_KeepsAllNotesSelected_AndUndoGivesTheSelectionBack()
    {
        using var screen = Open(":4 0.1 0.2 1.3 r |");
        SelectAllNotesOfBar(screen, 0);
        var first = screen.Selection.Items;
        var pitches = SelectedPitches(screen);

        Assert.True(screen.Apply(new RefretCommand(first, 1, 6, 4, 12)).Success);

        Assert.Equal(pitches, SelectedPitches(screen));
        Assert.NotEqual(first, screen.Selection.Items);
        Assert.True(screen.Undo().Success);
        Assert.Equal(first, screen.Selection.Items);
    }

    [Fact]
    public void KeepTheSoundWithASeventhLowString_KeepsTheSameNoteOfAChordSelected()
    {
        int[] sevenStrings = [35, 40, 45, 50, 55, 59, 64];
        using var screen = Open(":1 (0.6 2.5 2.4) |");
        var chord = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        screen.Selection.SelectNote(chord.Notes.First(note => (int)note.String == 2));
        var first = screen.Selection.Items;
        var pitches = SelectedPitches(screen);

        Assert.True(screen.Apply(new SetTuningCommand(0, sevenStrings, 0, TuningKeep.Sound)).Success);

        Assert.Equal(pitches, SelectedPitches(screen));
        Assert.True(screen.Undo().Success);
        Assert.Equal(first, screen.Selection.Items);
    }

    [Fact]
    public void ANewOctaveForNotesOfAPianosLowerStaff_KeepsThemSelected()
    {
        using var screen = LowerStaffSongs.OpenPiano();
        screen.Selection.SelectNotes([LowerStaffSongs.BeatAt(screen, LowerStaffSongs.Lower, 0, 1).Notes[0], LowerStaffSongs.BeatAt(screen, LowerStaffSongs.Lower, 0, 3).Notes[0]]);
        var first = screen.Selection.Items;
        var pitches = SelectedPitches(screen);

        var result = screen.Apply(new SetNotePitchCommand(first, pitchClass: null, octave: 1));

        Assert.True(result.Success, result.Message);
        Assert.Equal(pitches.Select(pitch => pitch % 12), SelectedPitches(screen).Select(pitch => pitch % 12));
        Assert.NotEqual(pitches, SelectedPitches(screen));
        Assert.All(screen.Selection.Items, item => Assert.Equal(LowerStaffSongs.Lower, item.Position.Staff));
        Assert.True(screen.Undo().Success);
        Assert.Equal(first, screen.Selection.Items);
    }

    private const string ThreeBarsOfEighths =
        ":8 1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6 | 1.5 2.5 3.5 4.5 5.5 6.5 7.5 8.5 | 1.4 2.4 3.4 4.4 5.4 6.4 7.4 8.4 | r.1 |";

    [Fact]
    public void DoubleTime_SelectsTheSameBeatsWhereTheyAreNow_AndUndoGivesTheFirstSelectionBack()
    {
        using var screen = Open(ThreeBarsOfEighths);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        var first = screen.Selection.Items;
        var pitches = SelectedPitches(screen);

        Assert.True(screen.Apply(new HalfDoubleCommand(first, halfTime: false)).Success);

        Assert.Equal(Beats(0, 16), SelectedBeats(screen));
        Assert.Equal(pitches, SelectedPitches(screen));
        Assert.True(screen.Undo().Success);
        Assert.Equal(first, screen.Selection.Items);
        Assert.True(screen.Redo().Success);
        Assert.Equal(Beats(0, 16), SelectedBeats(screen));
    }

    [Fact]
    public void HalfTime_SelectsTheLongerBeatsInBothBars_AndRepeatLastWorksOnThem()
    {
        using var folder = new TempFolder("keptselection");
        using var screen = Open(ThreeBarsOfEighths + " r.1 | r.1 | r.1 |");
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var first = screen.Selection.Items;
        var pitches = SelectedPitches(screen);

        Assert.True(runner.Run(Tool("half-double"), screen).Success);
        Assert.Equal([.. Beats(0, 4), .. Beats(1, 4)], SelectedBeats(screen));
        Assert.Equal(pitches, SelectedPitches(screen));
        var afterOne = screen.Selection.Items;

        Assert.True(runner.Run(Tool(RepeatLastTool.Id), screen).Success);
        Assert.Equal(pitches, SelectedPitches(screen));
        Assert.Equal([.. Beats(0, 2), .. Beats(1, 2), .. Beats(2, 2), .. Beats(3, 2)], SelectedBeats(screen));

        Assert.True(screen.Undo().Success);
        Assert.Equal(afterOne, screen.Selection.Items);
        Assert.True(screen.Undo().Success);
        Assert.Equal(first, screen.Selection.Items);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABeatCutAtABarLine_StaysSelectedWithItsTiedPiece(bool asNotes)
    {
        using var screen = Open(":4 1.6 2.6.2 3.6.4 | r.1 | r.1 |");
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        if (asNotes)
        {
            screen.Selection.SelectNotes([beats[0].Notes[0], beats[1].Notes[0]]);
        }
        else
        {
            screen.Selection.SelectRange(beats[0], beats[1]);
        }

        var first = screen.Selection.Items;

        Assert.True(screen.Apply(new HalfDoubleCommand(first, halfTime: true)).Success);

        // The quarter is a half now; the half is a whole that starts on beat 3, so it is cut at the bar line.
        Assert.Equal([(0, 0), (0, 1), (1, 0)], SelectedBeats(screen));
        Assert.True(screen.Undo().Success);
        Assert.Equal(first, screen.Selection.Items);
    }

    [Fact]
    public void WhenNothingIsSelected_UndoAndRedoLeaveNothingSelected()
    {
        using var screen = Open(":4 1.3 3.3 0.2 3.1 |");
        var note = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.True(screen.Apply(new TransposeNotesCommand([new SelectedItem(BeatPosition.Of(note.Beat), 4)], -2)).Success);

        Assert.True(screen.Undo().Success);
        Assert.True(screen.Redo().Success);

        Assert.True(screen.Selection.IsEmpty);
    }
}
