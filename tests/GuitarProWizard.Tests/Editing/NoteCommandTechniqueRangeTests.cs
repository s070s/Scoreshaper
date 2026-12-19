using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// Apply a technique over a range (SS-ED4-TECH-BULK): let ring or palm mute, on or off only, on the chosen strings in the chosen bars; one undo step; the notes outside the
/// range are untouched; a range with no notes, a track without strings and a wrong way round range are refused; the tool has no key.
/// </summary>
public class NoteCommandTechniqueRangeTests
{
    private const string Header = "\\title \"T\" . ";
    private const string Song = Header + "\\track \"A\" :4 0.6 2.5 3.4 0.3 | 0.6 2.5 3.4 0.3 | 0.6 0.6 0.6 0.6 |";
    private const string RingingSong = Header + "\\track \"A\" :4 0.6 {lr} 2.5 {lr} 3.4 {lr} 0.3 {lr} | 0.6 {lr} 2.5 {lr} 3.4 {lr} 0.3 {lr} |";
    private const string DrumSong = Header + "\\track \"D\" \\instrument percussion :4 r 42 38 42 |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, params (string Key, string Text)[] settings)
    {
        var tool = EditorTools.Registry.ForId("technique-over-range")!;
        var values = settings.Aggregate(ToolValues.Defaults(tool.Fields), (current, setting) => current.With(setting.Key, setting.Text));
        return tool.Run(screen, values);
    }

    private static List<Note> Notes(EditorScreen screen, int bar) => [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Notes)];

    /// <summary>The bar's notes as one flag each: true where the technique is on.</summary>
    private static List<bool> Marks(EditorScreen screen, int bar, Func<Note, bool> has) => [.. Notes(screen, bar).Select(has)];

    private static bool PalmMute(Note note) => note.IsPalmMute || note.Beat.IsPalmMute;

    private static bool LetRing(Note note) => note.IsLetRing || note.Beat.IsLetRing;

    private static Dictionary<string, string> Content(EditorScreen screen) => EditTestHelper.SavedContent(screen.Score);

    [Fact]
    public void PalmMuteOn_MarksOnlyTheNotesOnTheChosenStringsInTheChosenBars_AsOneUndoStep()
    {
        var screen = Open(Song);
        var before = Content(screen);

        var result = Run(screen, ("technique", "Palm mute"), ("state", "On"), ("firstBar", "1"), ("lastBar", "2"), ("highestString", "4"), ("lowestString", "6"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([true, true, true, false], Marks(screen, 0, PalmMute));
        Assert.Equal([true, true, true, false], Marks(screen, 1, PalmMute));
        Assert.Equal([false, false, false, false], Marks(screen, 2, PalmMute));
        Assert.Equal([false, false, false, false], Marks(screen, 0, LetRing));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
        Assert.Equal([false, false, false, false], Marks(screen, 0, PalmMute));
        var redone = screen.Redo();
        Assert.True(redone.Success, redone.Message);
        Assert.Equal([true, true, true, false], Marks(screen, 1, PalmMute));
    }

    [Fact]
    public void LetRingOff_ClearsOnlyTheNotesOnTheChosenStrings_AndUndoPutsItBack()
    {
        var screen = Open(RingingSong);
        var before = Content(screen);

        var result = Run(screen, ("technique", "Let ring"), ("state", "Off"), ("firstBar", "2"), ("lastBar", "2"), ("highestString", "1"), ("lowestString", "5"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([true, true, true, true], Marks(screen, 0, LetRing));
        Assert.Equal([true, false, false, false], Marks(screen, 1, LetRing));

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
        Assert.Equal([true, true, true, true], Marks(screen, 1, LetRing));
    }

    [Fact]
    public void PalmMuteOff_TakesTheMarkOffOneNoteOfAChord_AndKeepsItOnTheOtherNote()
    {
        var screen = Open(Header + "\\track \"A\" :4 (0.6 {pm} 2.5 {pm}) 3.4 r r |");
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

        var result = Run(screen, ("technique", "Palm mute"), ("state", "Off"), ("highestString", "6"), ("lowestString", "6"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([false, true], beat.Notes.OrderBy(note => note.String).Select(note => note.IsPalmMute).ToList());
    }

    [Fact]
    public void ARangeWithNoNotes_ANoteThatAlreadyHasIt_AWrongWayRoundRange_AndATrackWithoutStrings_AreRefused()
    {
        var screen = Open(Song);
        var before = Content(screen);

        var noNotes = Run(screen, ("firstBar", "3"), ("lastBar", "3"), ("highestString", "1"), ("lowestString", "2"));
        var wrongStrings = Run(screen, ("highestString", "5"), ("lowestString", "2"));
        var wrongBars = Run(screen, ("firstBar", "3"), ("lastBar", "1"));
        var pastTheEnd = Run(screen, ("firstBar", "9"), ("lastBar", "12"));
        var alreadyOff = Run(screen, ("state", "Off"));
        var drums = Open(DrumSong);
        var onDrums = Run(drums);

        Assert.False(noNotes.Success);
        Assert.Contains("no notes on those strings", noNotes.Message, StringComparison.Ordinal);
        Assert.False(wrongStrings.Success);
        Assert.False(wrongBars.Success);
        Assert.False(pastTheEnd.Success);
        Assert.False(alreadyOff.Success);
        Assert.False(onDrums.Success);
        Assert.Equal(before, Content(screen));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void TheWindowOpensOnTheSelectedBars_AndEveryStringOfTheTrack()
    {
        var screen = Open(Song);
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 2);
        var tool = EditorTools.Registry.ForId("technique-over-range")!;

        var start = tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text);

        Assert.Equal("2", start["firstBar"]);
        Assert.Equal("3", start["lastBar"]);
        Assert.Equal("6", start["lowestString"]);
    }

    [Fact]
    public void TheTool_IsInTheStringsGroup_WithNoKey()
    {
        var tool = EditorTools.Registry.ForId("technique-over-range")!;

        Assert.Equal("Apply technique over range", tool.Label);
        Assert.Equal(TuningTool.Group, tool.Group);
        Assert.Equal("", EditorKeys.ShortcutOf(tool.Action));
    }
}
