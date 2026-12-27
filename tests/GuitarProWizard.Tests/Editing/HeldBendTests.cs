using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A new bend or slide on a held note also changes the bend of the parts tied after it.</summary>
public class HeldBendTests
{
    private const string Held = "17.3 -.3 -.3 r |";
    private const int Half = 2;
    private const int Whole = 4;
    private const string Changed = "The bend of the held note was changed too.";

    private static Note Part(Score score, int beat) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Notes[0];

    private static List<int> Heights(Score score, int beat) => [.. Part(score, beat).BendPoints?.Select(point => (int)point.Value) ?? []];

    private static GuitarBendCommand Bend(int beat, GuitarBendKind kind, int quarters) =>
        new([new SelectedItem(Beat(0, beat), null)], new GuitarBendSettings(kind, quarters));

    /// <summary>A whole-tone pre-bend, then these kinds on the second and third part.</summary>
    private static Score PreBent(GuitarBendKind? second, GuitarBendKind? third)
    {
        var score = TestSongs.FromAlphaTex(Song(Held));
        Assert.True(Bend(0, GuitarBendKind.PreBend, Whole).Apply(score).Success);
        foreach (var (beat, kind) in new[] { (1, second), (2, third) })
        {
            if (kind is not null)
            {
                var result = Bend(beat, kind, Whole).Apply(score);
                Assert.True(result.Success, result.Message);
            }
        }

        return score;
    }

    [Fact]
    public void ALowerBend_StartsTheReleaseAfterItAtTheNewHeight_AndUndoGivesTheSameSong()
    {
        var score = PreBent(GuitarBendKind.Release, null);

        var result = Bend(0, GuitarBendKind.Bend, Half).Apply(score);

        Assert.Equal(Changed, result.Message);
        Assert.Equal((Half, 0), (Heights(score, 1)[0], Heights(score, 1)[^1]));
        EditTestHelper.AssertUndoRestoresBytes(PreBent(GuitarBendKind.Release, null), Bend(0, GuitarBendKind.Bend, Half));
    }

    [Fact]
    public void ALowerBend_WritesEveryHoldAndTheReleaseAfterThemAgain()
    {
        var holds = PreBent(GuitarBendKind.Hold, GuitarBendKind.Hold);
        var release = PreBent(GuitarBendKind.Hold, GuitarBendKind.Release);

        Assert.True(Bend(0, GuitarBendKind.Bend, Half).Apply(holds).Success);
        Assert.True(Bend(0, GuitarBendKind.Bend, Half).Apply(release).Success);

        Assert.All(Heights(holds, 1).Concat(Heights(holds, 2)), height => Assert.Equal(Half, height));
        Assert.Equal((Half, 0), (Heights(release, 2)[0], Heights(release, 2)[^1]));
    }

    [Fact]
    public void ABendAndRelease_LeavesNoBendOnTheHeldParts()
    {
        var score = PreBent(GuitarBendKind.Hold, GuitarBendKind.Release);

        Assert.True(Bend(0, GuitarBendKind.BendAndRelease, Half).Apply(score).Success);

        Assert.Empty(Heights(score, 1));
        Assert.Empty(Heights(score, 2));
    }

    [Fact]
    public void APartWithoutABend_HandsTheHeightOn()
    {
        var score = PreBent(GuitarBendKind.Hold, GuitarBendKind.Release);
        BendSlideExclusion.ClearGuitarProBend(Part(score, 1));

        Assert.True(Bend(0, GuitarBendKind.Bend, Half).Apply(score).Success);

        Assert.Empty(Heights(score, 1));
        Assert.Equal(Half, Heights(score, 2)[0]);
    }

    [Fact]
    public void ASlide_TakesTheBendOffTheHeldPartsToo_AndUndoGivesTheSameSong()
    {
        var score = PreBent(GuitarBendKind.Release, null);

        var result = SlideCommandTests.Slide(SlideKind.OutDown, (0, 0)).Apply(score);

        Assert.EndsWith(Changed, result.Message);
        Assert.Empty(Heights(score, 1));
        EditTestHelper.AssertUndoRestoresBytes(PreBent(GuitarBendKind.Release, null), SlideCommandTests.Slide(SlideKind.OutDown, (0, 0)));
    }

    private const string FourParts = "17.3 -.3 -.3 -.3 |";

    /// <summary>A whole-tone bend on the first part and a hold on each of the next <paramref name="holds"/> parts.</summary>
    private static Score Bent(string bars, int holds)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        Assert.True(Bend(0, GuitarBendKind.Bend, Whole).Apply(score).Success);
        for (int beat = 1; beat <= holds; beat++)
        {
            Assert.True(Bend(beat, GuitarBendKind.Hold, Whole).Apply(score).Success);
        }

        return score;
    }

    private static GuitarBendCommand Release(params int[] beats) =>
        new([.. beats.Select(beat => new SelectedItem(Beat(0, beat), null))], new GuitarBendSettings(GuitarBendKind.Release, Whole));

    /// <summary>The release runs as one undo step, and undoing it gives the song of before.</summary>
    private static string ReleaseAndUndo(Score score, params int[] beats)
    {
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);
        var result = history.Do(Release(beats));
        Assert.True(result.Success, result.Message);
        Assert.Equal(1, history.UndoSteps);
        Assert.Equal((Whole, 0), (Heights(score, 1)[0], Heights(score, 1)[^1]));
        Assert.All(Enumerable.Range(2, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count - 2), beat =>
            Assert.Empty(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Notes.SelectMany(note => note.BendPoints ?? [])));
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        return result.Message;
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(0, 2, 1)]
    [InlineData(2, 1, 2)]
    [InlineData(2, 2, 1)]
    public void ARelease_OnTwoHeldNotes_ReleasesTheFirst_AndNamesTheSecond(int holds, int first, int second)
    {
        string message = ReleaseAndUndo(Bent(Held, holds), first, second);

        Assert.Contains("to release or hold: bar 1, beat 3", message);
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(2, 1, 0)]
    public void ARelease_OnTheWholePhrase_ReleasesTheFirstHeldNote(int first, int second, int third)
    {
        string message = ReleaseAndUndo(Bent(Held, 2), first, second, third);

        Assert.Contains("to release or hold", message);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(3, 1)]
    public void ARelease_WithAnOldHoldBetweenTheSelectedNotes_SkipsTheLaterOne(int first, int second)
    {
        string message = ReleaseAndUndo(Bent(FourParts, 3), first, second);

        Assert.Contains("to release or hold: bar 1, beat 4", message);
    }

    [Fact]
    public void ARelease_OnTheFirstHeldNoteAlone_TakesTheHoldOffTheNoteAfterIt() => ReleaseAndUndo(Bent(Held, 2), 1);

    [Fact]
    public void ARelease_ThroughTheDialogTrial_DoesTheSame_AndCancelGivesTheSongBack()
    {
        var score = Bent(FourParts, 3);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectNotes([Part(score, 1), Part(score, 3)]);
        var before = EditTestHelper.SavedContent(score);
        var trial = new ToolTrial(screen, EditorTools.Registry.ForId("guitar-bend")!);

        var result = trial.Try(ToolValues.Defaults(GuitarBendTool.Fields).With("type", GuitarBendKind.Release.Name));

        Assert.True(result.Success, result.Message);
        Assert.Empty(Heights(score, 3));
        trial.Cancel();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ARelease_OnANoteThatIsNotTied_IsRefused_AndChangesNothing()
    {
        var score = TestSongs.FromAlphaTex(Song("17.3 17.3 r r |"));
        var before = EditTestHelper.SavedContent(score);

        var result = Release(1).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AHeldPartThatStartsItsOwnBendFromZero_Stays()
    {
        var score = PreBent(null, null);
        Part(score, 1).BendType = BendType.Custom;
        Part(score, 1).AddBendPoint(new BendPoint(0, 0));
        Part(score, 1).AddBendPoint(new BendPoint(60, Whole));
        var own = Heights(score, 1);

        var result = Bend(0, GuitarBendKind.Bend, Half).Apply(score);

        Assert.Equal("", result.Message);
        Assert.Equal(own, Heights(score, 1));
    }
}
