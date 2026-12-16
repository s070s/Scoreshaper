using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>A hammer-on the Guitar Pro file cannot keep is never built: the tool skips those notes, so a save is never refused for it (the walk of 2.7.0: Hammer-on/pull-off on a whole bar, then Save).</summary>
[Collection(AlphaTabCollection.Name)]
public class HammerOnSaveTests
{
    // The same song as the shift slide test: bar 1 holds 11 notes on changing strings; the last notes reach past the barline.
    private const string Song =
        "\\title \"T\" . \\track \"G\" :8 5.6 5.5 7.5 7.4 :16 5.3 7.3 5.3 7.3 5.3 7.3 5.4 r | :4 5.6 5.5 7.4 r | :4 7.4 5.4 r r |";

    private static string Hammers(Score score) =>
        string.Join(",", ScoreFacts.AllNotes(score).Select(note => note.IsHammerPullOrigin ? "H" : "-"));

    [Fact]
    public void HammerOnOnAWholeBar_SavesWithoutRefusal_AndTheMarksSurviveReopening()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectBars(score, GuitarTrack, GuitarTrack, 0, 0);

        var result = EditorTools.Registry.ForId("hammer-pull-off")!.Run(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        string hammers = Hammers(score);
        Assert.Contains("H", hammers);
        using var folder = new TempFolder("hammersave");
        string problem = new SongSaver(isDemo: false).Save(score, Path.Combine(folder.Path, "song.gp"), null, out _);
        Assert.True(problem.Length == 0, problem);
        Assert.Equal(hammers, Hammers(TestSongs.RoundTrip(score)));
    }
}
