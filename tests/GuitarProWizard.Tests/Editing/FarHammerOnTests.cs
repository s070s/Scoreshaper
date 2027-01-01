using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A hammer-on or slide from an earlier bar goes when its second note goes, so the song can still be saved (R3-D15-008).</summary>
[Collection(AlphaTabCollection.Name)]
public class FarHammerOnTests
{
    private static string SongWith(string mark, string later) => "\\title \"T\" . :4 0.6 2.6 3.6 3.1{" + mark + "} | 5.1 r r r | " + later + " | r.1 |";

    private static BeatPosition Target => new(0, 0, 1, 0, 0);

    private static Note Origin(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].Notes[0];

    private static IEditCommand Command(string name, Score score) => name == "move"
        ? PitchCommandTests.StringMove(score, Target, (int)Origin(score).String, (int)Origin(score).String - 1)
        : new DeleteSelectionCommand([new SelectedItem(Target, null)]);

    [Theory]
    [InlineData("h", "delete", "r.1")]
    [InlineData("h", "delete", "r.4 7.1 r r")]
    [InlineData("h", "move", "r.1")]
    [InlineData("h", "move", "r.4 7.1 r r")]
    [InlineData("sl", "delete", "r.4 7.1 r r")]
    public void TheMarkGoes_TheSongSaves_AndUndoBringsItBack(string mark, string edit, string later)
    {
        using var folder = new TempFolder("farhammer");
        var score = TestSongs.FromAlphaTex(SongWith(mark, later));
        var before = EditTestHelper.SavedContent(score);
        var command = Command(edit, score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.False(Origin(score).IsHammerPullOrigin);
        Assert.Equal(SlideOutType.None, Origin(score).SlideOutType);
        Assert.Equal("", new SongSaver(isDemo: false).Save(score, Path.Combine(folder.Path, "a.gp"), null, out _));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ARetunedSecondNote_KeepsTheMark()
    {
        var score = TestSongs.FromAlphaTex(SongWith("h", "r.1"));

        var result = new SetFretCommand(Target, (int)Origin(score).String, 7).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.True(Origin(score).IsHammerPullOrigin);
    }
}
