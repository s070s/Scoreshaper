using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class ChordNamesIntoDrumsTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" \\chord \"Am\" 0 1 2 2 0 0 :4 0.6{ch \"Am\"} r r r | \\track \"D\" \\instrument percussion :4 42 38 42 38 |";

    [Fact]
    public void AChordPastedIntoADrumTrack_KeepsItsName_AndSaysNothingAboutBoxes()
    {
        var score = WithStandardDrumList(TestSongs.FromAlphaTex(Song));
        var copied = ClipboardContent.Copy(score, [Beat(GuitarTrack, 0, 0)], out string problem);
        Assert.Equal("", problem);

        var result = new PasteCommand(copied!, new BeatPosition(DrumTrack, 0, 0, 0, 0), new DrumPiece(DrumKit.NameOf(38), 38)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("box", result.Message);
        Assert.NotNull(score.Tracks[DrumTrack].Staves[0].Bars[0].Voices[0].Beats[0].ChordId);
    }
}
