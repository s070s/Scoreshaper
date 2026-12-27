using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-ISS-LENGTH-BY: Shorten by and Lengthen by in the score (note value, milliseconds, percent; written as the closest valid note value) and in the piano roll (grid steps, milliseconds, percent), one undo step each.</summary>
public sealed class LengthByTests
{
    // Quarter notes at 120 beats per minute: a quarter is 960 ticks and 500 ms.
    private const string Song = "\\title \"T\" \\tempo 120 . :4 0.6 2.6 3.6 5.6 | :4 7.6 7.6 7.6 7.6 |";
    private const int Quarter = 960;
    private const int ShortestTicks = 60;

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.Restore([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], new BeatPosition(0, 0, 0, 0, 0));
        return screen;
    }

    private static EditorTool Tool(EditorAction action) => EditorTools.Registry.ForAction(action)!;

    private static string FirstBeat(EditorScreen screen)
    {
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        return $"{(int)beat.Duration}{new string('.', (int)beat.Dots)}";
    }

    private static List<string> BarOne(EditorScreen screen) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => $"{(beat.Notes.Count == 0 ? "r" : "n")}{(int)beat.Duration}{new string('.', (int)beat.Dots)}")];

    private static ToolValues Score(EditorAction action, string unit, string key, string value) =>
        ToolValues.Defaults(Tool(action).Fields).With("unit", unit).With(key, value);

    // ----- The score -----

    [Fact]
    public void Score_Shorten_ByANoteValue_KeepsTheStartAndLeavesRests()
    {
        var screen = Open();
        var values = Score(EditorAction.ShortenBy, "Note value", "value", "1/8");

        Assert.True(Tool(EditorAction.ShortenBy).Run(screen, values).Success);

        Assert.Equal(["n8", "r8", "n4", "n4", "n4"], BarOne(screen));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Score_Lengthen_ByANoteValue_PushesTheMusicOn()
    {
        var screen = Open();
        var values = Score(EditorAction.LengthenBy, "Note value", "value", "1/4");

        Assert.True(Tool(EditorAction.LengthenBy).Run(screen, values).Success);

        Assert.Equal("2", FirstBeat(screen));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Score_Shorten_ByMilliseconds_IsWrittenAsTheClosestValidNoteValue_WithADotWhenThatIsCloser()
    {
        var screen = Open();

        // 150 ms is 288 ticks at 120 bpm: 960 - 288 = 672, closest to a dotted eighth (720), not to an eighth (480).
        Assert.True(Tool(EditorAction.ShortenBy).Run(screen, Score(EditorAction.ShortenBy, "Milliseconds", "milliseconds", "150")).Success);

        Assert.Equal("8.", FirstBeat(screen));
    }

    [Fact]
    public void Score_Shorten_ByExactlyHalfAQuarterInMilliseconds_IsAnEighth()
    {
        var screen = Open();

        Assert.True(Tool(EditorAction.ShortenBy).Run(screen, Score(EditorAction.ShortenBy, "Milliseconds", "milliseconds", "250")).Success);

        Assert.Equal("8", FirstBeat(screen));
    }

    [Fact]
    public void Score_Lengthen_ByPercent_IsWrittenAsTheClosestValidNoteValue()
    {
        var screen = Open();

        // 150 percent of a quarter is 1440 ticks: a dotted quarter.
        Assert.True(Tool(EditorAction.LengthenBy).Run(screen, Score(EditorAction.LengthenBy, "Percent", "percent", "50")).Success);

        Assert.Equal("4.", FirstBeat(screen));
    }

    [Fact]
    public void Score_Shorten_ByPercent_HalvesTheWrittenLength()
    {
        var screen = Open();

        Assert.True(Tool(EditorAction.ShortenBy).Run(screen, Score(EditorAction.ShortenBy, "Percent", "percent", "50")).Success);

        Assert.Equal("8", FirstBeat(screen));
    }

    [Fact]
    public void Score_Shorten_ByMoreThanTheLength_StopsAtTheShortestNoteValue()
    {
        var screen = Open();

        Assert.True(Tool(EditorAction.ShortenBy).Run(screen, Score(EditorAction.ShortenBy, "Note value", "value", "1/1")).Success);

        Assert.Equal("64", FirstBeat(screen));
    }

    [Fact]
    public void Score_AnAmountThatKeepsTheWrittenLength_IsRefused_AndChangesNothing()
    {
        var screen = Open();

        // 10 ms is 19 ticks: 941 is still closest to a quarter.
        var result = Tool(EditorAction.ShortenBy).Run(screen, Score(EditorAction.ShortenBy, "Milliseconds", "milliseconds", "10"));

        Assert.False(result.Success);
        Assert.Equal("No selected note changes with this amount.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Score_UndoGivesTheBarBack_InOneStep()
    {
        var screen = Open();
        var before = BarOne(screen);

        Assert.True(Tool(EditorAction.LengthenBy).Run(screen, Score(EditorAction.LengthenBy, "Percent", "percent", "100")).Success);
        Assert.NotEqual(before, BarOne(screen));
        Assert.True(screen.Undo().Success);

        Assert.Equal(before, BarOne(screen));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Score_Preview_SaysHowManyBeatsAndHowMuch()
    {
        var screen = Open();
        var tool = Tool(EditorAction.ShortenBy);

        Assert.Equal("1 beat is made 1/16 shorter, written as the closest note value.", tool.Preview!(screen, ToolValues.Defaults(tool.Fields)));
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        Assert.All(Tool(EditorAction.LengthenBy).Fields, field => Assert.Equal("", field.Problem(field.Default)));
    }

    [Fact]
    public void Score_ShortenPercent_StopsAtOneHundred_LengthenGoesHigher()
    {
        var shorten = Tool(EditorAction.ShortenBy).Fields.Single(field => field.Key == "percent");
        var lengthen = Tool(EditorAction.LengthenBy).Fields.Single(field => field.Key == "percent");

        Assert.Equal(100, shorten.Max);
        Assert.Equal(1000, lengthen.Max);
    }

    // ----- The piano roll -----

    private static EditorScreen OpenRoll(string grid = "1/16")
    {
        var screen = Open();
        screen.Selection.Clear();
        screen.RollGridChoice = RollChoices.GridStepNamed(grid);
        screen.Selection.SelectNotes(RollNotesOf(screen).Skip(1).Take(2));
        return screen;
    }

    /// <summary>A song whose first note has a quarter rest after it, so it can grow (a note in one voice cannot sound into the next note).</summary>
    private static EditorScreen OpenRollWithRoom(string grid)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" \\tempo 120 . :4 0.6 r 2.6 r |"), "", SongPlace.New, [], []));
        screen.RollGridChoice = RollChoices.GridStepNamed(grid);
        screen.Selection.SelectNotes(RollNotesOf(screen).Take(1));
        return screen;
    }

    private static List<Note> RollNotesOf(EditorScreen screen) => [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes)];

    private static List<int> SoundTicks(EditorScreen screen) =>
        [.. RollModel.Build(screen.Score, 0, 0, 0).NotesInBar(0).OrderBy(note => note.Start).Select(note => note.SoundTicks)];

    private static ToolValues Roll(EditorAction action, string unit, string key, string value) =>
        ToolValues.Defaults(Tool(action).Fields).With("unit", unit).With(key, value);

    [Fact]
    public void Roll_Shorten_ByGridSteps_ChangesTheSelectedNotesOnly()
    {
        var screen = OpenRoll();

        Assert.True(Tool(EditorAction.RollShortenBy).Run(screen, Roll(EditorAction.RollShortenBy, "Grid steps", "steps", "1")).Success);

        Assert.Equal([Quarter, Quarter - 240, Quarter - 240, Quarter], SoundTicks(screen));
    }

    [Fact]
    public void Roll_Lengthen_ByGridSteps_UsesTheRollsGridStep()
    {
        var screen = OpenRollWithRoom("1/8");

        Assert.True(Tool(EditorAction.RollLengthenBy).Run(screen, Roll(EditorAction.RollLengthenBy, "Grid steps", "steps", "1")).Success);

        Assert.Equal(Quarter + 480, SoundTicks(screen)[0]);
    }

    [Fact]
    public void Roll_Lengthen_ByMilliseconds_ConvertsAtTheTempo()
    {
        var screen = OpenRollWithRoom("1/16");

        // 250 ms at 120 bpm is 480 ticks.
        Assert.True(Tool(EditorAction.RollLengthenBy).Run(screen, Roll(EditorAction.RollLengthenBy, "Milliseconds", "milliseconds", "250")).Success);

        Assert.Equal(Quarter + 480, SoundTicks(screen)[0]);
    }

    [Fact]
    public void Roll_Shorten_ByPercent_IsAPercentOfEachNotesOwnLength()
    {
        var screen = OpenRoll();

        Assert.True(Tool(EditorAction.RollShortenBy).Run(screen, Roll(EditorAction.RollShortenBy, "Percent", "percent", "25")).Success);

        Assert.Equal([Quarter, 720, 720, Quarter], SoundTicks(screen));
    }

    [Fact]
    public void Roll_Shorten_ByMoreThanTheLength_StopsAtTheShortestNote()
    {
        var screen = OpenRoll("1/4");

        Assert.True(Tool(EditorAction.RollShortenBy).Run(screen, Roll(EditorAction.RollShortenBy, "Grid steps", "steps", "3")).Success);

        Assert.Equal(ShortestTicks, SoundTicks(screen)[1]);
    }

    [Fact]
    public void Roll_UndoIsOneStep()
    {
        var screen = OpenRoll();
        var before = SoundTicks(screen);

        Assert.True(Tool(EditorAction.RollLengthenBy).Run(screen, Roll(EditorAction.RollLengthenBy, "Percent", "percent", "50")).Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);

        Assert.Equal(before, SoundTicks(screen));
    }

    [Fact]
    public void Roll_WithNothingSelected_SaysSelectNotesFirst()
    {
        var screen = OpenRoll();
        screen.Selection.Clear();

        var result = Tool(EditorAction.RollShortenBy).Run(screen, ToolValues.Defaults(Tool(EditorAction.RollShortenBy).Fields));

        Assert.False(result.Success);
        Assert.Equal("Select notes first.", result.Message);
    }

    [Fact]
    public void Roll_Preview_NamesTheGridStep_AndTheRollTwinsAreInTheNoteMenu()
    {
        var screen = OpenRoll();
        var tool = Tool(EditorAction.RollShortenBy);

        Assert.Equal("2 notes are made 1 grid step (1/16) shorter.", tool.Preview!(screen, ToolValues.Defaults(tool.Fields)));
        Assert.Contains(EditorAction.RollShortenBy, RollNoteTools.NoteMenuActions);
        Assert.Contains(EditorAction.RollLengthenBy, RollNoteTools.NoteMenuActions);
        Assert.True(EditorTools.Registry.IsRollTool(tool));
    }

    private static EditorScreen OpenRollWithAClippedNote(int chosen)
    {
        var screen = Open();
        screen.Selection.Clear();
        screen.RollGridChoice = RollChoices.GridStepNamed("1/16");
        NotePerformances.Set(RollNotesOf(screen)[0], new NotePerformance(LengthTicks: 40));
        screen.Selection.SelectNotes(RollNotesOf(screen).Take(chosen));
        return screen;
    }

    [Fact]
    public void Roll_Shorten_LeavesANoteShorterThanA64th_WhileTheOthersGetShorter()
    {
        var screen = OpenRollWithAClippedNote(chosen: 2);

        var result = Tool(EditorAction.RollShortenBy).Run(screen, Roll(EditorAction.RollShortenBy, "Percent", "percent", "25"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([40, 720, Quarter, Quarter], SoundTicks(screen));
    }

    [Fact]
    public void Roll_Shorten_OfAClippedNoteAlone_IsRefused()
    {
        var screen = OpenRollWithAClippedNote(chosen: 1);

        var result = Tool(EditorAction.RollShortenBy).Run(screen, Roll(EditorAction.RollShortenBy, "Percent", "percent", "25"));

        Assert.Equal("No selected note changes with this amount.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Score_A128th_IsNotMadeLongerByShortening_AndLengthensAsBefore()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :128 0.6 :4 r r r |"), "", SongPlace.New, [], []));
        screen.Selection.Restore([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], new BeatPosition(0, 0, 0, 0, 0));

        var shortened = Tool(EditorAction.ShortenBy).Run(screen, Score(EditorAction.ShortenBy, "Percent", "percent", "25"));

        Assert.Equal("No selected note changes with this amount.", shortened.Message);
        Assert.Equal("128", FirstBeat(screen));
        Assert.True(Tool(EditorAction.LengthenBy).Run(screen, Score(EditorAction.LengthenBy, "Note value", "value", "1/8")).Success);
        Assert.Equal("8", FirstBeat(screen));
    }
}
