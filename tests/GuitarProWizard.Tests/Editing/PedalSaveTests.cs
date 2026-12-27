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
    private const int Bar = 3840;

    // Pedal 1 from bar 1 to beat 3 of bar 2, pedal 2 from beat 4 of bar 2 to its end.
    private static readonly List<(long Start, long? End)> BothPedals = [(0, 5760), (6720, 7680)];

    private static EditorScreen Open(Score score) => new(new EditorSong(score, "", SongPlace.New, [], []));

    private static EditorScreen Piano() => Open(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Keys\" \\instrument 0 :4 c4 d4 e4 f4 | c4 d4 e4 f4 | c4 d4 e4 f4 |"));

    private static EditorScreen SixBarsOfPiano() =>
        Open(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Keys\" \\instrument 0 :4 " + string.Concat(Enumerable.Repeat("c4 d4 e4 f4 | ", 6))));

    private static void ShortenANoteOfBarTwo(EditorScreen screen) =>
        Assert.True(screen.Apply(new SetLengthCommand([new BeatPosition(0, 0, 1, 0, 0)], Duration.Eighth)).Success);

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
    public void AfterAPedalIsTakenBack_ALaterOneIsOneStretchWithItsEnd()
    {
        var screen = SixBarsOfPiano();
        SetPedal(screen, 0, 4 * Bar);
        ShortenANoteOfBarTwo(screen);
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);

        SetPedal(screen, 5 * Bar, 6 * Bar);

        Assert.Equal([(5L * Bar, (long?)(6 * Bar))], Spans(screen.Score));
    }

    [Fact]
    public void RedoOfThePedalAndTheEditUnderIt_GivesTheFourBarsAgain()
    {
        var screen = SixBarsOfPiano();
        SetPedal(screen, 0, 4 * Bar);
        ShortenANoteOfBarTwo(screen);
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);

        Assert.True(screen.Redo().Success);
        Assert.True(screen.Redo().Success);

        Assert.Equal([(0L, (long?)(4 * Bar))], Spans(screen.Score));
    }

    [Fact]
    public void ARecordedTakeWithALongPedal_LeavesNoPedalWhenItIsTakenBackAfterAnotherEdit()
    {
        var screen = SixBarsOfPiano();
        var before = EditTestHelper.SavedContent(screen.Score);
        var take = new RollTake(0, 3 * Bar, [new RecordedNote(60, 96, 0, Bar, 0, Bar)], [new RecordedPedal(0, 3 * Bar)]);
        Assert.True(screen.Apply(new RollRecordTakeCommand(0, 0, 0, take, 240)).Success);
        Assert.Equal([(0L, (long?)(3 * Bar))], Spans(screen.Score));
        Assert.True(screen.Apply(new SetLengthCommand([new BeatPosition(0, 0, 3, 0, 0)], Duration.Eighth)).Success);

        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);

        Assert.Empty(Spans(screen.Score));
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

    // The first pedal is pressed two bars before the split one, or at the start of the split bar itself.
    [Theory]
    [InlineData(0)]
    [InlineData(3840)]
    public void SplitBarAtALift_KeepsTheNextPress_ThroughASaveAndAnOpen(long firstPress)
    {
        List<(long Start, long? End)> pedals = [(firstPress, 5760), (6720, 7680)];
        using var folder = new TempFolder("pedalsplit");
        var screen = Piano();
        SetPedal(screen, firstPress, 5760);
        SetPedal(screen, 6720, 7680);
        Assert.True(screen.Apply(new SplitBarCommand(new BeatPosition(0, 0, 1, 0, 2))).Success);

        var opened = SaveAndOpen(screen.Score, folder, "split.gp");

        Assert.Equal(pedals, Spans(opened));
        Assert.True(screen.Undo().Success);
        Assert.Equal(pedals, Spans(screen.Score));
    }
}
