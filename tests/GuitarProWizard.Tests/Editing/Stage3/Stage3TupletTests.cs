using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-RHY-TUPLET: the Other tuplet dialog makes any ratio from 3:2 to 13:8 (a Guitar Pro save keeps them all, probe RHY-007) and keeps the bar length and the start of
/// every note; a ratio that cannot be written is refused with its reason (the dialog keeps OK off). The look of the number and bracket and nested tuplets are lost by the
/// file (RHY-010, RHY-008) and are not built; a series is copy and paste.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3TupletTests
{
    // Sixteen sixteenth notes: one full 4/4 bar, with room for any group of 3 to 13.
    private const string SixteenNotes = "\\title \"T\" . \\track \"G\" :16 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 |";
    private const double WholeTicks = 3840;
    private const double Tolerance = 1e-6;

    public static TheoryData<int, int> Ratios()
    {
        var ratios = new TheoryData<int, int>();
        for (int notes = CustomTuplet.FewestNotes; notes <= CustomTuplet.MostNotes; notes++)
        {
            for (int inTimeOf = CustomTuplet.FewestInTimeOf; inTimeOf <= Math.Min(CustomTuplet.MostInTimeOf, notes - 1); inTimeOf++)
            {
                ratios.Add(notes, inTimeOf);
            }
        }

        return ratios;
    }

    private static List<Beat> Beats(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();

    private static List<BeatPosition> Group(int notes) => Enumerable.Range(0, notes).Select(beat => new BeatPosition(0, 0, 0, 0, beat)).ToList();

    /// <summary>The exact start of each beat in ticks, from its written length and its ratio (not alphaTab's rounded playback ticks).</summary>
    private static List<double> Starts(Score score)
    {
        var starts = new List<double>();
        double now = 0;
        foreach (var beat in Beats(score))
        {
            starts.Add(now);
            double written = WholeTicks / (int)beat.Duration * (2 - Math.Pow(0.5, (int)beat.Dots));
            double numerator = beat.TupletNumerator > 0 ? beat.TupletNumerator : 1;
            double denominator = beat.TupletDenominator > 0 ? beat.TupletDenominator : 1;
            now += written * denominator / numerator;
        }

        starts.Add(now);
        return starts;
    }

    private static string Shape(Score score) => string.Join(",", Beats(score).Select(beat =>
        $"{beat.Duration}.{beat.Dots}:{(beat.TupletNumerator > 1 ? beat.TupletNumerator : 1)}:{(beat.TupletNumerator > 1 ? beat.TupletDenominator : 1)}:{beat.Notes.Count}"));

    [Theory]
    [MemberData(nameof(Ratios))]
    public void EveryRatio_KeepsTheBarLengthAndTheStartOfEveryNote_AfterASaveAndReopen_AndUndoPutsTheSongBack(int notes, int inTimeOf)
    {
        var score = TestSongs.FromAlphaTex(SixteenNotes);
        var before = EditTestHelper.SavedContent(score);
        var startsBefore = Starts(score);
        var command = new TupletCommand(Group(notes), notes, inTimeOf);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(notes, Beats(score).Count(beat => beat.TupletNumerator == notes && beat.TupletDenominator == inTimeOf));
        Assert.Equal(Shape(score), Shape(reopened));
        Assert.Equal(WholeTicks, Starts(score)[^1], Tolerance);
        Assert.Equal(WholeTicks, Starts(reopened)[^1], Tolerance);
        // The notes after the group (and the gap rests before them) start where they did before.
        int laterNotes = startsBefore.Count - 1 - notes;
        var startsAfter = Starts(score);
        Assert.Equal(startsBefore.Skip(notes).Select(start => Math.Round(start)), startsAfter.Skip(startsAfter.Count - 1 - laterNotes).Select(start => Math.Round(start)));
        Assert.Equal(Starts(score), Starts(reopened));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("5:3", true)]
    [InlineData(" 13 : 8 ", true)]
    [InlineData("3:2", true)]
    [InlineData("14:8", false)]
    [InlineData("2:2", false)]
    [InlineData("5:9", false)]
    [InlineData("5:1", false)]
    [InlineData("4:4", false)]
    [InlineData("6:7", false)]
    [InlineData("five:3", false)]
    [InlineData("5", false)]
    [InlineData("5:3:2", false)]
    [InlineData("", false)]
    public void TheDialogField_AcceptsOnlyARatioTheWriterStores_AndSaysWhyNot(string text, bool isGood)
    {
        string problem = CustomTuplet.Fields.Single().Problem(text);

        Assert.Equal(isGood, problem.Length == 0);
        Assert.Equal(isGood, ToolValues.Defaults(CustomTuplet.Fields).With("ratio", text).Problem(CustomTuplet.Fields).Length == 0);
        if (!isGood)
        {
            Assert.EndsWith(".", problem);
        }
    }

    [Fact]
    public void TheDialogLine_IsTheLastTupletLineOfTheNoteMenu_AndMakesTheTupletOnTheSelection_AndTheSameRatioAgainTakesItOff()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(SixteenNotes), "", SongPlace.New, [], []));
        var tool = EditorTools.Registry.ForId("other-tuplet")!;
        var note = EditorMenuBar.Menus.Single(menu => menu.Title == "Note").Lines.ToList();
        Assert.Equal(EditorMenuBar.OtherTupletLine, note[note.FindIndex(line => line.Action == EditorAction.Septuplet) + 1].Label);
        screen.Selection.SelectRange(Beats(screen.Score)[0], Beats(screen.Score)[4]);
        var values = ToolValues.Defaults(tool.Fields).With("ratio", "5:3");

        Assert.True(tool.Run(screen, values).Success);
        Assert.Equal(5, Beats(screen.Score).Count(beat => beat.TupletNumerator == 5 && beat.TupletDenominator == 3));
        Assert.Equal("Undo Make 5:3 tuplet", screen.History.UndoText);
        Assert.True(tool.Run(screen, values).Success);
        Assert.DoesNotContain(Beats(screen.Score), beat => beat.TupletNumerator > 1);
    }

    [Fact]
    public void AnotherRatioOnATuplet_ReplacesItInOneStep()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(SixteenNotes), "", SongPlace.New, [], []));
        var tool = EditorTools.Registry.ForId("other-tuplet")!;
        screen.Selection.SelectRange(Beats(screen.Score)[0], Beats(screen.Score)[4]);
        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields).With("ratio", "5:4")).Success);
        int steps = screen.History.UndoSteps;

        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields).With("ratio", "5:3")).Success);

        Assert.Equal(steps + 1, screen.History.UndoSteps);
        Assert.Equal(5, Beats(screen.Score).Count(beat => beat.TupletNumerator == 5 && beat.TupletDenominator == 3));
        Assert.Equal(WholeTicks, Starts(screen.Score)[^1], Tolerance);
    }

    [Fact]
    public void ARatioOutsideTheRange_IsRefusedWithItsReason_AndChangesNothing()
    {
        var score = TestSongs.FromAlphaTex(SixteenNotes);
        var before = EditTestHelper.SavedContent(score);

        var result = new TupletCommand(Group(4), 4, 4).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("4:4 is not a tuplet: it needs fewer notes in the time than the notes it has.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
