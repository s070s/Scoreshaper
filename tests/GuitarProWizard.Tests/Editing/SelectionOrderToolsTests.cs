using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using Duration = AlphaTab.Model.Duration;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Tools that work on "the first selected beat" take the first one in the music, not the one clicked first (R6-G14-002).</summary>
public class SelectionOrderToolsTests
{
    private const string TwoBars = "\\title \"T\" . :4 3.6 r r r | :2 5.6 r |";

    private static Beat BeatOf(EditorScreen screen, int bar) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0];

    // Each of the two beats gets its own text, chord name, whammy bar and bend.
    private static void Mark(EditorScreen screen, int bar, string text, string chord, int height)
    {
        var beat = BeatOf(screen, bar);
        beat.Text = text;
        beat.WhammyBarPoints = [new BendPoint(0, 0), new BendPoint(60, -height)];
        beat.Notes[0].BendPoints = [new BendPoint(0, 0), new BendPoint(60, height)];
        Assert.True(screen.Apply(new SetChordNameCommand([new SelectedItem(BeatPosition.Of(beat), null)], chord)).Success);
    }

    private static EditorScreen OpenMarked()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoBars), "", SongPlace.New, [], []));
        Mark(screen, 0, "early", "Am", 2);
        Mark(screen, 1, "late", "C", 4);
        return screen;
    }

    private static EditorScreen OpenClickedBackwards()
    {
        var screen = OpenMarked();
        screen.Selection.SelectBeat(BeatOf(screen, 1));
        screen.Selection.Toggle(BeatOf(screen, 0));
        return screen;
    }

    [Fact]
    public void TheWindows_OpenWithTheValuesOfTheEarlierBeat()
    {
        var screen = OpenClickedBackwards();
        var onlyEarlier = OpenMarked();
        onlyEarlier.Selection.SelectBeat(BeatOf(onlyEarlier, 0));

        Assert.Equal(BeatTextTool.StartWith(onlyEarlier), BeatTextTool.StartWith(screen));
        Assert.Equal(ChordNameTool.StartWith(onlyEarlier), ChordNameTool.StartWith(screen));
        Assert.Equal(WhammyTool.StartWith(onlyEarlier), WhammyTool.StartWith(screen));
        Assert.Equal(GuitarBendTool.StartWith(onlyEarlier), GuitarBendTool.StartWith(screen));
        Assert.Equal("Am", ChordBoxTool.Open(screen, out _)!.Name);
        Assert.Equal(Duration.Quarter, new EditorToolbar(screen).Length);
    }

    [Fact]
    public void Text_GoesToTheEarlierBeat()
    {
        var screen = OpenClickedBackwards();
        var values = ToolValues.Defaults(BeatTextTool.Fields).With(BeatTextTool.TextKey, "solo");

        Assert.True(BeatTextTool.Run(screen, values).Success);

        Assert.Equal("solo", BeatOf(screen, 0).Text);
        Assert.Equal("late", BeatOf(screen, 1).Text);
    }

    [Fact]
    public void TheNewBend_IsHeardOnTheEarlierNote() =>
        Assert.Contains(
            "HearBend(screen.Selection.ItemsInMusicOrder.FirstOrDefault(item => !item.IsWholeBeat)?.Position);",
            AppSource.File("ViewModels", "EditorViewModel.cs"),
            StringComparison.Ordinal);
}
