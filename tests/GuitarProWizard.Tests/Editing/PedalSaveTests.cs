using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A pedal pressed again in the bar where another is lifted stays through every save and open.</summary>
[Collection(AlphaTabCollection.Name)]
public class PedalSaveTests
{
    // Pedal 1 from bar 1 to beat 3 of bar 2, pedal 2 from beat 4 of bar 2 to its end.
    private static readonly List<(long Start, long? End)> BothPedals = [(0, 5760), (6720, 7680)];

    private static EditorScreen Open(Score score) => new(new EditorSong(score, "", SongPlace.New, [], []));

    private static EditorScreen Piano() => Open(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Keys\" \\instrument 0 :4 c4 d4 e4 f4 | c4 d4 e4 f4 | c4 d4 e4 f4 |"));

    private static void SetPedal(EditorScreen screen, long start, long end) => Assert.True(screen.Apply(new SustainPedalCommand(0, 0, start, end, isOn: true)).Success);

    private static List<(long Start, long? End)> Spans(Score score) =>
        [.. RollSustainPedals.SpansOf(score, 0, 0, RollTimeMap.From(score)).Select(span => (span.Start, span.End))];

    private static Score SaveAndOpen(Score score, TempFolder folder, string name)
    {
        string path = Path.Combine(folder.Path, name);
        Assert.Equal("", new SongSaver(_ => "", _ => true, null, isDemo: false).Save(score, path, null, out _));
        return ScoreReader.LoadFile(path);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoPedalsOfOneBar_StayThroughTwoSaves_AlsoAfterALengthChange(bool changesALength)
    {
        using var folder = new TempFolder("pedalsave");
        var screen = Piano();
        SetPedal(screen, 0, 5760);
        SetPedal(screen, 6720, 7680);
        if (changesALength)
        {
            Assert.True(screen.Apply(new SetLengthCommand([new BeatPosition(0, 0, 1, 0, 0)], Duration.Eighth)).Success);
        }

        var opened = SaveAndOpen(screen.Score, folder, "one.gp");
        var openedTwice = SaveAndOpen(opened, folder, "two.gp");

        Assert.Equal(BothPedals, Spans(opened));
        Assert.Equal(BothPedals, Spans(openedTwice));
        var secondBar = opened.Tracks[0].Staves[0].Bars[1].SustainPedals;
        Assert.DoesNotContain(secondBar, mark => mark.PedalType == SustainPedalMarkerType.Hold);
    }

    [Fact]
    public void TwoPedalsOfOneBar_StayThroughAnOpenAndAWriteAsARunMakesThem()
    {
        var screen = Piano();
        SetPedal(screen, 0, 5760);
        SetPedal(screen, 6720, 7680);
        var opened = ScoreReader.Load(AlphaTabBytes.ExportGuitarPro(screen.Score));

        var converted = ScoreReader.Load(AlphaTabBytes.ExportGuitarPro(opened));

        Assert.Equal(BothPedals, Spans(converted));
    }

    [Fact]
    public void APedalOverThreeBars_StaysOnePressAndOneLift_AndItsUndoStillWorksAfterASave()
    {
        using var folder = new TempFolder("pedalthree");
        var screen = Piano();
        SetPedal(screen, 0, 3 * 3840);

        var opened = SaveAndOpen(screen.Score, folder, "three.gp");

        var marks = opened.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.SustainPedals).Select(mark => mark.PedalType).ToList();
        Assert.Single(marks, SustainPedalMarkerType.Down);
        Assert.Single(marks, SustainPedalMarkerType.Up);
        Assert.Equal([(0L, (long?)(3 * 3840))], Spans(opened));
        Assert.True(screen.Undo().Success);
        Assert.Empty(Spans(screen.Score));
    }

    [Fact]
    public void APedalTakenBackAfterAnotherEdit_LeavesNoPedalInTheLaterBars()
    {
        var screen = Piano();
        var before = EditTestHelper.SavedContent(screen.Score);
        SetPedal(screen, 0, 3 * 3840);
        Assert.True(screen.Apply(new SetLengthCommand([new BeatPosition(0, 0, 1, 0, 0)], Duration.Eighth)).Success);

        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);

        Assert.Empty(Spans(screen.Score));
        Assert.All(screen.Score.Tracks[0].Staves[0].Bars, bar => Assert.Empty(bar.SustainPedals));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ABarSplitWhereASecondPedalIsPressed_KeepsBothPedals_AlsoAfterALaterUndo()
    {
        var screen = Piano();
        SetPedal(screen, 0, 5760);
        SetPedal(screen, 6720, 7680);

        Assert.True(screen.Apply(new SplitBarCommand(new BeatPosition(0, 0, 1, 0, 3))).Success);
        Assert.True(screen.Apply(new SetLengthCommand([new BeatPosition(0, 0, 0, 0, 0)], Duration.Eighth)).Success);
        Assert.True(screen.Undo().Success);

        Assert.Equal(BothPedals, Spans(screen.Score));
    }

    [Fact]
    public void AFileThatWouldLoseAPedal_IsNotSaved()
    {
        using var folder = new TempFolder("pedallost");
        var screen = Piano();
        byte[] withoutPedal = AlphaTabBytes.ExportGuitarPro(screen.Score);
        SetPedal(screen, 0, 5760);
        var saver = new SongSaver(_ => "", _ => true, (_, _) => withoutPedal, isDemo: false);

        string problem = saver.Save(screen.Score, Path.Combine(folder.Path, "lost.gp"), null, out _);

        Assert.Equal("The Guitar Pro file would lose the sustain pedal in bar 1, so nothing was saved.", problem);
    }
}
