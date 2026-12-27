using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Chord names move with the music: the Transpose tool, Paste and the batch runs; Chord progression reads the names above the beats.</summary>
[Collection(AlphaTabCollection.Name)]
public class ChordNameLinksTests
{
    // Bar 1: four notes (frets 5 to 8 on string 6), bar 2: four notes.
    private const string Notes = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static Beat BeatOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static SelectedItem Item(Score score, int bar, int beat) => new(BeatPosition.Of(BeatOf(score, bar, beat)), null);

    private static Score Named(params (int Bar, int Beat, string Name)[] names)
    {
        var score = TestSongs.FromAlphaTex(Notes);
        foreach (var (bar, beat, name) in names)
        {
            Assert.True(new SetChordNameCommand([Item(score, bar, beat)], name).Apply(score).Success);
        }

        return score;
    }

    private static string NamesOf(Score score) => string.Join(";", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .Where(beat => !string.IsNullOrEmpty(beat.Chord?.Name)).Select(beat => $"{beat.Voice.Bar.Index + 1}.{beat.Index + 1}={beat.Chord!.Name}"));

    [Fact]
    public void TheTransposeTool_MovesTheNameOfABeatWithTheNotes_IsKeptByASave_AndUndoneByUndo()
    {
        var score = Named((0, 0, "Am7/G"), (0, 1, "C"));

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new TransposeNotesCommand([Item(score, 0, 0), Item(score, 0, 1)], 2), NamesOf);

        Assert.Equal("1.1=Bm7/A;1.2=D", applied);
        Assert.Equal("1.1=Am7/G;1.2=C", NamesOf(score));
    }

    [Fact]
    public void TheTransposeTool_LeavesTheNamesOfBeatsThatAreNotSelected_AndOfAnOctaveMove()
    {
        var score = Named((0, 0, "Am"), (0, 1, "C"));

        Assert.True(new TransposeNotesCommand([Item(score, 0, 0)], 12).Apply(score).Success);
        Assert.True(new TransposeNotesCommand([Item(score, 0, 1)], 1).Apply(score).Success);

        Assert.Equal("1.1=Am;1.2=C#", NamesOf(score));
    }

    [Fact]
    public void TheTransposeTool_MovesTheNameOfAWholeBeatOnly_NotWhenOneNoteOfAChordIsSelected()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 (5.6 5.5) 6.6 7.6 8.6 |");
        Assert.True(new SetChordNameCommand([Item(score, 0, 0)], "A").Apply(score).Success);
        var oneNote = new SelectedItem(BeatPosition.Of(BeatOf(score, 0, 0)), (int)BeatOf(score, 0, 0).Notes[0].String);

        Assert.True(new TransposeNotesCommand([oneNote], 2).Apply(score).Success);

        Assert.Equal("1.1=A", NamesOf(score));
    }

    [Fact]
    public void ADiagramOnAMovedBeat_KeepsItsDrawing_WithTheMovedName()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\chord \"G\" 3 0 0 0 2 3 :4 3.6{ch \"G\"} 5.6 7.6 8.6 |");

        Assert.True(new TransposeNotesCommand([Item(score, 0, 0)], 2).Apply(score).Success);

        var chord = BeatOf(score, 0, 0).Chord!;
        Assert.Equal("A", chord.Name);
        Assert.True(chord.ShowDiagram);
        Assert.Equal([3, 0, 0, 0, 2, 3], chord.Strings.Select(fret => (int)fret));
    }

    [Fact]
    public void Paste_TakesTheChordNameWithTheBeat_IsKeptByASave_AndUndoneByUndo()
    {
        var score = Named((0, 0, "Dm"));
        var copied = ClipboardContent.Copy(score, [Item(score, 0, 0)], out string problem);
        Assert.Equal("", problem);
        var paste = new PasteCommand(copied!, BeatPosition.Of(BeatOf(score, 1, 2)));

        string applied = AssertKeptByASaveAndUndoneByUndo(score, paste, NamesOf);

        Assert.Equal("1.1=Dm;2.3=Dm", applied);
        Assert.Equal("1.1=Dm", NamesOf(score));
    }

    [Fact]
    public void TheBatchRuns_MoveTheChordNamesWithTheNotes()
    {
        var score = Named((0, 0, "Am"), (1, 0, "F#m7b5"));
        Repitcher.Apply(score, new PitchPlan { Semitones = 3 });

        Assert.Equal("1.1=Cm;2.1=Am7b5", NamesOf(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void ChordProgression_ReadsTheNamesAboveTheBeats_AfterTheyMoved()
    {
        var score = Named((0, 0, "Am"), (1, 0, "G"));
        Assert.True(new TransposeNotesCommand([Item(score, 0, 0), Item(score, 1, 0)], 2).Apply(score).Success);
        var unknown = new List<string>();

        var chords = BarChords.Read(score, score.Tracks[0].Staves[0], 0, 2, "", unknown);

        Assert.Empty(unknown);
        Assert.Equal(["Bm", "A"], chords.Select(chord => ChordLabel.Name(chord!, false)));
    }

    // A D major chord on the four high strings.
    private const string DChord = "(2.1 3.2 2.3 0.4)";

    private static Score Chords(string beats, params (int Beat, string Name)[] names)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" :4 {beats} r r |");
        foreach (var (beat, name) in names)
        {
            Assert.True(new SetChordNameCommand([Item(score, 0, beat)], name).Apply(score).Success);
        }

        return score;
    }

    private static ScaleChoice Scale(string name, int root) => new(ScaleTable.Find(name)!, root);

    private static TransposeDiatonicallyCommand TwoStepsUp(params SelectedItem[] items) => new(items, Scale("Major", 2), 2, OutsideDirection.Up);

    [Theory]
    [InlineData(DChord, "D", "F#m")]
    [InlineData("(2.3 0.4)", "D5", "F#5")]
    [InlineData("(2.1 3.2 2.3 0.4 x.6)", "D", "F#m")]
    public void ANameThatSaidTheNotes_SaysTheNewOnes_IsKeptByASave_AndUndoneByUndo(string chord, string name, string expected)
    {
        var score = Chords($"{chord} r", (0, name));

        string applied = AssertKeptByASaveAndUndoneByUndo(score, TwoStepsUp(Item(score, 0, 0)), NamesOf);

        Assert.Equal($"1.1={expected}", applied);
        Assert.Equal($"1.1={name}", NamesOf(score));
    }

    [Theory]
    [InlineData(DChord)]
    [InlineData("(2.1 3.2 2.3 0.4 x.6)")]
    public void RemapToAnotherScale_RenamesTheChord_AlsoAfterUndoAndRedo(string chord)
    {
        var score = Chords($"{chord} r", (0, "D"));
        var history = new EditHistory(score);

        Assert.True(history.Do(new RemapScaleCommand([Item(score, 0, 0)], Scale("Major", 2), Scale("Natural Minor", 2), OutOfScaleRule.Nearest)).Success);
        Assert.Equal("1.1=Dm", NamesOf(score));
        history.Undo();
        Assert.Equal("1.1=D", NamesOf(score));
        Assert.True(history.Redo().Success);
        Assert.Equal("1.1=Dm", NamesOf(score));
    }

    [Fact]
    public void ANameAboveASingleNote_Stays_AndSoDoesOneOfAChordSelectedInPart()
    {
        var score = Chords($"2.3 {DChord}", (0, "D"), (1, "D"));
        var oneOfTheChord = new SelectedItem(BeatPosition.Of(BeatOf(score, 0, 1)), Selection.NoteKey(BeatOf(score, 0, 1).Notes[0]));

        var result = TwoStepsUp(Item(score, 0, 0), oneOfTheChord).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1.1=D;1.2=D", NamesOf(score));
        Assert.DoesNotContain("chord name", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANameWithoutAFittingNewOne_Stays_AndIsCounted()
    {
        var score = Chords("(0.5 2.4) r", (0, "A5"));

        var result = new TransposeDiatonicallyCommand([Item(score, 0, 0)], Scale("Major", 0), 1, OutsideDirection.Up).Apply(score);

        Assert.Equal("1 chord name no longer fits its notes: Name from notes writes new ones.", result.Message);
        Assert.Equal("1.1=A5", NamesOf(score));
    }

    [Fact]
    public void ReversePitchOnly_CountsTheNameOfABeatThatIsLeftWithOneNote()
    {
        var score = Chords("(2.1 3.2 2.3) 3.6", (0, "D"));
        var command = new ReversePitchesCommand([Item(score, 0, 0), Item(score, 0, 1)]);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Single(BeatOf(score, 0, 0).Notes);
        Assert.Contains("1 chord name no longer fits its notes", result.Message);
        command.Undo(score);
        Assert.Equal("1.1=D", NamesOf(score));
    }

    [Fact]
    public void RetrogradeInversion_RenamesTheChords_AndUndoBringsTheNamesBack()
    {
        var score = Chords($"{DChord} (2.1 3.2 2.3)", (0, "D"), (1, "D/A"));
        var command = new RetrogradeInversionCommand([Item(score, 0, 0), Item(score, 0, 1)], 58, null, OutsideDirection.Up);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1.1=Bm/D;1.2=Bm/D", NamesOf(score));
        command.Undo(score);
        Assert.Equal("1.1=D;1.2=D/A", NamesOf(score));
    }

    [Fact]
    public void Randomize_RenamesAChordThatChanged_AndUndoBringsTheNameBack()
    {
        // The first number of a run that gives the four notes another chord; the same number always gives the same notes.
        for (int seed = 0; seed < 200; seed++)
        {
            var score = Chords($"{DChord} r", (0, "D"));
            var command = new RandomizePitchCommand([Item(score, 0, 0)], new RandomPitchRange(2, Scale("Major", 2)), seed);
            if (command.Apply(score).Success && NamesOf(score) != "1.1=D")
            {
                command.Undo(score);
                Assert.Equal("1.1=D", NamesOf(score));
                return;
            }
        }

        Assert.Fail("No run renamed the chord.");
    }
}
