using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Duplicate after, Duplicate before and Repeat keep to the bar lines when the time signature changes (R1-C10-013).</summary>
public class RollBarCopyTests
{
    private const int Step = 960;
    private const string Empty44 = " | r r r r | r r r r | r r r r | r r r r |";
    private const string FourThenThree = "\\ts 4 4 :4 3.6 3.6 3.6 3.6 | \\ts 3 4 3.6 3.6 3.6 | \\ts 4 4 r r r r" + Empty44;

    private static List<long> Starts(EditorScreen screen)
    {
        var model = ModelOf(screen);
        return [.. Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar).Select(note => note.Start).Order()];
    }

    private static List<long> Quarters(long from, int count) => [.. Enumerable.Range(0, count).Select(quarter => from + (quarter * 960L))];

    [Fact]
    public void DuplicateAfter_OfAFourAndAThreeBar_StartsAtTheNextBarLine()
    {
        var screen = Screen(FourThenThree);

        ApplyAndCheckUndo(screen, RollOperations.DuplicateAfter(screen.Score, ModelOf(screen), AllItems(screen), Step).Command);

        Assert.Equal(Quarters(0, 14), Starts(screen));
    }

    [Fact]
    public void Repeat_Twice_StartsEveryCopyAtTheEndOfTheBarTheOneBeforeEndsIn()
    {
        var screen = Screen(FourThenThree);
        var ghosts = RollOperations.RepeatGhosts(screen.Score, ModelOf(screen), AllItems(screen), 2, Step);

        ApplyAndCheckUndo(screen, RollOperations.Repeat(screen.Score, ModelOf(screen), AllItems(screen), 2, Step).Command);

        // The first copy starts with bar 3 (6720), ends inside bar 4, so the second starts with bar 5 (14400).
        Assert.Equal([.. Quarters(0, 7), .. Quarters(6720, 7), .. Quarters(14400, 7)], Starts(screen));
        Assert.Equal(Starts(screen).Skip(7), ghosts.Select(ghost => ghost.Start).Order());
    }

    [Theory]
    [InlineData("\\ts 4 4 r r r r | \\ts 3 4 r r r | \\ts 4 4 3.6 3.6 3.6 3.6 |", 6720, 4, 0)]
    [InlineData("\\ts 4 4 r r r r | \\ts 3 4 r r r | \\ts 4 4 3.6 r r r |", 6720, 1, 3840)]
    public void DuplicateBefore_GoesBackWholeBarsUntilTheSelectionFits(string bars, long selected, int count, long expected)
    {
        var screen = Screen(bars);

        ApplyAndCheckUndo(screen, RollOperations.DuplicateBefore(screen.Score, ModelOf(screen), AllItems(screen), Step).Command);

        Assert.Equal([.. Quarters(expected, count), .. Quarters(selected, count)], Starts(screen));
    }

    [Fact]
    public void DuplicateAfter_OfANoteThatSoundsPastTheBarLine_StartsAtTheNextBarLine()
    {
        var screen = Screen(":4 3.6 3.6 3.6 3.6 | r r r r | r r r r |");
        var last = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].Notes[0];
        NotePerformances.Set(last, new NotePerformance().WithOffset(20));

        ApplyAndCheckUndo(screen, RollOperations.DuplicateAfter(screen.Score, ModelOf(screen), AllItems(screen), Step).Command);

        Assert.Equal([0, 960, 1920, 2900, 3840, 4800, 5760, 6740], Starts(screen));
    }
}
