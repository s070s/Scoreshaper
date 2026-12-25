using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using static GuitarProWizard.Tests.Splitting.SplitTestData;

namespace GuitarProWizard.Tests.Splitting;

public class BarFinderTests
{
    [Fact]
    public void EmptyBarFinder_MarksRestBars()
    {
        var score = TestSongs.FromBarFrets(0, -1, 2, -1);
        var music = MusicReader.Read(score, [0], CompareMode.NotesAndRhythm);

        bool[] emptyBars = EmptyBarFinder.Find(music);

        Assert.Equal([false, true, false, true], emptyBars);
    }

    [Fact]
    public void RepeatBlockFinder_StartAndEnd_MakeOneBlock()
    {
        var bars = PlainBars(8);
        bars[2] = Bar(2, repeatStart: true);
        bars[5] = Bar(5, repeatEnd: true);

        var blocks = RepeatBlockFinder.Find(bars);

        Assert.Equal([new RepeatBlock(2, 5, 2)], blocks);
    }

    [Fact]
    public void RepeatBlockFinder_EndWithoutStart_StartsAtZeroOrAfterPreviousBlock()
    {
        var bars = PlainBars(8);
        bars[3] = Bar(3, repeatEnd: true);
        bars[7] = Bar(7, repeatEnd: true);

        var blocks = RepeatBlockFinder.Find(bars);

        Assert.Equal([new RepeatBlock(0, 3, 2), new RepeatBlock(4, 7, 2)], blocks);
    }

    [Fact]
    public void RepeatBlockFinder_AlternateEndingAfterBlock_JoinsBlock()
    {
        var bars = PlainBars(6);
        bars[0] = Bar(0, repeatStart: true);
        bars[3] = Bar(3, repeatEnd: true, alternateEndings: 1);
        bars[4] = Bar(4, alternateEndings: 2);

        var blocks = RepeatBlockFinder.Find(bars);

        Assert.Equal([new RepeatBlock(0, 4, 2)], blocks);
    }

    [Fact]
    public void RepeatBlockFinder_TwoEndsOnOneStart_MakeOneBlock()
    {
        var bars = PlainBars(8);
        bars[0] = Bar(0, repeatStart: true);
        bars[1] = Bar(1, repeatEnd: true);
        bars[3] = Bar(3, repeatEnd: true);

        var blocks = RepeatBlockFinder.Find(bars);

        Assert.Equal([new RepeatBlock(0, 3, 2)], blocks);
    }

    [Fact]
    public void RepeatBlockFinder_RepeatInsideARepeat_ListsTheInnerBlockFirst()
    {
        var bars = PlainBars(8);
        bars[0] = Bar(0, repeatStart: true);
        bars[1] = Bar(1, repeatStart: true, repeatEnd: true);
        bars[3] = Bar(3, repeatEnd: true);

        var blocks = RepeatBlockFinder.Find(bars);

        Assert.Equal([new RepeatBlock(1, 1, 2), new RepeatBlock(0, 3, 2)], blocks);
    }

    [Fact]
    public void RepeatBlockFinder_EndingAfterAnInnerBlock_JoinsItWhileTheOuterRepeatIsOpen()
    {
        var bars = PlainBars(8);
        bars[0] = Bar(0, repeatStart: true);
        bars[1] = Bar(1, repeatStart: true);
        bars[2] = Bar(2, repeatEnd: true, alternateEndings: 1);
        bars[3] = Bar(3, alternateEndings: 2);
        bars[5] = Bar(5, repeatEnd: true);

        var blocks = RepeatBlockFinder.Find(bars);

        Assert.Equal([new RepeatBlock(1, 3, 2), new RepeatBlock(0, 5, 2)], blocks);
    }
}
