using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Harmonic dialog's command: every kind is kept by a save and undone by undo, keeps the sounding pitch, and names the beats that have no place for it.</summary>
public class HarmonicDialogTests
{
    /// <summary>Four notes on the lowest string that ring as natural harmonics (12, 19, 24) or cannot (fret 5), then a drum bar.</summary>
    private const string Song4 = "\\title \"T\" . \\track \"G\" :4 12.6 19.6 24.6 5.6 | \\track \"D\" \\instrument percussion :4 42 38 42 38 |";

    public static TheoryData<HarmonicType> Kinds => [HarmonicType.Natural, HarmonicType.Artificial, HarmonicType.Pinch, HarmonicType.Tap, HarmonicType.Semi, HarmonicType.Feedback];

    private static Score Make() => TestSongs.FromAlphaTex(Song4);

    private static string Notes(Score score) =>
        string.Join(",", Enumerable.Range(0, 4).Select(beat =>
        {
            var note = NoteAt(score, GuitarTrack, beat);
            return $"{note.Fret}/{note.HarmonicType}/{(int)note.RealValue}";
        }));

    private static IReadOnlyList<int> Pitches(Score score) => [.. Enumerable.Range(0, 4).Select(beat => (int)NoteAt(score, GuitarTrack, beat).RealValue)];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EachKind_IsKeptByASave_AndUndoPutsTheFileBack_AndThePitchStays(HarmonicType kind)
    {
        var score = Make();
        var pitchesBefore = Pitches(score);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new HarmonicCommand(Beats(GuitarTrack, 0, 1, 2), kind), Notes);

        Assert.Contains(kind.ToString(), applied);
        Assert.Equal(pitchesBefore, Pitches(score));
    }

    [Fact]
    public void ANaturalHarmonic_MovesToTheTwelfthSeventhOrFifthFret_AndAFifthFretNoteKeepsItsFretAsGuitarProDoes()
    {
        var score = Make();

        var result = new HarmonicCommand(Beats(GuitarTrack, 0, 1, 2, 3), HarmonicType.Natural).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("12/Natural/52,7/Natural/59,5/Natural/64,5/Natural/64", Notes(score));
    }

    [Fact]
    public void ATappedHarmonic_TakesItsTouchFretFromTheDialog_AndKeepsThePitch()
    {
        var score = Make();
        int pitchBefore = (int)NoteAt(score, GuitarTrack, 2).RealValue;

        var result = new HarmonicCommand(Beats(GuitarTrack, 2), HarmonicType.Tap, 7).Apply(score);

        var note = NoteAt(score, GuitarTrack, 2);
        Assert.True(result.Success, result.Message);
        Assert.Equal(5, (int)note.Fret);
        Assert.Equal(7, note.HarmonicValue);
        Assert.Equal(pitchBefore, (int)note.RealValue);
    }

    [Fact]
    public void ATouchFretWhereNothingRings_IsSkippedAndNamed()
    {
        var result = new HarmonicCommand(Beats(GuitarTrack, 2), HarmonicType.Artificial, 11).Apply(Make());

        Assert.False(result.Success);
        Assert.Contains("bar 1, beat 3", result.Message);
    }

    [Fact]
    public void None_TakesAHarmonicOff_AndLeavesTheFretWhereItIs()
    {
        var score = Make();
        Assert.True(new HarmonicCommand(Beats(GuitarTrack, 1), HarmonicType.Natural).Apply(score).Success);

        var result = new HarmonicCommand(Beats(GuitarTrack, 1), HarmonicType.None).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("12/None/52,7/None/47,24/None/64,5/None/45", Notes(score));
    }

    [Theory]
    [InlineData(3, HarmonicType.Natural)]
    [InlineData(4, HarmonicType.Natural)]
    [InlineData(5, HarmonicType.Natural)]
    [InlineData(7, HarmonicType.Natural)]
    [InlineData(9, HarmonicType.Natural)]
    [InlineData(12, HarmonicType.Natural)]
    [InlineData(5, HarmonicType.Artificial)]
    [InlineData(15, HarmonicType.Pinch)]
    public void AHarmonicSetAndTakenOff_EndsOnTheFretItStartedOn(int fret, HarmonicType kind)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . :4 {fret}.6 r r r |");
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        // Set directly: a pinch harmonic on a high fret comes from a file, the dialog would move the note.
        note.HarmonicType = kind;
        note.HarmonicValue = kind == HarmonicType.Natural ? fret : 12;

        var result = new HarmonicCommand(Beats(GuitarTrack, 0), HarmonicType.None).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal((fret, HarmonicType.None), ((int)note.Fret, note.HarmonicType));
    }

    [Fact]
    public void ASelection_IsOneUndoStep_NamedInPlainWords()
    {
        var score = Make();
        var history = new EditHistory(score);

        Assert.True(history.Do(new HarmonicCommand(Beats(GuitarTrack, 0, 1, 2), HarmonicType.Pinch)).Success);
        Assert.Equal("Undo Set pinch harmonic", history.UndoText);
        Assert.Equal("Remove harmonic", new HarmonicCommand(Beats(GuitarTrack, 0), HarmonicType.None).Description);
        history.Undo();
        Assert.Equal("12/None/52,19/None/59,24/None/64,5/None/45", Notes(score));
        Assert.Equal(0, history.UndoSteps);
    }

    [Fact]
    public void OnlyDrumHits_AreSkippedAndNamed()
    {
        var result = new HarmonicCommand(Beats(DrumTrack, 0), HarmonicType.Natural).Apply(Make());

        Assert.False(result.Success);
        Assert.Contains("drum", result.Message);
    }

    [Fact]
    public void TheDialogLine_IsInTheTechniqueMenu_AndRunsTheCommandOnTheSelection()
    {
        var tool = EditorTools.Registry.ForId("harmonic")!;
        var screen = new EditorScreen(new EditorSong(Make(), "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 1));
        var values = ToolValues.Defaults(tool.Fields);

        var result = tool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal(HarmonicType.Natural, NoteAt(screen.Score, GuitarTrack, 1).HarmonicType);
        Assert.Contains("harmonic", TechniqueMenu.Groups.SelectMany(group => group.ToolIds));
    }
}
