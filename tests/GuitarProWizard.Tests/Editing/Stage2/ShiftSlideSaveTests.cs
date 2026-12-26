using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>A shift slide the Guitar Pro file cannot keep is never built: the tool skips those notes, so a save is never refused for a slide (the walk of 2.7.0: Shift slide on a whole bar, then Save).</summary>
[Collection(AlphaTabCollection.Name)]
public class ShiftSlideSaveTests
{
    // Bar 1 holds 11 notes on changing strings; the slide from its last notes crosses the barline to a note that is not the first beat of bar 2.
    private const string Song =
        "\\title \"T\" . \\track \"G\" :8 5.6 5.5 7.5 7.4 :16 5.3 7.3 5.3 7.3 5.3 7.3 5.4 r | :4 5.6 5.5 7.4 r | :4 7.4 5.4 r r |";

    private static string Slides(Score score) =>
        string.Join(",", ScoreFacts.AllNotes(score).Select(note => note.SlideOutType == SlideOutType.None ? "-" : "S"));

    [Fact]
    public void ShiftSlideOnAWholeBar_SkipsTheNotesTheFileCannotKeep_AndTheSaveIsNotRefused()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectBars(score, GuitarTrack, GuitarTrack, 0, 0);

        var result = EditorTools.Registry.ForId("slide-shift")!.Run(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        Assert.Contains("too far on for a Guitar Pro file to keep the slide", result.Message);
        string slides = Slides(score);
        Assert.Contains("S", slides);
        Assert.Contains("-", slides.Split(',').Take(11));
        using var folder = new TempFolder("shiftslide");
        string problem = new SongSaver(isDemo: false).Save(score, Path.Combine(folder.Path, "song.gp"), null, out _);
        Assert.True(problem.Length == 0, problem);
        Assert.Equal(slides, Slides(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void ASlideToTheFirstBeatOfTheNextBar_OrALaterBeatOfTheSameBar_IsKept_ButNotToALaterBeatOfTheNextBar()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 5.5 7.6 7.5 | 5.6 5.5 7.6 7.5 |");
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectBars(score, GuitarTrack, GuitarTrack, 0, 0);

        var result = EditorTools.Registry.ForId("slide-shift")!.Run(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        Assert.Equal("S,S,S,-,-,-,-,-", Slides(score));
        Assert.Contains("bar 1, beat 4", result.Message);
        Assert.Equal("S,S,S,-,-,-,-,-", Slides(TestSongs.RoundTrip(score)));
    }
}
