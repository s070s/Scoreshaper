using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The copy tools measure their distance on every selected note, also on those they leave out (R10-VL08-001).</summary>
public class RollCopyDistanceTests
{
    private const int Quarter = 960;
    private const int BarTicks = 4 * Quarter;
    private const string Triplet = "0.6.8{tu 3} 0.6.8{tu 3} 0.6.8{tu 3}";
    private const string Quarters = "1.6.4 2.6.4 3.6.4";
    private const string FirstBar = Triplet + " " + Quarters;
    private const string Empty = "r.4 r.4 r.4 r.4";
    private const string OnBeats = "960:41 1920:42 2880:43";

    private static EditorScreen Open(string bars) =>
        new(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . " + bars), "", SongPlace.New, [], []));

    private static RollModel ModelOf(Score score) => RollModel.Build(score, 0, 0);

    private static List<RollNote> Sorted(RollModel model) =>
        [.. model.NotesIn(0, model.Time.SongEnd + 1, 0, 127).OrderBy(note => note.Start).ThenBy(note => note.Pitch)];

    private static List<SelectedItem> ItemsOfBar(Score score, int bar) =>
        [.. Sorted(ModelOf(score)).Where(note => note.WrittenStart / BarTicks == bar).Select(note => note.Item)];

    /// <summary>The quarter notes (pitches 41 to 43) of the bar as "start:pitch".</summary>
    private static string QuartersIn(Score score, int bar) =>
        string.Join(" ", Sorted(ModelOf(score)).Where(note => note.Start / BarTicks == bar && note.Pitch > 40).Select(note => $"{note.Start % BarTicks}:{note.Pitch}"));

    /// <summary>The bar without the last note of its triplet: the triplet is then left out of the copy.</summary>
    private static List<SelectedItem> WithoutAWholeTriplet(Score score, int bar) => [.. ItemsOfBar(score, bar).Where((_, index) => index != 2)];

    private static void AssertDone(EditorScreen screen, RollOperationResult result)
    {
        Assert.False(result.IsRefused, result.Refusal);
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
        var applied = screen.Apply(result.Command!);
        Assert.True(applied.Success, applied.Message);
    }

    [Fact]
    public void DuplicateAfter_OfABarThatBeginsWithATriplet_PutsTheNotesOnTheirBeats()
    {
        var screen = Open($"{FirstBar} | {Empty} | {Empty} |");

        AssertDone(screen, RollOperations.DuplicateAfter(screen.Score, ModelOf(screen.Score), ItemsOfBar(screen.Score, 0), Quarter / 2));

        Assert.Equal(OnBeats, QuartersIn(screen.Score, 1));
        Assert.Equal(OnBeats, QuartersIn(screen.Score, 0));
    }

    [Fact]
    public void Repeat_OfABarThatBeginsWithATriplet_PutsEveryCopyOnTheBeats()
    {
        var screen = Open($"{FirstBar} | {Empty} | {Empty} |");
        var model = ModelOf(screen.Score);
        var items = WithoutAWholeTriplet(screen.Score, 0);

        Assert.Equal([BarTicks, 2 * BarTicks], RollOperations.RepeatShifts(screen.Score, model, items, 2, Quarter / 2));
        Assert.Equal(BarTicks + Quarter, RollOperations.RepeatGhosts(screen.Score, model, items, 1, Quarter / 2)[0].Start);
        AssertDone(screen, RollOperations.Repeat(screen.Score, model, items, 2, Quarter / 2));

        Assert.Equal(OnBeats, QuartersIn(screen.Score, 1));
        Assert.Equal(OnBeats, QuartersIn(screen.Score, 2));
    }

    [Fact]
    public void DuplicateBefore_OfABarThatBeginsWithATriplet_PutsTheNotesOnTheirBeats()
    {
        var screen = Open($"{Empty} | {FirstBar} |");

        AssertDone(screen, RollOperations.DuplicateBefore(screen.Score, ModelOf(screen.Score), WithoutAWholeTriplet(screen.Score, 1), Quarter / 2));

        Assert.Equal(OnBeats, QuartersIn(screen.Score, 0));
    }

    [Fact]
    public void DuplicateAfter_WithATripletNotSelectedWhole_PutsTheNotesOnTheirBeats()
    {
        var screen = Open($"{FirstBar} | {Empty} |");
        var items = WithoutAWholeTriplet(screen.Score, 0);

        AssertDone(screen, RollOperations.DuplicateAfter(screen.Score, ModelOf(screen.Score), items, Quarter / 2));

        Assert.Equal(OnBeats, QuartersIn(screen.Score, 1));
    }

    [Fact]
    public void DuplicateIntoTime_OfABarThatBeginsWithATriplet_PutsTheNotesOnTheirBeats()
    {
        var screen = Open($"{FirstBar} | {Empty} | {Empty} |");
        var window = new RollTimeRange(BarTicks, 2 * BarTicks);

        AssertDone(screen, RollOperations.DuplicateIntoTimeSelection(screen.Score, ModelOf(screen.Score), WithoutAWholeTriplet(screen.Score, 0), window, Quarter / 2));

        Assert.Equal(OnBeats, QuartersIn(screen.Score, 1));
    }

    [Fact]
    public void DuplicateAfter_OfABarThatBeginsWithAGraceNote_PutsTheNotesOnTheirBeats()
    {
        var screen = Open($"{Empty} | 5.5.8{{gr}} 0.6.4 {Quarters} | {Empty} |");

        AssertDone(screen, RollOperations.DuplicateAfter(screen.Score, ModelOf(screen.Score), ItemsOfBar(screen.Score, 1), Quarter / 2));

        Assert.Equal(OnBeats, QuartersIn(screen.Score, 2));
    }
}
