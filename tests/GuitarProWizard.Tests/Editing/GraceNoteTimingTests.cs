using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// A grace note takes its short time from the sound of its main note, but on paper the main note keeps its place: Split notes, Quantize, Swing and
/// Groove count from the written place, and a grace note goes along with its main note.
/// </summary>
public class GraceNoteTimingTests
{
    private static List<SelectedItem> Beats(params int[] beats) => [.. beats.Select(beat => new SelectedItem(Beat(0, beat), null))];

    private static List<SelectedItem> AllBeats(Score score) => Beats([.. Enumerable.Range(0, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count)]);

    private static List<Note> Notes(Score score) => [.. ScoreFacts.AllNotes(score)];

    private static int[] Offsets(Score score) => [.. Notes(score).Select(note => NotePerformances.Get(note)?.OffsetTicks ?? 0)];

    /// <summary>Each beat of the first bar's first voice as "fret@start+length"; a grace note reads "g" and its fret.</summary>
    private static string Times(Score score) => string.Join(" ", score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat =>
    {
        string fret = beat.Notes.Count == 0 ? "r" : $"{beat.Notes[0].Fret}";
        return beat.GraceType == GraceType.None ? $"{fret}@{beat.DisplayStart}+{beat.DisplayDuration}" : $"g{fret}";
    }));

    [Theory]
    [InlineData("gr")]
    [InlineData("gr ob")]
    public void SplitAtEveryBeat_CutsTheNoteAfterAGraceNoteOnTheBeats(string grace)
    {
        string song = Song("3.6.8{" + grace + "} 1.6.1 |");
        var score = TestSongs.FromAlphaTex(song);

        var result = new SplitNotesCommand(Beats(0, 1), SplitPlace.Beats, 0, 0).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("g3 1@0+960 1@960+960 1@1920+960 1@2880+960", Times(score));
        EditTestHelper.AssertUndoAndRedo(TestSongs.FromAlphaTex(song), new SplitNotesCommand(Beats(0, 1), SplitPlace.Beats, 0, 0));
    }

    private static EditResult SplitAtCursor(Score score, Beat cursorBeat, Beat selected)
    {
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Cursor.SetVoice((int)cursorBeat.Voice.Index + 1);
        screen.Cursor.MoveTo(cursorBeat, StaffKind.Tab, null, null);
        screen.Selection.SelectRange(selected, selected);
        var tool = EditorTools.Registry.ForId("split-notes")!;
        return tool.Run(screen, ToolValues.Defaults(tool.Fields).With("place", "At the cursor (over another voice)"));
    }

    [Fact]
    public void SplitAtTheCursor_OnAGraceNotedBeatOfTheOtherVoice_CutsAtTheBeat()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6.1 | r.1 | \\voice r.4 3.5.8{gr ob} 2.5.4 r.2 | r.1 |"));
        var voices = score.Tracks[0].Staves[0].Bars[0].Voices;

        var result = SplitAtCursor(score, voices[1].Beats[2], voices[0].Beats[0]);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1@0+960 1@960+2880", Times(score));
    }

    [Fact]
    public void SplitAtTheCursor_OnTheSelectedNoteAfterAGraceNote_CutsNothing()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6.8{gr ob} 1.6.1 |"));
        var main = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1];

        var result = SplitAtCursor(score, main, main);

        Assert.Equal("The cursor stands at the edge of the selected notes. Put it on a note of another voice, or choose At every beat.", result.Message);
    }

    [Theory]
    [InlineData("1.6.16{tu 7} ", 7)]
    [InlineData("1.6.32{tu 9} ", 9)]
    public void SplitAtEveryBeat_AfterASeptupletOrNonuplet_CutsTheHalfNoteInTwoQuarters(string note, int notes)
    {
        var score = TestSongs.FromAlphaTex(Song(string.Concat(Enumerable.Repeat(note, notes)) + "r.4 2.6.2 |"));

        var result = new SplitNotesCommand(Beats(notes + 1), SplitPlace.Beats, 0, 0).Apply(score);

        Assert.True(result.Success, result.Message);
        var halves = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Skip(notes + 1);
        Assert.Equal([Duration.Quarter, Duration.Quarter], halves.Select(beat => beat.Duration));
    }

    private static QuantizeCommand Quantize(Score score, bool moveWritten = false) =>
        new(AllBeats(score), new QuantizeSettings(QuantizeGrid.Ticks("1/16"), 100, MoveWritten: moveWritten));

    [Theory]
    [InlineData("gr", false)]
    [InlineData("gr ob", false)]
    [InlineData("gr ob", true)]
    public void Quantize_GivesTheGraceNoteTheShiftOfItsMainNote(string grace, bool moveWritten)
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 3.6.8{" + grace + "} 2.6.4 4.6 5.6 |"));
        NotePerformances.Set(Notes(score)[2], new NotePerformance(OffsetTicks: 7));

        var result = Quantize(score, moveWritten).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, -7, 0, 0, 0], Offsets(score));
    }

    [Theory]
    [InlineData("gr")]
    [InlineData("gr ob")]
    public void Quantize_LeavesANoteAndItsGraceNoteThatStandOnTheGrid(string grace)
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 3.6.8{" + grace + "} 2.6.4 4.6 5.6 |"));

        var result = Quantize(score).Apply(score);

        Assert.Equal("No selected note moves with these settings.", result.Message);
    }

    private static string Eighths(string grace) => "\\title \"T\" . :8 0.6 3.6{" + grace + "} 2.6 3.6 5.6 0.6 2.6 3.6 5.6 |";

    [Theory]
    [InlineData("gr", true)]
    [InlineData("gr ob", true)]
    [InlineData("gr", false)]
    public void Swing_MovesAGraceNoteWithItsOffBeatNote_AndTakesItBack(string grace, bool isGraceSelected)
    {
        var score = TestSongs.FromAlphaTex(Eighths(grace));
        var chosen = AllBeats(score).Where((_, index) => isGraceSelected || index != 1).ToList();

        Assert.True(new SwingCommand(chosen, SwingUnit.Eighth, 60).Apply(score).Success);
        Assert.Equal([0, 96, 96, 0, 96, 0, 96, 0, 96], Offsets(score));

        Assert.True(new SwingCommand(chosen, SwingUnit.Eighth, 66).Apply(score).Success);
        Assert.Equal([0, 153, 153, 0, 153, 0, 153, 0, 153], Offsets(score));

        Assert.True(new SwingCommand(chosen, SwingUnit.Eighth, 50).Apply(score).Success);
        Assert.All(Offsets(score), offset => Assert.Equal(0, offset));
        EditTestHelper.AssertUndoAndRedo(TestSongs.FromAlphaTex(Eighths(grace)), new SwingCommand(chosen, SwingUnit.Eighth, 60));
    }

    [Theory]
    [InlineData("gr")]
    [InlineData("gr ob")]
    public void Groove_AccentsTheOnBeatNoteNotItsGraceNote(string grace)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :8 0.6 2.6 3.6{" + grace + "} 5.6 0.6 2.6 3.6 5.6 0.6 |");
        int before = VelocityNotes.Of(Notes(score)[3]);

        Assert.True(new GrooveCommand(AllBeats(score), SwingUnit.Eighth, 50, 20, GrooveFeel.Even).Apply(score).Success);

        Assert.Equal(before + 20, NotePerformances.Get(Notes(score)[3])?.Velocity);
        Assert.Null(NotePerformances.Get(Notes(score)[2])?.Velocity);
    }

    [Fact]
    public void Groove_SwingAndFeel_MoveTheGraceNoteWithItsNote()
    {
        var score = TestSongs.FromAlphaTex(Eighths("gr"));

        Assert.True(new GrooveCommand(AllBeats(score), SwingUnit.Eighth, 60, 0, GrooveFeel.LaidBack).Apply(score).Success);

        int[] offsets = Offsets(score);
        Assert.Equal(offsets[2], offsets[1]);
        Assert.Equal(96, offsets[1] - offsets[0]);
        EditTestHelper.AssertUndoAndRedo(TestSongs.FromAlphaTex(Eighths("gr")), new GrooveCommand(AllBeats(score), SwingUnit.Eighth, 60, 10, GrooveFeel.LaidBack));
    }
}
