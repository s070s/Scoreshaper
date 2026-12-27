using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Two drums with one name are told apart by their number in Details and in the Piece window (R15-S09-002).</summary>
[Collection(AlphaTabCollection.Name)]
public class DuplicateDrumNameTests
{
    private const int LowTom = 45;
    private const int FloorTom = 43;

    private static EditorScreen OpenWithTwoToms()
    {
        var score = TestSongs.FromAlphaTex("\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 45 38 43 r |");
        var pieces = KitMap.Read(score.Tracks[0]).Select(piece => piece.Sound is LowTom or FloorTom ? piece with { Name = "Tom" } : piece).ToList();
        Assert.True(new SetKitMapCommand(0, pieces).Apply(score).Success);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        screen.Cursor.MoveTo(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0], StaffKind.Standard, null, LowTom);
        return screen;
    }

    [Theory]
    [InlineData("Tom (43)", FloorTom)]
    [InlineData("Tom (45)", LowTom)]
    public void Details_ShowsWhichTom_AndEachChoiceGivesItsOwnSound(string choice, int sound)
    {
        var screen = OpenWithTwoToms();
        var panel = new EditorSidePanel(screen, new EditorToolbar(screen));
        var shown = panel.Read([PanelField.Pitch]).Single();
        Assert.Equal("Tom (45)", shown.Value);
        Assert.Contains("Tom (43)", shown.Choices);
        Assert.Contains("Snare", shown.Choices);

        panel.Set(PanelField.Pitch, choice);

        var hit = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.Equal(sound, MusicReader.SoundingPitch(hit));
    }

    [Fact]
    public void ThePieceWindow_GivesTheTomThatWasChosen_AndOpensOnIt()
    {
        using var folder = new TempFolder("twotoms");
        var screen = OpenWithTwoToms();
        var pieces = DrumKit.PiecesOf(screen.Score.Tracks[0].Staves[0]);
        var shown = new List<string>();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            shown.Add(request.Values.Text(PastePieceChooser.PieceKey));
            return request.Values.With(PastePieceChooser.PieceKey, "Tom (43)");
        });

        var first = PastePieceChooser.Choose(pieces, runner, screen);
        PastePieceChooser.Choose(pieces, runner, screen);

        Assert.Equal(FloorTom, first!.Sound);
        Assert.Equal(["Snare", "Tom (43)"], shown);
    }
}
