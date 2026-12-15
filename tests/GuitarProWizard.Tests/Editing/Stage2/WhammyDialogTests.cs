using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Whammy bar dialog's command: every shape is kept by a save and undone by undo, a chord takes it together, None takes it off, and drums and keyboards are skipped.</summary>
public class WhammyDialogTests
{
    /// <summary>A guitar bar with a chord on beat 1 and single notes after it, a piano bar, then a drum bar.</summary>
    private const string Song3 = "\\title \"T\" . \\track \"G\" :4 (5.6 5.5) 6.6 7.6 8.6 | \\track \"P\" \\instrument piano :4 C4 D4 E4 F4 | \\track \"D\" \\instrument percussion :4 42 38 42 38 |";

    private const int PianoTrack = 1;
    private const int DrumTrackOfSong3 = 2;

    public static TheoryData<string> Kinds => ["Dive", "Dip", "Rise", "Scoop", "Slack"];

    private static Score Make() => TestSongs.FromAlphaTex(Song3);

    private static Beat BeatAt(Score score, int track, int beat) => score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats[beat];

    /// <summary>The curve of a beat as its first point, last point and farthest height (alphaTab merges equal middle points when it reads a file).</summary>
    private static string Curve(Beat beat)
    {
        var points = beat.WhammyBarPoints;
        if (points is null || points.Count == 0)
        {
            return "none";
        }

        return $"{points[0].Offset}:{points[0].Value} {points[^1].Offset}:{points[^1].Value} peak {points.Select(point => point.Value).MaxBy(Math.Abs)}";
    }

    private static string Curves(Score score) => string.Join(",", Enumerable.Range(0, 4).Select(beat => Curve(BeatAt(score, GuitarTrack, beat))));

    private static WhammyKind KindNamed(string name) => WhammyKind.All.First(kind => kind.Name == name);

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EachType_IsKeptByASave_AndUndoPutsTheFileBack(string name)
    {
        var score = Make();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new WhammyCommand(Beats(GuitarTrack, 0, 2), new WhammySettings(KindNamed(name), -4)), Curves);

        Assert.False(applied.StartsWith("none", StringComparison.Ordinal));
        Assert.Contains("peak -4", applied);
        Assert.Equal(WhammyType.None, BeatAt(score, GuitarTrack, 0).WhammyBarType);
    }

    [Theory]
    [InlineData(-12)]
    [InlineData(-1)]
    [InlineData(4)]
    public void TheLimitsAndTheQuarterToneStep_AreKept(int quarters)
    {
        var score = Make();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new WhammyCommand(Beats(GuitarTrack, 1), new WhammySettings(WhammyKind.Dip, quarters)), Curves);

        Assert.Contains($"peak {quarters}", applied);
    }

    [Theory]
    [InlineData(-13)]
    [InlineData(5)]
    [InlineData(0)]
    public void AHeightBeyondDownThreeTonesAndUpOneTone_IsRefused(int quarters)
    {
        var result = new WhammyCommand(Beats(GuitarTrack, 0), new WhammySettings(WhammyKind.Dive, quarters)).Apply(Make());

        Assert.False(result.Success);
        Assert.Contains("3 tones down to 1 tone up", result.Message);
    }

    [Fact]
    public void AChord_TakesTheWhammyBarOnItsBeat_OnceForAllItsNotes()
    {
        var score = Make();
        var chordNotes = BeatAt(score, GuitarTrack, 0).Notes;

        Assert.True(new WhammyCommand([Beat(GuitarTrack, 0, 0)], WhammySettings.Default).Apply(score).Success);

        Assert.Equal(2, chordNotes.Count);
        Assert.Equal("0:0 60:-4 peak -4", Curve(BeatAt(score, GuitarTrack, 0)));
    }

    [Fact]
    public void None_TakesTheWhammyBarOff_AndATrySecondTimeSaysThereIsNone()
    {
        var score = Make();
        Assert.True(new WhammyCommand(Beats(GuitarTrack, 0, 1), WhammySettings.Default).Apply(score).Success);

        var removed = new WhammyCommand(Beats(GuitarTrack, 0, 1), new WhammySettings(null, 0)).Apply(score);
        var again = new WhammyCommand(Beats(GuitarTrack, 0, 1), new WhammySettings(null, 0)).Apply(score);

        Assert.True(removed.Success, removed.Message);
        Assert.Equal("none,none,none,none", Curves(score));
        Assert.Equal(WhammyType.None, BeatAt(score, GuitarTrack, 0).WhammyBarType);
        Assert.False(again.Success);
        Assert.Contains("no whammy bar", again.Message);
    }

    [Fact]
    public void TheSameWhammyBarAgain_IsLeftAloneAndSaidSo()
    {
        var score = Make();
        Assert.True(new WhammyCommand(Beats(GuitarTrack, 0), WhammySettings.Default).Apply(score).Success);

        var result = new WhammyCommand(Beats(GuitarTrack, 0), WhammySettings.Default).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("already", result.Message);
    }

    [Fact]
    public void ADifferentType_ReplacesTheOldCurve()
    {
        var score = Make();
        Assert.True(new WhammyCommand(Beats(GuitarTrack, 0), WhammySettings.Default).Apply(score).Success);

        Assert.True(new WhammyCommand(Beats(GuitarTrack, 0), new WhammySettings(WhammyKind.Dip, -8)).Apply(score).Success);

        Assert.Equal("0:0 60:0 peak -8", Curve(BeatAt(score, GuitarTrack, 0)));
    }

    [Theory]
    [InlineData(PianoTrack, "keyboard", "without strings")]
    [InlineData(DrumTrackOfSong3, "drum", "drum track")]
    public void ATrackWithoutStringsAndADrumTrack_AreSkippedAndNamed(int track, string _, string words)
    {
        var score = Make();

        var result = new WhammyCommand(Beats(track, 0), WhammySettings.Default).Apply(score);

        Assert.False(result.Success);
        Assert.Contains(words, result.Message);
        Assert.Equal("none", Curve(BeatAt(score, track, 0)));
    }

    [Fact]
    public void ASelection_IsOneUndoStep_NamedInPlainWords()
    {
        var score = Make();
        var history = new EditHistory(score);

        Assert.True(history.Do(new WhammyCommand(Beats(GuitarTrack, 0, 1, 2), WhammySettings.Default)).Success);
        Assert.Equal("Undo Add whammy bar", history.UndoText);
        Assert.Equal("Remove whammy bar", new WhammyCommand(Beats(GuitarTrack, 0), new WhammySettings(null, 0)).Description);
        history.Undo();
        Assert.Equal("none,none,none,none", Curves(score));
        Assert.Equal(0, history.UndoSteps);
    }

    [Fact]
    public void TheDialogLine_IsInTheTechniqueMenu_AndRunsTheCommandOnTheSelection_WithADiveDownOneToneAsDefault()
    {
        var tool = EditorTools.Registry.ForId("whammy-bar")!;
        var screen = new EditorScreen(new EditorSong(Make(), "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 2));
        var values = ToolValues.Defaults(tool.Fields);

        var result = tool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal("0:0 60:-4 peak -4", Curve(BeatAt(screen.Score, GuitarTrack, 2)));
        Assert.Contains("whammy-bar", TechniqueMenu.Groups.SelectMany(group => group.ToolIds));
    }

    [Theory]
    [InlineData(-12, "Down 3 tones")]
    [InlineData(-6, "Down 1 1/2 tones")]
    [InlineData(-4, "Down 1 tone")]
    [InlineData(-1, "Down 1/4 tone")]
    [InlineData(3, "Up 3/4 tone")]
    public void TheHeightsAreWrittenAsTonesAndFractions(int quarters, string words) => Assert.Equal(words, WhammyTool.HeightWords(quarters));
}
