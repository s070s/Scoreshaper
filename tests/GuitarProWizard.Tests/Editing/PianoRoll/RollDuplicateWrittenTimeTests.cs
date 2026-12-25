using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// The copies of a one-bar loop that swings, is strummed or was humanized go onto the bar lines with the same timing offsets (R5-U07-001).
/// </summary>
public class RollDuplicateWrittenTimeTests
{
    private const int BarTicks = 3840;
    private const string Eighths = "3.5 5.5 3.5 5.5 3.5 5.5 3.5 5.5";
    private const string Chords = "(3.5 2.4) (3.5 2.4) (3.5 2.4) (3.5 2.4)";

    /// <summary>The loop in bar <paramref name="loopBar"/> of a song of <paramref name="bars"/> bars, with the timing offsets of the kind of loop.</summary>
    private static EditorScreen Loop(string kind, int loopBar, int bars)
    {
        string loop = kind == "strum" ? $":4 {Chords}" : $":8 {Eighths}";
        var texts = Enumerable.Range(0, bars).Select(bar => bar == loopBar ? loop : ":1 r");
        var screen = Screen(string.Join(" | ", texts) + " |");
        var beats = screen.Score.Tracks[0].Staves[0].Bars[loopBar].Voices[0].Beats.ToList();
        for (int index = 0; index < beats.Count; index++)
        {
            var notes = beats[index].Notes.ToList();
            for (int note = 0; note < notes.Count; note++)
            {
                NotePerformances.Set(notes[note], new NotePerformance(OffsetTicks: OffsetOf(kind, index, note, beats.Count)));
            }
        }

        return screen;
    }

    private static int OffsetOf(string kind, int beat, int note, int beats) => kind switch
    {
        "swing58" => beat % 2 * 76,
        "swing66" => beat % 2 * 153,
        "strum" => note * 120,
        _ => beat == 0 ? (kind == "late" ? 7 : -7) : beat == beats - 1 ? 5 : 0,
    };

    private static List<(long Written, long Offset, int Pitch, int Ticks)> Facts(EditorScreen screen)
    {
        var model = ModelOf(screen);
        return [.. Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar).Where(note => !note.IsFaint)
            .Select(note => (note.WrittenStart, note.Start - note.WrittenStart, note.Pitch, note.WrittenTicks))
            .OrderBy(fact => fact.WrittenStart).ThenBy(fact => fact.Pitch)];
    }

    /// <summary>The facts of the loop again, one bar line further for each shift of <paramref name="bars"/> (0 = the loop itself).</summary>
    private static List<(long Written, long Offset, int Pitch, int Ticks)> At(List<(long Written, long Offset, int Pitch, int Ticks)> loop, params int[] bars) =>
        [.. bars.SelectMany(bar => loop.Select(fact => (fact.Written + (bar * BarTicks), fact.Offset, fact.Pitch, fact.Ticks)))];

    public static TheoryData<string> Kinds => ["swing58", "swing66", "strum", "late", "early"];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void DuplicateAfterAndBefore_PutTheCopyOnTheBarLine(string kind)
    {
        var after = Loop(kind, loopBar: 0, bars: 2);
        var before = Loop(kind, loopBar: 1, bars: 2);
        var loop = Facts(after);
        var loopInBarTwo = Facts(before);

        ApplyAndCheckUndo(after, RollOperations.DuplicateAfter(after.Score, ModelOf(after), AllItems(after), 240).Command);
        ApplyAndCheckUndo(before, RollOperations.DuplicateBefore(before.Score, ModelOf(before), AllItems(before), 240).Command);

        Assert.Equal(At(loop, 0, 1), Facts(after));
        Assert.Equal(At(loopInBarTwo, -1, 0), Facts(before));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Repeat_PutsEveryCopyOnABarLine(string kind)
    {
        var screen = Loop(kind, loopBar: 0, bars: 3);
        var loop = Facts(screen);

        ApplyAndCheckUndo(screen, RollOperations.Repeat(screen.Score, ModelOf(screen), AllItems(screen), 2, 240).Command);

        Assert.Equal(At(loop, 0, 1, 2), Facts(screen));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void DuplicateIntoTime_PutsEveryCopyOnABarLine(string kind)
    {
        var screen = Loop(kind, loopBar: 0, bars: 3);
        var loop = Facts(screen);
        var time = new RollTimeRange(BarTicks, 3 * BarTicks);

        ApplyAndCheckUndo(screen, RollOperations.DuplicateIntoTimeSelection(screen.Score, ModelOf(screen), AllItems(screen), time, 240).Command);

        Assert.Equal(At(loop, 0, 1, 2), Facts(screen));
    }

    [Fact]
    public void DuplicateIntoTheTimeOfTheLoopItself_MakesNoSecondNoteOnAnEarlyOne()
    {
        var screen = Loop("early", loopBar: 0, bars: 2);

        var result = RollOperations.DuplicateIntoTimeSelection(screen.Score, ModelOf(screen), AllItems(screen), new RollTimeRange(0, BarTicks), 240);

        Assert.True(result.IsRefused, "a copy was made on top of the loop");
    }
}
