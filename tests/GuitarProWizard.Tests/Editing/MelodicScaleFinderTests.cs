using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Pitch;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-ED4-SCALE-FIND: the scales that fit some notes (best 5 by the share of the notes in the scale, then the most-used root) and the tool that lists them.</summary>
public class MelodicScaleFinderTests
{
    // Standard tuning: G2 A2 B2 C3, then C3 B2 A2 G2.
    private const string InC = "\\title \"R\" . :4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.FindScale)!;

    [Fact]
    public void NotesOfCMajor_GiveCMajorFirst_WithEveryNoteInIt()
    {
        int[] pitches = [60, 62, 64, 65, 67, 69, 71, 72, 60];

        var best = ScaleFinder.Best(pitches);

        Assert.Equal(5, best.Count);
        Assert.Equal("C Major", best[0].Name);
        Assert.Equal(1.0, best[0].Share);
        Assert.Equal("100%", best[0].ShareText);
        Assert.Equal("C Major (100% of the notes)", best[0].Label);
    }

    [Fact]
    public void NotesOfANaturalMinor_GiveANaturalMinorFirst_BecauseTheirRootIsTheMostUsedNote()
    {
        int[] pitches = [57, 59, 60, 62, 64, 65, 67, 57, 57];

        Assert.Equal("A Natural Minor", ScaleFinder.Best(pitches)[0].Name);
    }

    [Fact]
    public void EveryScaleOfTheCatalog_IsFoundFirst_FromItsOwnNotesWithItsRootPlayedTwice()
    {
        foreach (var scale in ScaleTable.All.Where(scale => scale.Intervals.Count < 12))
        {
            foreach (int root in new[] { 0, 2, 9 })
            {
                var pitches = scale.Intervals.Select(step => 48 + root + step).Append(60 + root).ToList();

                var first = ScaleFinder.Best(pitches)[0];

                Assert.True(first.Choice.Root == root && first.Choice.Scale.Mask == scale.Mask, $"{scale.Name} on {root} gave {first.Name}");
                Assert.Equal(1.0, first.Share);
            }
        }
    }

    [Fact]
    public void NotesThatFitNoScaleFully_ListTheScaleWithTheLargestShareFirst()
    {
        // 8 of the 9 notes are in C major (the C sharp is not).
        int[] pitches = [60, 60, 62, 64, 65, 67, 69, 71, 61];

        var first = ScaleFinder.Best(pitches)[0];

        Assert.Equal(8 / 9.0, first.Share, 6);
        Assert.Equal("89%", first.ShareText);
    }

    [Fact]
    public void WhenManyScalesFitAllTheNotes_TheRootThatIsMostUsedWins_ThenTheScaleWithFewerNotes()
    {
        // C D E F# G A with C played most: C Lydian holds them all with C as the root.
        int[] pitches = [60, 60, 60, 62, 64, 66, 67, 69];

        var best = ScaleFinder.Best(pitches);

        Assert.Equal("C Lydian", best[0].Name);
        Assert.All(best, fit => Assert.Equal(1.0, fit.Share));
        Assert.True(best.Zip(best.Skip(1)).All(pair => pair.First.RootShare >= pair.Second.RootShare));
    }

    [Fact]
    public void NoNotes_GiveNoScales_AndTheCountLimitsTheList()
    {
        Assert.Empty(ScaleFinder.Best([]));
        Assert.Equal(3, ScaleFinder.Best([60, 64, 67], 3).Count);
        Assert.DoesNotContain(ScaleFinder.Best([60, 61, 62, 63, 64, 65, 66, 67, 68, 69, 70], 200), fit => fit.Choice.Scale.Name == "Chromatic");
    }

    [Fact]
    public void FindScaleTool_ShowsTheBestFiveOfTheSelectedNotes_AndChangesNoMusic()
    {
        using var folder = new TempFolder("findscale");
        var screen = Open(InC);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        ScaleFinderState? shown = null;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values) { ShowScaleFinder = state => shown = state };

        var result = runner.Run(Tool(), screen);

        Assert.True(result.Success, result.Message);
        Assert.Empty(result.ChangedBars);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.NotNull(shown);
        Assert.Equal(8, shown.NoteCount);
        Assert.Equal(5, shown.Fits.Count);
        Assert.Equal(ScaleFinder.Best([43, 45, 47, 48, 48, 47, 45, 43]), shown.Fits);
        Assert.StartsWith("The best 5 scales for the 8 selected notes", shown.Heading);
        Assert.Equal("Find scale of selection…", Tool().MenuLabel);
        Assert.Equal(ScaleFinderTool.Group, Tool().Group);
        Assert.True(Tool().NoTrial);
    }

    [Fact]
    public void FindScaleTool_WithNothingSelected_IsRefusedWithAPlainSentence_AndShowsNoWindow()
    {
        using var folder = new TempFolder("findscalenone");
        var screen = Open(InC);
        bool isShown = false;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values) { ShowScaleFinder = _ => isShown = true };

        var result = runner.Run(Tool(), screen);

        Assert.False(result.Success);
        Assert.Equal("Select some notes first: the scale is found from them.", result.Message);
        Assert.False(isShown);
    }

    /// <summary>98 notes of A natural minor, A played most.</summary>
    private static List<int> ManyNotesOfAMinor()
    {
        var pitches = Enumerable.Repeat(57, 26).ToList();
        foreach (int pitch in new[] { 59, 60, 62, 64, 65, 67 })
        {
            pitches.AddRange(Enumerable.Repeat(pitch, 12));
        }

        return pitches;
    }

    [Fact]
    public void AFewPassingNotes_DoNotPutAScaleWithEightTonesFirst()
    {
        var pitches = ManyNotesOfAMinor();
        pitches.AddRange([56, 56]);

        var first = ScaleFinder.Best(pitches)[0];

        Assert.Equal("A Natural Minor", first.Name);
        Assert.Equal("98%", first.ShareText);
    }

    [Fact]
    public void ABebopScale_WithItsExtraToneAsOftenAsTheOthers_IsStillFirst()
    {
        int[] pitches = [60, 62, 64, 65, 67, 68, 69, 71, 60];

        Assert.Equal("C Bebop Major", ScaleFinder.Best(pitches)[0].Name);
    }

    [Fact]
    public void NotesOfAMinorPentatonic_ListTheFiveLinesAsBefore()
    {
        int[] pitches = [57, 60, 62, 64, 67, 57];

        var best = ScaleFinder.Best(pitches);

        Assert.Equal(["A Minor Pentatonic", "A Blues", "A Natural Minor", "A Dorian", "A Phrygian"], best.Select(fit => fit.Name));
    }
}

/// <summary>A scale of "My scales" lives in one static place while the program runs, so this runs alone.</summary>
[Collection(CustomScaleCollection.Name)]
public sealed class MelodicScaleFinderOwnScaleTests : IDisposable
{
    private readonly TempFolder folder = new("elevenscale");

    public void Dispose()
    {
        ScaleCatalog.UseCustomScales(null);
        folder.Dispose();
    }

    [Fact]
    public void AnOwnScaleWithElevenTones_DoesNotComeFirst_ForNotesThatFitAMinorButOne()
    {
        var store = new CustomScaleStore(folder.Path);
        Assert.Equal("", store.Save("All but one", CustomScaleStore.MaskOf([0, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11])));
        ScaleCatalog.UseCustomScales(store);
        // 98 notes of A natural minor with A played most, and one G sharp.
        var pitches = Enumerable.Repeat(57, 26).ToList();
        foreach (int pitch in new[] { 59, 60, 62, 64, 65, 67 })
        {
            pitches.AddRange(Enumerable.Repeat(pitch, 12));
        }

        pitches.Add(56);

        Assert.Equal("A Natural Minor", ScaleFinder.Best(pitches)[0].Name);
    }
}
