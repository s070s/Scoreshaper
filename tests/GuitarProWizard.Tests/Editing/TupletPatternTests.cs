using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Patterns of music with tuplets: saving the selection, inserting it again, and the Ostinato and Polymeter tools that read a bar the same way.</summary>
[Collection(PatternStoreCollection.Name)]
public class TupletPatternTests
{
    private const string Header = "\\title \"T\" . \\track \"A\" ";
    private const string Triplets = ":8 1.6{tu 3} 2.6{tu 3} 3.6{tu 3} :4 4.6 5.6 6.6";
    private const string SevenInFour = ":16 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} ";

    private static Score Open(string bar) => TestSongs.FromAlphaTex(Header + bar + " | r.1 |");

    private static List<SelectedItem> Beats(int bar, int count) =>
        [.. Enumerable.Range(0, count).Select(beat => new SelectedItem(new BeatPosition(0, 0, bar, 0, beat), null))];

    private static PatternNotes? Capture(Score score, out string problem) =>
        PatternCapture.FromSelection(score, Beats(0, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count), out problem);

    private static LibraryPattern Pattern(PatternNotes notes) => new("P", "", PatternKinds.Notes, new Dictionary<string, string>(), notes);

    /// <summary>Written value, dots, tuplet and sounding pitch (-1 = rest) of each beat of a bar; an insert may pick another string.</summary>
    private static List<(int Value, int Dots, int Numerator, int Pitch)> Facts(Score score, int bar) =>
        [.. score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat =>
            ((int)beat.Duration, (int)beat.Dots, Math.Max((int)beat.TupletNumerator, 1), beat.Notes.Count > 0 ? (int)beat.Notes[0].RealValue : -1))];

    [Theory]
    [InlineData(Triplets)]
    [InlineData(":16 1.6{tu 5} 2.6{tu 5} 3.6{tu 5} 4.6{tu 5} 5.6{tu 5} :4 4.6 5.6 6.6")]
    [InlineData(":4 1.6{tu 3} :8 2.6{tu 3} :4 4.6 5.6 6.6")]
    [InlineData(":8 1.6{tu 3} r{tu 3} 3.6{tu 3} :4 4.6 5.6 6.6")]
    [InlineData(":8 r{tu 3} 2.6{tu 3} r{tu 3} :4 4.6 5.6 6.6")]
    public void ABarWithATuplet_IsSavedAndInsertedWithTheSameLengthsAndPitches(string bar)
    {
        var score = Open(bar);

        var notes = Capture(score, out string problem);

        Assert.Equal("", problem);
        Assert.Equal("", Pattern(notes!).Problem());
        var insert = new InsertPatternCommand(Pattern(notes!), Beats(1, 1), null);
        EditTestHelper.AssertUndoAndRedo(score, insert);
        Assert.True(insert.Apply(score).Success);
        Assert.Equal(Facts(score, 0), Facts(score, 1));
    }

    [Fact]
    public void ASevenInFourGroup_LeavesTheBeatsAfterItOnTheirPlaces()
    {
        var score = Open(SevenInFour + ":4 2.6 3.6 4.6");

        var notes = Capture(score, out string problem)!;

        Assert.Equal("", problem);
        Assert.Equal(3840, notes.LengthTicks);
        Assert.Equal([960, 1920, 2880], notes.Steps.TakeLast(3).Select(step => step.Start));
    }

    [Fact]
    public void AGraceNoteInATriplet_LeavesTheBeatAfterTheGroupOnItsBeat()
    {
        var score = Open(":8 1.6{tu 3} 2.6{gr tu 3} 3.6{tu 3} 4.6{tu 3} :4 5.6 6.6 7.6");

        var notes = Capture(score, out string problem)!;

        Assert.Equal("", problem);
        Assert.Equal([0, 320, 640, 960, 1920, 2880], notes.Steps.Select(step => step.Start));
        Assert.Equal(3840, notes.LengthTicks);
    }

    [Fact]
    public void APatternLongerThanTheRestOfTheBar_IsCutWhereItCanBeWritten_AfterASevenInFourGroup()
    {
        var score = TestSongs.FromAlphaTex(Header + SevenInFour + ":4 r r r | r.1 |");
        var quarters = new PatternNotes(3840, false, 0, "Major", [.. Enumerable.Range(0, 4).Select(beat => new PatternStep(beat * 960, 960, [45]))]);
        var insert = new InsertPatternCommand(Pattern(quarters), [new SelectedItem(new BeatPosition(0, 0, 0, 0, 7), null)], null);

        EditTestHelper.AssertUndoAndRedo(score, insert);
    }

    [Fact]
    public void APartOfATuplet_IsRefusedWithThePlace()
    {
        var score = Open(Triplets);

        var notes = PatternCapture.FromSelection(score, Beats(0, 2), out string problem);

        Assert.Null(notes);
        Assert.Contains("only a part of a tuplet in bar 1", problem);
    }

    [Theory]
    [InlineData(":8 1.6{tu 3} -.6{tu 3} 3.6{tu 3}", 0, 640, 960)]
    [InlineData(":8 1.6{tu 3} 3.6{tu 3} -.6{tu 3}", 1, 640, 960)]
    public void TwoTiedNotesOfATriplet_BecomeOneLongerNoteOfIt(string triplet, int step, int length, int written)
    {
        var score = Open(triplet + " :4 4.6 5.6 6.6");

        var notes = Capture(score, out string problem)!;

        Assert.Equal("", problem);
        Assert.Equal(length, notes.Steps[step].Length);
        Assert.Equal(new StepTuplet(3, 2, written), notes.Steps[step].Tuplet);
        var insert = new InsertPatternCommand(Pattern(notes), Beats(1, 1), null);
        Assert.True(insert.Apply(score).Success);
        Assert.Equal(3840, score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats.Sum(beat => beat.DisplayDuration), 0);
    }

    [Theory]
    [InlineData(":4 1.6 :8 -.6{tu 3} 2.6{tu 3} 3.6{tu 3} :4 4.6 5.6")]
    [InlineData(":8 1.6{tu 3} 2.6{tu 3} 3.6{tu 3} :4 -.6 5.6 6.6")]
    public void ATieIntoOrOutOfATriplet_IsRefused(string bar)
    {
        var score = Open(bar);

        var notes = Capture(score, out string problem);

        Assert.Null(notes);
        Assert.Equal("The tie at the triplet in bar 1 cannot be kept in a pattern: untie it first.", problem);
    }

    [Fact]
    public void APlainQuarterTiedToAnEighth_IsOneStep()
    {
        var score = Open(":4 1.6 :8 -.6 2.6 :4 3.6 4.6");

        var notes = Capture(score, out _)!;

        Assert.Equal(1440, notes.Steps[0].Length);
    }

    [Fact]
    public void Ostinato_RepeatsABarWithATriplet()
    {
        var screen = new EditorScreen(new EditorSong(Open(Triplets), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

        var result = OstinatoTool.Run(screen, ToolValues.Defaults(OstinatoTool.Fields).With("root", "C"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(Facts(screen.Score, 0), Facts(screen.Score, 1));
        Assert.Equal(3, Facts(screen.Score, 1)[0].Numerator);
    }

    [Fact]
    public void Ostinato_RefusesATieOutOfATriplet()
    {
        var screen = new EditorScreen(new EditorSong(Open(":8 1.6{tu 3} 2.6{tu 3} 3.6{tu 3} :4 -.6 5.6 6.6"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

        var result = OstinatoTool.Run(screen, ToolValues.Defaults(OstinatoTool.Fields));

        Assert.Equal("The tie at the triplet in bar 1 cannot be kept in a pattern: untie it first.", result.Message);
    }

    [Fact]
    public void Polymeter_TakesARestInATripletAsAMiss()
    {
        var screen = new EditorScreen(new EditorSong(Open(":4 1.6{tu 3} r{tu 3} r{tu 3} 4.6 r"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(PolymeterTool.Fields).With("source", "First selected bar").With("grid", "1/4").With("cycle", "4");

        var result = PolymeterTool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal([41, -1, 44, -1], Facts(screen.Score, 0).Select(beat => beat.Pitch));
    }
}
