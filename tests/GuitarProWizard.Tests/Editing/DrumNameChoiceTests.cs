using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Drum names typed in the Kit map are the names in the roll and in the drum choices; two drums of one name stay two choices.</summary>
[Collection(AlphaTabCollection.Name)]
public class DrumNameChoiceTests
{
    private const string TwoDrums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 38 r r | r r r r |";

    private static EditorScreen OpenWithTwoToms()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoDrums), "", SongPlace.New, [], []));
        var state = new KitMapWindowState(screen, 0);
        state.Rows.Single(row => row.Sound == 36).Name = "Tom";
        state.Rows.Single(row => row.Sound == 38).Name = "Tom";
        var committed = state.Commit();
        Assert.True(committed.Success, committed.Message);
        return screen;
    }

    [Fact]
    public void TwoDrumsOfOneName_AreToldApartByTheirNumber()
    {
        var screen = OpenWithTwoToms();

        var offered = RollDrumTools.SongChoices(screen)["drum"];

        Assert.Contains("Tom (36)", offered);
        Assert.Contains("Tom (38)", offered);
        Assert.Equal("Tom", DrumKit.NameOf(screen.Score.Tracks[0].Staves[0], 38));
    }

    [Theory]
    [InlineData("Tom (36)", 36)]
    [InlineData("Tom (38)", 38)]
    public void FillADrumRow_FillsTheDrumThatWasChosen(string words, int sound)
    {
        var screen = OpenWithTwoToms();
        var tool = EditorTools.Registry.ForId("fill-drum-row")!;
        int HitsOf(int number) => screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats
            .SelectMany(beat => beat.Notes).Count(note => GuitarProWizard.Core.Music.MusicReader.SoundingPitch(note) == number);

        var result = tool.Run(screen, ToolValues.Defaults(tool.Fields).With("drum", words).With("every", "4"));

        Assert.True(result.Success, result.Message);
        Assert.True(HitsOf(sound) > 0);
        Assert.Equal(0, HitsOf(sound == 36 ? 38 : 36));
    }

    [Fact]
    public void RemapPitches_OffersEachDrumUnderItsOwnWords_AndKeepsADrumTheKitLacks()
    {
        var screen = OpenWithTwoToms();
        var kit = DrumKit.PiecesIn(DrumKit.RemapChoices(screen));

        var offered = DrumKit.BecomesChoices(kit, 36);
        var withAnother = DrumKit.BecomesChoices(kit, 81);

        Assert.Equal("Tom (36)", offered.Single(piece => piece.Sound == 36).Name);
        Assert.Equal("Tom (38)", offered.Single(piece => piece.Sound == 38).Name);
        Assert.Single(withAnother, piece => piece.Sound == 81);
    }
}
