using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class PolymeterStepTests
{
    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 :8 36 :16 36 38 :4 36 36 |";

    private static (EditorScreen Screen, ToolValues Values) Cycle(string grid, int length)
    {
        var screen = Open(Drums);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(PolymeterTool.Fields).With("source", "First selected bar").With("grid", grid).With("cycle", length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return (screen, values);
    }

    [Fact]
    public void TheNoteOnTheStepWins_AndTheOneBetweenTheStepsIsNamed()
    {
        const string leftOut = "1 note of the bar lies between the steps and is left out: choose a shorter step length.";
        var (screen, values) = Cycle("1/8", 8);

        Assert.Contains(leftOut, PolymeterTool.Preview(screen, values));
        var result = PolymeterTool.Run(screen, values);

        Assert.Contains(leftOut, result.Message);
        var third = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Single(beat => beat.DisplayStart == 1920);
        Assert.Equal(36, GuitarProWizard.Core.Music.MusicReader.SoundingPitch(third.Notes[0]));
    }

    [Fact]
    public void WithShortSteps_NothingIsLeftOut()
    {
        var (screen, values) = Cycle("1/16", 16);

        Assert.DoesNotContain("left out", PolymeterTool.Preview(screen, values));
    }
}
