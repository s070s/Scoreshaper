using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// The piano roll selects single notes (a <see cref="SelectedItem"/> with a note key), never whole beats. This runs every registered tool with its
/// default settings on such note-level selections, like <see cref="AllToolsSweepTests"/>: a tool must throw nothing and either refuse cleanly
/// (the song stays exactly as it was) or change the song as one undo step that undo takes back exactly.
/// </summary>
[Collection(PatternStoreCollection.Name)]
public sealed class AllToolsSweepNoteSelectionTests : IDisposable
{
    private const string Title = "\\title \"Sweep\" . ";

    private static readonly Dictionary<string, string> Songs = new()
    {
        ["one note"] = ":4 3.6 r r r |",
        ["chord"] = ":4 (3.6 5.5 5.4) (3.6 5.5 5.4) r r |",
        ["tied"] = ":4 3.6 -.6 5.6 5.6 | :1 7.6 | -.6 |",
        ["triplet"] = ":8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} :4 3.6 5.6 7.6 |",
        ["four bars"] = ":8 3.6 5.6 7.6 8.6 5.5 7.5 8.5 7.5 | :4 (3.6 5.5) 5.6 7.6 r | :16 3.6 5.6 7.6 8.6 :8 5.5 7.5 :4 8.5 7.5 | :2 3.6 5.6 |",
        ["two tracks"] = "\\track \"A\" :4 3.6 5.6 7.6 8.6 | \\track \"B\" :4 0.5 2.5 3.5 5.5 |",
        ["drum track"] = "\\track \"Drums\" \\instrument percussion :4 36 42 38 42 | 36 r 38 r |",
        ["voice 2"] = "\\track \"A\" :4 r.4 1.6.2 r.4 | 3.6.1 | \\voice 5.5.1 | r.1 |",
    };

    private static readonly string[] Selections = ["every note", "first note", "every second note", "last note"];

    private readonly TempFolder folder = new("toolsweepnotes");
    private readonly RemapTableStore remapStore = PitchRemapTool.Store;
    private readonly TuningStore tuningStore = TuningTool.Store;
    private readonly BendPresetStore bendStore = BendTool.Store;
    private readonly KeyswitchMapStore keyswitchStore = KeyswitchTool.Store;
    private readonly PatternLibraryStore patternStore = PatternLibraryTool.Store;
    private readonly TrackRangeStore rangeStore = TrackRanges.Store;

    // The tools keep their saved items in static stores; the sweep gives them an empty folder of its own so it never reads or writes the real ones.
    public AllToolsSweepNoteSelectionTests()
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

    public static TheoryData<string, string, string> Cases()
    {
        var cases = new TheoryData<string, string, string>();
        foreach (var tool in EditorTools.Registry.All.Where(tool => tool.Id != RepeatLastTool.Id))
        {
            foreach (string song in Songs.Keys)
            {
                foreach (string selection in Selections)
                {
                    cases.Add(tool.Id, song, selection);
                }
            }
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Tool_OnNotesSelectedAsTheRollDoes_RefusesCleanlyOrChangesAsOneUndoStep(string toolId, string songName, string selectionName)
    {
        string problem = Problem(EditorTools.Registry.ForId(toolId)!, Songs[songName], selectionName);

        Assert.True(problem == "", $"{toolId} on '{songName}' with {selectionName} selected: {problem}");
    }

    [Fact]
    public void Selection_IsMadeOfNoteItems()
    {
        var screen = Open(Songs["chord"], "every note");

        Assert.NotEmpty(screen.Selection.Items);
        Assert.All(screen.Selection.Items, item => Assert.NotNull(item.NoteKey));
    }

    private static EditorScreen Open(string alphaTex, string selectionName)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Title + alphaTex), "", SongPlace.New, [], []));
        var notes = screen.Score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars)
            .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();
        var picked = selectionName switch
        {
            "first note" => notes.Take(1),
            "last note" => notes.TakeLast(1),
            "every second note" => notes.Where((note, index) => index % 2 == 0),
            _ => notes,
        };
        screen.Selection.SelectNotes(picked);
        return screen;
    }

    private static string Problem(EditorTool tool, string alphaTex, string selectionName)
    {
        var screen = Open(alphaTex, selectionName);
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
}
