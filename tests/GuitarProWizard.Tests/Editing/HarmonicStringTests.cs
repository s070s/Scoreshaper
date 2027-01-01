using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class HarmonicStringTests
{
    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static Beat BeatAt(Score score, int beat, int bar = 0, int track = 0) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static BeatPosition At(int beat, int bar = 0) => new(0, 0, bar, 0, beat);

    private const int AString = 2;

    [Theory]
    [InlineData("\\title \"T\" . :4 12.5{ah 12} r r r |", HarmonicType.Artificial, "")]
    [InlineData("\\title \"T\" . :4 12.5{nh} r r r |", HarmonicType.None, "The harmonic was taken off: string 4 has no harmonic with this pitch.")]
    public void MoveToString_KeepsTheHarmonicWhereTheNewStringHasAPlace(string song, HarmonicType kind, string said)
    {
        var score = TestSongs.FromAlphaTex(song);
        var note = BeatAt(score, 0).Notes[0];
        double sound = note.RealValue;
        var command = PitchCommandTests.StringMove(score, At(0), AString, AString + 1);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(said, result.Message);
        var moved = BeatAt(score, 0).Notes[0];
        Assert.Equal((3, 7, kind, sound), ((int)moved.String, (int)moved.Fret, moved.HarmonicType, moved.RealValue));
        command.Undo(score);
        var back = BeatAt(score, 0).Notes[0];
        Assert.Equal((AString, 12, sound), ((int)back.String, (int)back.Fret, back.RealValue));
    }

    [Fact]
    public void TheStringBoxOfDetails_MovesAHarmonicToo()
    {
        var screen = Open("\\title \"T\" . :4 12.5{nh} r r r |");
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        screen.Cursor.MoveTo(BeatAt(screen.Score, 0), StaffKind.Tab, AString, null);

        var result = new EditorSidePanel(screen, new EditorToolbar(screen)).Set(PanelField.String, "4");

        Assert.True(result.Success, result.Message);
        var moved = BeatAt(screen.Score, 0).Notes[0];
        Assert.Equal((3, 7, HarmonicType.None), ((int)moved.String, (int)moved.Fret, moved.HarmonicType));
    }
}
