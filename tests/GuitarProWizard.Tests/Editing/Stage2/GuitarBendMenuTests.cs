using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Bend dialog's command (SS-ED2-BEND-CORE): every kind and height is kept by a save and undone by undo, the track's Bend up limit refuses what is too high, a bend goes on the first note of a tie, and a release or hold continues a bend.</summary>
[Collection(AlphaTabCollection.Name)]
public class GuitarBendMenuTests
{
    /// <summary>Four notes on the lowest string, the second tied to the first, then a piano bar.</summary>
    private const string Song4 = "\\title \"T\" . \\track \"G\" :4 5.6 -.6 7.6 8.6 | \\track \"P\" \\instrument piano :4 C4 D4 E4 F4 |";
    private const int PianoTrack = 1;
    private const int WideLimitUp = 6;

    public static TheoryData<string, int> Heights => new()
    {
        { "Bend", 1 }, { "Bend", 3 }, { "Bend", 12 },
        { "Bend and release", 2 }, { "Bend and release", 8 },
        { "Pre-bend", 2 }, { "Pre-bend", 6 },
        { "Pre-bend and release", 4 }, { "Pre-bend and release", 6 },
    };

    private static Score Make() => TestSongs.FromAlphaTex(Song4);

    private static Beat BeatAt(Score score, int track, int beat) => score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats[beat];

    private static GuitarBendKind KindNamed(string name) => GuitarBendKind.All.First(kind => kind.Name == name);

    /// <summary>The bend of each of the four notes as its first point, last point and farthest height (alphaTab merges equal middle points when it reads a file).</summary>
    private static string Bends(Score score) => string.Join(",", Enumerable.Range(0, 4).Select(index =>
    {
        var points = BeatAt(score, GuitarTrack, index).Notes[0].BendPoints;
        return points is null || points.Count == 0 ? "none" : $"{points[0].Offset}:{points[0].Value} {points[^1].Offset}:{points[^1].Value} peak {points.Select(point => point.Value).MaxBy(Math.Abs)}";
    }));

    /// <summary>Runs the check with a track limit of 6 semitones up (3 tones), as a musician who raised Bend up would have.</summary>
    private static void WithWideLimit(Action check)
    {
        var old = RollBendLimits.OfTrack;
        RollBendLimits.OfTrack = _ => new RollCurveLimit(WideLimitUp, 1);
        try
        {
            check();
        }
        finally
        {
            RollBendLimits.OfTrack = old;
        }
    }

    [Theory]
    [MemberData(nameof(Heights))]
    public void EachKindAndHeight_IsKeptByASave_AndUndoPutsTheFileBack_AndTheFretStays(string name, int quarters) => WithWideLimit(() =>
    {
        var score = Make();
        int fret = (int)BeatAt(score, GuitarTrack, 2).Notes[0].Fret;

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new GuitarBendCommand(Beats(GuitarTrack, 2), new GuitarBendSettings(KindNamed(name), quarters)), Bends);

        Assert.Contains($"peak {quarters}", applied);
        Assert.Equal(fret, (int)BeatAt(score, GuitarTrack, 2).Notes[0].Fret);
    });

    [Theory]
    [InlineData("Release", "0:4 60:0 peak 4")]
    [InlineData("Hold", "0:4 60:4 peak 4")]
    public void AReleaseAndAHold_GoOnTheNoteTiedAfterABentNote_TakeTheirHeightFromIt_AndAreKept(string name, string expected)
    {
        var score = Make();
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 0), new GuitarBendSettings(GuitarBendKind.Bend, 4)).Apply(score).Success);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new GuitarBendCommand(Beats(GuitarTrack, 1), new GuitarBendSettings(KindNamed(name), 0)), Bends);

        Assert.Contains($",{expected},", applied);
    }

    [Fact]
    public void AReleaseOrHold_WithNoBentNoteBeforeIt_IsSkippedAndNamed()
    {
        var score = Make();

        var onTied = new GuitarBendCommand(Beats(GuitarTrack, 1), new GuitarBendSettings(GuitarBendKind.Release, 0)).Apply(score);
        var onPlain = new GuitarBendCommand(Beats(GuitarTrack, 2), new GuitarBendSettings(GuitarBendKind.Hold, 0)).Apply(score);

        Assert.False(onTied.Success);
        Assert.Contains("bar 1, beat 2", onTied.Message);
        Assert.False(onPlain.Success);
        Assert.Equal("none,none,none,none", Bends(score));
    }

    [Fact]
    public void ABendOnATiedNote_IsSkippedAndNamed_ButTheFirstNoteOfTheTieTakesIt()
    {
        var score = Make();

        var onTied = new GuitarBendCommand(Beats(GuitarTrack, 1), GuitarBendSettings.Default).Apply(score);
        var onFirst = new GuitarBendCommand(Beats(GuitarTrack, 0, 1), GuitarBendSettings.Default).Apply(score);

        Assert.False(onTied.Success);
        Assert.Contains("first", onTied.Message);
        Assert.True(onFirst.Success, onFirst.Message);
        Assert.Equal("0:0 15:4 peak 4,none,none,none", Bends(score));
        Assert.Contains("bar 1, beat 2", onFirst.Message);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(12)]
    public void AHeightAboveTheTracksBendUpLimit_IsRefusedWithTheSentenceThatNamesTheLimit(int quarters)
    {
        var score = Make();

        var result = new GuitarBendCommand(Beats(GuitarTrack, 2), new GuitarBendSettings(GuitarBendKind.Bend, quarters)).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("2 semitones up", result.Message);
        Assert.Equal("none,none,none,none", Bends(score));
    }

    [Fact]
    public void TheDefaultLimitOfTwoSemitones_TakesAWholeTone()
    {
        var result = new GuitarBendCommand(Beats(GuitarTrack, 2), new GuitarBendSettings(GuitarBendKind.Bend, 4)).Apply(Make());

        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public void APreBend_IsOnlyHalfOneOrOneAndAHalfTones()
    {
        var result = new GuitarBendCommand(Beats(GuitarTrack, 2), new GuitarBendSettings(GuitarBendKind.PreBend, 3)).Apply(Make());

        Assert.False(result.Success);
        Assert.Contains("1/2, 1 or 1 1/2 tones", result.Message);
    }

    [Fact]
    public void AKeyboardNote_IsRefused()
    {
        var result = new GuitarBendCommand(Beats(PianoTrack, 0), GuitarBendSettings.Default).Apply(Make());

        Assert.False(result.Success);
        Assert.Contains("needs a track with strings", result.Message);
    }

    [Fact]
    public void ASelection_IsOneUndoStep_NamedInPlainWords()
    {
        var score = Make();
        var history = new EditHistory(score);

        Assert.True(history.Do(new GuitarBendCommand(Beats(GuitarTrack, 2, 3), GuitarBendSettings.Default)).Success);
        Assert.Equal("Undo Add bend", history.UndoText);
        history.Undo();
        Assert.Equal("none,none,none,none", Bends(score));
        Assert.Equal(0, history.UndoSteps);
    }

    [Fact]
    public void TheHeightList_IsInTonesAsFractions_WithTheQuarterToneCalledASlightBend()
    {
        string[] heights = [.. GuitarBendTool.Fields[1].Choices!];

        Assert.Equal(["Slight bend (1/4 tone)", "1/2 tone", "3/4 tone", "1 tone", "1 1/2 tones", "2 tones", "2 1/2 tones", "3 tones"], heights);
    }

    [Fact]
    public void TheDialogLine_IsFirstInTheTechniqueMenu_AndRunsTheCommandOnTheSelection()
    {
        var tool = EditorTools.Registry.ForId("guitar-bend")!;
        var screen = new EditorScreen(new EditorSong(Make(), "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 2));

        var result = tool.Run(screen, ToolValues.Defaults(tool.Fields));

        Assert.True(result.Success, result.Message);
        Assert.Equal("none,none,0:0 15:4 peak 4,none", Bends(screen.Score));
        Assert.Equal("guitar-bend", TechniqueMenu.Groups[0].ToolIds[0]);
        Assert.Equal("Bend", tool.Label);
    }
}
