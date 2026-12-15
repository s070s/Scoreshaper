using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>SS-ED2-REOPEN-COMPARE: a Guitar Pro save reopens the bytes and compares every stage 2 mark before anything is written.</summary>
[Collection(AlphaTabCollection.Name)]
public class Stage2SaveCompareTests
{
    private const int BendBar = 1;

    private static Score SongWithBend(BendStyle style = BendStyle.Default, bool withBend = true)
    {
        var score = TestSongs.FromBarFrets(3, 5, 7);
        var note = score.Tracks[0].Staves[0].Bars[BendBar].Voices[0].Beats[0].Notes[0];
        foreach (var (offset, value) in withBend ? new[] { (0, 0), (20, 4), (40, 4), (60, 4) } : [])
        {
            note.AddBendPoint(new BendPoint(offset, value));
        }

        note.BendStyle = style;
        score.Title = "Kept title";
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].IsPalmMute = true;
        return score;
    }

    [Fact]
    public void LostMark_RefusesWithOneSentenceAndWritesNothing()
    {
        var score = SongWithBend();
        using var folder = new TempFolder("compare-lost");
        string target = Path.Combine(folder.Path, "song.gp");

        // A writer that drops the bend: the bytes of the same song without it.
        var saver = new SongSaver(null, null, (_, _) => TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(3, 5, 7)), false);
        string problem = saver.Save(score, target);

        Assert.Equal("The Guitar Pro file would lose the title, so nothing was saved.", problem);
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void LostBend_NamesTheBendAndItsBar()
    {
        var score = SongWithBend();
        var withoutBend = SongWithBend(withBend: false);
        using var folder = new TempFolder("compare-bend");
        string target = Path.Combine(folder.Path, "song.gp");

        var saver = new SongSaver(null, null, (_, _) => TestSongs.ToGuitarProBytes(withoutBend), false);

        Assert.Equal("The Guitar Pro file would lose the bend in bar 2, so nothing was saved.", saver.Save(score, target));
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void RoundedFastBend_AddsExactlyOneBulletToTheSingleWarning()
    {
        using var folder = new TempFolder("compare-fast");
        string target = Path.Combine(folder.Path, "song.gp");

        string problem = new SongSaver(isDemo: false).Save(SongWithBend(BendStyle.Fast), target, null, out string warning);

        Assert.True(problem.Length == 0, problem);
        Assert.Equal(1, warning.Split("bend fast style").Length - 1);
        Assert.Contains("(1 note)", warning, StringComparison.Ordinal);
        Assert.True(File.Exists(target));
    }

    [Fact]
    public void SongWithOnlyKeptMarks_SavesWithNoWarning()
    {
        using var folder = new TempFolder("compare-kept");
        string target = Path.Combine(folder.Path, "song.gp");

        string problem = new SongSaver(isDemo: false).Save(SongWithBend(), target, null, out string warning);

        Assert.True(problem.Length == 0, problem);
        Assert.Equal("", warning);
        Assert.Equal("Kept title", ScoreReader.LoadFile(target).Title);
    }
}
