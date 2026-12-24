using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// Runs every registered tool with its default settings on many kinds of music, so no tool can throw, half-change a song, or refuse without
/// saying why. A tool may refuse (the song then stays exactly as it was) or change the song as one undo step that undo takes back fully,
/// without making a bar too long or too short that was right before. <see cref="KnownGaps"/> lists the pairs that still fail; it may
/// only shrink: a listed pair that passes fails the test until its line is removed.
/// </summary>
[Collection(PatternStoreCollection.Name)]
public sealed class AllToolsSweepTests : IDisposable
{
    private const string Title = "\\title \"Sweep\" . ";

    private static readonly Dictionary<string, Fixture> Fixtures = new Fixture[]
    {
        new("one note", ":4 3.6 r r r |", Select.Song),
        new("chord", ":4 (3.6 5.5 5.4) (3.6 5.5 5.4) r r |", Select.Song),
        new("one note of a chord", ":4 (3.6 5.5 5.4) r r r |", Select.FirstNote),
        new("rests", ":4 r r r r | r r r r |", Select.Song),
        new("tied", ":4 3.6 -.6 5.6 5.6 | :1 7.6 | -.6 |", Select.Song),
        new("triplet", ":8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} :4 3.6 5.6 7.6 |", Select.Song),
        new("four bars", ":8 3.6 5.6 7.6 8.6 5.5 7.5 8.5 7.5 | :4 (3.6 5.5) 5.6 7.6 r | :16 3.6 5.6 7.6 8.6 :8 5.5 7.5 :4 8.5 7.5 | :2 3.6 5.6 |", Select.Song),
        new("two tracks", "\\track \"A\" :4 3.6 5.6 7.6 8.6 | \\track \"B\" :4 0.5 2.5 3.5 5.5 |", Select.Song),
        new("drum track", "\\track \"Drums\" \\instrument percussion :4 36 42 38 42 | 36 r 38 r |", Select.Song),
        new("voice 2", "\\track \"A\" :4 r.4 1.6.2 r.4 | 3.6.1 | \\voice 5.5.1 | r.1 |", Select.Song),
        new("empty", "r.1 |", Select.Song),
        new("mix", "\\track \"G\" :8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} :4 (3.6 5.5) -.6 r | \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |", Select.Song),
    }.ToDictionary(fixture => fixture.Name);

    /// <summary>
    /// Pairs of tool id and fixture name that still break a rule above, with the rule they break. The 2.2.0 skip-and-report work (SK1-SK3)
    /// empties this list; never add to it.
    /// </summary>
    private static readonly HashSet<(string Tool, string Fixture)> KnownGaps =
    [
    ];

    private readonly TempFolder folder = new("toolsweep");
    private readonly RemapTableStore remapStore = PitchRemapTool.Store;
    private readonly TuningStore tuningStore = TuningTool.Store;
    private readonly BendPresetStore bendStore = BendTool.Store;
    private readonly KeyswitchMapStore keyswitchStore = KeyswitchTool.Store;
    private readonly PatternLibraryStore patternStore = PatternLibraryTool.Store;
    private readonly TrackRangeStore rangeStore = TrackRanges.Store;

    private enum Select
    {
        Song,
        FirstNote,
    }

    // The tools keep their saved items in static stores; the sweep gives them an empty folder of its own so it never reads or writes the real ones.
    public AllToolsSweepTests()
    {
        PitchRemapTool.Store = new RemapTableStore(folder.Path);
        TuningTool.Store = new TuningStore(folder.Path);
        BendTool.Store = new BendPresetStore(folder.Path);
        KeyswitchTool.Store = new KeyswitchMapStore(folder.Path);
        PatternLibraryTool.Store = new PatternLibraryStore(folder.Path);
        TrackRanges.Store = new TrackRangeStore(folder.Path);
    }

    public void Dispose()
    {
        PitchRemapTool.Store = remapStore;
        TuningTool.Store = tuningStore;
        BendTool.Store = bendStore;
        KeyswitchTool.Store = keyswitchStore;
        PatternLibraryTool.Store = patternStore;
        TrackRanges.Store = rangeStore;
        folder.Dispose();
    }

    public static TheoryData<string, string> Pairs()
    {
        var pairs = new TheoryData<string, string>();
        foreach (var tool in EditorTools.Registry.All.Where(tool => tool.Id != RepeatLastTool.Id))
        {
            foreach (string fixture in Fixtures.Keys)
            {
                pairs.Add(tool.Id, fixture);
            }
        }

        return pairs;
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Tool_WithDefaults_RefusesCleanlyOrChangesAsOneUndoStep(string toolId, string fixtureName)
    {
        string problem = Problem(EditorTools.Registry.ForId(toolId)!, Fixtures[fixtureName]);

        if (KnownGaps.Contains((toolId, fixtureName)))
        {
            Assert.True(problem != "", $"{toolId} on '{fixtureName}' passes now: remove it from KnownGaps.");
            return;
        }

        Assert.True(problem == "", $"{toolId} on '{fixtureName}': {problem}");
    }

    [Fact]
    public void KnownGaps_NameOnlyRealToolsAndFixtures()
    {
        Assert.All(KnownGaps, gap =>
        {
            Assert.NotNull(EditorTools.Registry.ForId(gap.Tool));
            Assert.True(Fixtures.ContainsKey(gap.Fixture), gap.Fixture);
        });
    }

    public static TheoryData<string, string> SelectionPairs()
    {
        var pairs = new TheoryData<string, string>();
        var tools = EditorTools.Registry.All.Where(tool => tool.Needs == ToolNeeds.Selection && tool.Id != RepeatLastTool.Id);
        foreach (var tool in tools)
        {
            foreach (string fixture in Fixtures.Keys)
            {
                pairs.Add(tool.Id, fixture);
            }
        }

        return pairs;
    }

    /// <summary>Redo makes the same change again, whatever is selected by then; a tool that did nothing here has nothing to redo.</summary>
    [Theory]
    [MemberData(nameof(SelectionPairs))]
    public void Redo_AfterTheSelectionChanged_GivesTheSameSongAsTheFirstRun(string toolId, string fixtureName)
    {
        var tool = EditorTools.Registry.ForId(toolId)!;
        var fixture = Fixtures[fixtureName];
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Title + fixture.AlphaTex), "", SongPlace.New, [], []));
        SelectFor(screen, fixture.Selection);
        if (!tool.Run(screen, ToolValues.Defaults(tool.Fields)).Success || screen.History.UndoSteps != 1)
        {
            return;
        }

        var after = EditTestHelper.SavedContent(screen.Score);
        // A second step behind the tool's: a redo that is refused would throw it away too.
        Assert.True(screen.Apply(new InsertBarsCommand(screen.Score.MasterBars.Count, 1)).Success);
        screen.Undo();
        screen.Undo();

        SelectLastNote(screen);
        AssertRedoRepeats(screen, after, "with another note selected");

        screen.Undo();
        screen.Selection.Clear();
        AssertRedoRepeats(screen, after, "with nothing selected");
    }

    private static void SelectLastNote(EditorScreen screen)
    {
        screen.Selection.Clear();
        var notes = screen.Score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars)
            .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();
        if (notes.Count > 0)
        {
            screen.Selection.SelectNote(notes[^1]);
        }
    }

    private static void AssertRedoRepeats(EditorScreen screen, Dictionary<string, string> after, string when)
    {
        var redo = screen.Redo();

        Assert.True(redo.Success, $"redo {when}: {redo.Message}");
        Assert.True(SameContent(after, EditTestHelper.SavedContent(screen.Score)), $"redo {when} changed other notes than the first run");
        Assert.Equal(1, screen.History.RedoSteps);
    }

    private static string Problem(EditorTool tool, Fixture fixture)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Title + fixture.AlphaTex), "", SongPlace.New, [], []));
        SelectFor(screen, fixture.Selection);
        var before = EditTestHelper.SavedContent(screen.Score);
        var problemsBefore = LengthProblems(screen.Score);

        EditResult result;
        try
        {
            result = tool.Run(screen, ToolValues.Defaults(tool.Fields));
        }
        catch (Exception exception)
        {
            return $"threw {exception.GetType().Name}: {exception.Message}";
        }

        return result.Success ? CheckChange(screen, before, problemsBefore) : CheckRefusal(screen, result, before);
    }

    private static void SelectFor(EditorScreen screen, Select selection)
    {
        if (selection == Select.FirstNote)
        {
            screen.Selection.SelectNote(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0]);
            return;
        }

        screen.Selection.SelectSong(screen.Score);
    }

    private static string CheckRefusal(EditorScreen screen, EditResult result, Dictionary<string, string> before)
    {
        if (string.IsNullOrWhiteSpace(result.Message))
        {
            return "refused without a sentence";
        }

        if (screen.History.UndoSteps != 0)
        {
            return $"refused (\"{result.Message}\") but left an undo step";
        }

        return SameContent(before, EditTestHelper.SavedContent(screen.Score)) ? "" : $"refused (\"{result.Message}\") but changed the song";
    }

    private static string CheckChange(EditorScreen screen, Dictionary<string, string> before, HashSet<string> problemsBefore)
    {
        if (screen.History.UndoSteps > 1)
        {
            return $"made {screen.History.UndoSteps} undo steps";
        }

        var newProblems = LengthProblems(screen.Score).Except(problemsBefore).ToList();
        if (newProblems.Count > 0)
        {
            return "made wrong bar lengths: " + string.Join("; ", newProblems);
        }

        string midiProblem = OutputValidator.CheckMidi(MidiWriter.ToBytes(screen.Score));
        if (midiProblem != "")
        {
            return "the changed song does not save as MIDI: " + midiProblem;
        }

        // A success without an undo step must not have changed the song (nothing could undo it); with one, undo must take it all back.
        bool hasStep = screen.History.UndoSteps == 1;
        if (hasStep && !screen.Undo().Success)
        {
            return "undo failed";
        }

        if (SameContent(before, EditTestHelper.SavedContent(screen.Score)))
        {
            return "";
        }

        return hasStep ? "undo did not restore the song" : "changed the song without an undo step";
    }

    private static bool SameContent(Dictionary<string, string> first, Dictionary<string, string> second) =>
        first.Count == second.Count && first.All(entry => second.TryGetValue(entry.Key, out string? value) && value == entry.Value);

    private static HashSet<string> LengthProblems(Score score) =>
        BarRules.FindLengthProblems(score).Select(problem => problem.ToString()).ToHashSet();

    private sealed record Fixture(string Name, string AlphaTex, Select Selection);
}
