using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using Melanchall.DryWetMidi.Interaction;
using MidiFile = Melanchall.DryWetMidi.Core.MidiFile;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// The piano roll's copy, flip, re-time and gate commands (FR-E10, E44, E18, E19, E20, E22, E43): what each makes, that it is one undo step that
/// restores the song, and the tied, chord and tuplet cases. Songs are 4/4 on a guitar (string 6 = alphaTab string 1 = E2, pitch 40).
/// </summary>
public class PianoRollEditCommandTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int BarTicks = 3840;
    private const int LowestString = 1;
    private const string Guitar = ":4 0.6 2.6 5.6 r |";
    private const string TripletsThenQuarters = ":8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} :4 3.6 5.6 7.6 |";
    private const string DrumKit = "\\track \"Drums\" \\instrument percussion :4 36 42 38 42 |";

    private static EditorScreen Open(string alphaTex, int tempo = 120) =>
        new(new EditorSong(TestSongs.FromAlphaTex($"\\title \"T\" \\tempo {tempo} . " + alphaTex), "", SongPlace.New, [], []));

    private static RollModel ModelOf(Score score) => RollModel.Build(score, 0, 0);

    private static List<RollNote> Sorted(RollModel model) =>
        [.. model.NotesIn(0, model.Time.SongEnd + 1, 0, 127).OrderBy(note => note.Start).ThenBy(note => note.Pitch).ThenBy(note => note.NoteKey)];

    /// <summary>Every note as "start+soundLength:pitch", in time order.</summary>
    private static string Text(Score score) => string.Join(" ", Sorted(ModelOf(score)).Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}"));

    private static List<SelectedItem> Pick(Score score, params int[] noteNumbers)
    {
        var notes = Sorted(ModelOf(score));
        return [.. noteNumbers.Select(number => notes[number].Item)];
    }

    private static List<SelectedItem> PickAll(Score score) => [.. Sorted(ModelOf(score)).Select(note => note.Item)];

    private static void AssertDone(EditorScreen screen, RollOperationResult result)
    {
        Assert.False(result.IsRefused, result.Refusal);
        var applied = screen.Apply(result.Command!);
        Assert.True(applied.Success, applied.Message);
    }

    private static void AssertRefused(RollOperationResult result, string sentence)
    {
        Assert.True(result.IsRefused);
        Assert.Contains(sentence, result.Refusal);
    }

    private static EditResult RunTool(EditorScreen screen, string toolId, params (string Key, string Text)[] settings)
    {
        var tool = EditorTools.Registry.ForId(toolId)!;
        var values = settings.Aggregate(ToolValues.Defaults(tool.Fields), (current, setting) => current.With(setting.Key, setting.Text));
        return tool.Run(screen, values);
    }

    private static Note FirstNote(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.First(beat => beat.Notes.Count > 0).Notes[0];

    // ----- Duplicate before (FR-E10) -----

    [Fact]
    public void DuplicateBefore_PutsCopiesRightBeforeTheSelection_AndKeepsTheOriginals()
    {
        var screen = Open(":4 r r 0.6 2.6 |");
        var result = RollOperations.DuplicateBefore(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Quarter);

        AssertDone(screen, result);

        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Quarter}:42 {2 * Quarter}+{Quarter}:40 {3 * Quarter}+{Quarter}:42", Text(screen.Score));
        Assert.Equal(2, result.Command!.Placed.Count);
    }

    [Fact]
    public void DuplicateBefore_WithNotEnoughRoomBeforeTheSong_IsRefused_AndChangesNothing()
    {
        var screen = Open(Guitar);

        AssertRefused(RollOperations.DuplicateBefore(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Quarter), "before the beginning of the song");
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void DuplicateBefore_OfAChord_KeepsItOneBeat()
    {
        var screen = Open(":4 r (0.6 0.5) r r |");

        AssertDone(screen, RollOperations.DuplicateBefore(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Quarter));

        Assert.Equal($"0+{Quarter}:40 0+{Quarter}:45 {Quarter}+{Quarter}:40 {Quarter}+{Quarter}:45", Text(screen.Score));
        Assert.Equal(2, screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count(beat => beat.Notes.Count == 2));
    }

    [Fact]
    public void DuplicateBefore_OfATiedChain_CopiesTheWholeChain()
    {
        var screen = Open(":4 r r 0.6 -.6 |");

        AssertDone(screen, RollOperations.DuplicateBefore(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Quarter));

        Assert.Equal($"0+{2 * Quarter}:40 {2 * Quarter}+{2 * Quarter}:40", Text(screen.Score));
    }

    [Fact]
    public void DuplicateBefore_OfTupletNotes_LeavesThemAndSaysWhy()
    {
        var screen = Open(TripletsThenQuarters);
        var result = RollOperations.DuplicateBefore(screen.Score, ModelOf(screen.Score), Pick(screen.Score, 0, 1), Quarter);

        Assert.True(result.IsRefused);
        Assert.Contains("Nothing was changed", result.Refusal);
    }

    [Fact]
    public void DuplicateBefore_IsOneUndoStepThatRestoresTheSong()
    {
        var screen = Open(":4 r r 0.6 2.6 |");
        var result = RollOperations.DuplicateBefore(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Quarter);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
    }

    // ----- Duplicate into time (FR-E44) -----

    [Fact]
    public void DuplicateIntoTimeSelection_RepeatsTheSelectionUntilTheTimeIsFull()
    {
        var screen = Open(":4 0.6 r r r | r r r r |");
        var result = RollOperations.DuplicateIntoTimeSelection(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), new RollTimeRange(BarTicks, 2 * BarTicks), Quarter);

        AssertDone(screen, result);

        Assert.Equal($"0+{Quarter}:40 {BarTicks}+{Quarter}:40 {BarTicks + Quarter}+{Quarter}:40 {BarTicks + 2 * Quarter}+{Quarter}:40 {BarTicks + 3 * Quarter}+{Quarter}:40", Text(screen.Score));
        Assert.Equal(4, result.Command!.Placed.Count);
    }

    [Fact]
    public void DuplicateIntoTimeSelection_CutsANoteThatRunsOverTheEnd()
    {
        var screen = Open(":4 0.6 r r r | r r r r |");

        AssertDone(screen, RollOperations.DuplicateIntoTimeSelection(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), new RollTimeRange(BarTicks, BarTicks + Eighth), Quarter));

        Assert.Equal($"0+{Quarter}:40 {BarTicks}+{Eighth}:40", Text(screen.Score));
    }

    [Fact]
    public void DuplicateIntoTimeSelection_DoesNotCopyOntoTheSelectedNoteItself()
    {
        var screen = Open(":4 0.6 r r r |");
        var result = RollOperations.DuplicateIntoTimeSelection(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), new RollTimeRange(0, BarTicks), Quarter);

        AssertDone(screen, result);

        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Quarter}:40 {2 * Quarter}+{Quarter}:40 {3 * Quarter}+{Quarter}:40", Text(screen.Score));
        Assert.Equal(3, result.Command!.Placed.Count);
    }

    /// <summary>Two bars of eighths, the last one ending a sixteenth or nothing before the bar line, then eight empty bars.</summary>
    private static string Groove(string lastHit) =>
        ":8 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 0.6 0.6 0.6 " + lastHit + " | " + string.Concat(Enumerable.Repeat("r.1 | ", 8));

    [Theory]
    [InlineData(":16 0.6 r")] // the last hit stands on the last eighth: the written end is a sixteenth before the bar line
    [InlineData(":16 r 0.6")]
    public void DuplicateIntoTimeSelection_OfAPhraseOfWholeBars_RepeatsOnTheBarLines(string lastHit)
    {
        var screen = Open(Groove(lastHit));
        var original = Sorted(ModelOf(screen.Score)).Select(note => note.Start).ToList();

        AssertDone(screen, RollOperations.DuplicateIntoTimeSelection(
            screen.Score, ModelOf(screen.Score), PickAll(screen.Score), new RollTimeRange(2 * BarTicks, 10 * BarTicks), Quarter / 4));

        var expected = Enumerable.Range(0, 5).SelectMany(copy => original.Select(start => start + (copy * 2 * BarTicks))).ToList();
        Assert.Equal(expected, Sorted(ModelOf(screen.Score)).Select(note => note.Start));
    }

    [Fact]
    public void DuplicateIntoTimeSelection_OfATwoBeatFigure_FollowsItself()
    {
        var screen = Open(":4 0.6 0.6 r r | r r r r |");

        AssertDone(screen, RollOperations.DuplicateIntoTimeSelection(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), new RollTimeRange(BarTicks, 2 * BarTicks), Quarter));

        Assert.Equal([0L, Quarter, BarTicks, BarTicks + Quarter, BarTicks + (2 * Quarter), BarTicks + (3 * Quarter)], Sorted(ModelOf(screen.Score)).Select(note => note.Start));
    }

    [Fact]
    public void DuplicateIntoTimeSelection_AcceptsATimeSelectionDraggedBackwards()
    {
        var screen = Open(":4 0.6 r r r | r r r r |");

        AssertDone(screen, RollOperations.DuplicateIntoTimeSelection(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), new RollTimeRange(BarTicks + Quarter, BarTicks), Quarter));

        Assert.Equal($"0+{Quarter}:40 {BarTicks}+{Quarter}:40", Text(screen.Score));
    }

    [Fact]
    public void DuplicateIntoTimeSelection_WithoutAStretchOfTime_IsRefused()
    {
        var screen = Open(Guitar);
        var model = ModelOf(screen.Score);
        var selection = PickAll(screen.Score);

        AssertRefused(RollOperations.DuplicateIntoTimeSelection(screen.Score, model, selection, null, Quarter), RollOperations.NoTimeSelection);
        AssertRefused(RollOperations.DuplicateIntoTimeSelection(screen.Score, model, selection, new RollTimeRange(Quarter, Quarter), Quarter), RollOperations.NoTimeSelection);
        AssertRefused(RollOperations.DuplicateIntoTimeSelection(screen.Score, model, selection, new RollTimeRange(2 * BarTicks, 3 * BarTicks), Quarter), "outside the song");
    }

    [Fact]
    public void DuplicateIntoTimeSelection_OfAChordInATiedSong_IsOneUndoStepThatRestoresTheSong()
    {
        var screen = Open(":4 (0.6 0.5) -.6 r r | r r r r |");
        var result = RollOperations.DuplicateIntoTimeSelection(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), new RollTimeRange(BarTicks, 2 * BarTicks), Quarter);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
    }

    [Fact]
    public void DuplicateIntoTimeSelection_AsATool_UsesTheTimeSelectionOfTheRoll()
    {
        var screen = Open(":4 0.6 r r r | r r r r |");
        screen.Selection.SelectSong(screen.Score);

        var withoutRoll = RunTool(screen, "duplicate-into-time");
        Assert.False(withoutRoll.Success);
        Assert.Equal(RollOperations.NoTimeSelection, withoutRoll.Message);

        screen.RollView = new TimeSelectionRoll(new RollTimeRange(BarTicks, 2 * BarTicks));
        Assert.True(RunTool(screen, "duplicate-into-time").Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(5, Sorted(ModelOf(screen.Score)).Count);
    }

    // ----- Flip upside down (FR-E18) -----

    [Fact]
    public void FlipUpsideDown_MirrorsThePitchesAroundTheMiddle_AndKeepsTheStringWhenItFits()
    {
        var screen = Open(Guitar);
        var result = RollOperations.FlipUpsideDown(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));

        AssertDone(screen, result);

        Assert.Equal($"0+{Quarter}:45 {Quarter}+{Quarter}:43 {2 * Quarter}+{Quarter}:40", Text(screen.Score));
        Assert.All(Sorted(ModelOf(screen.Score)), note => Assert.Equal(LowestString, note.StringNumber));
    }

    [Fact]
    public void FlipUpsideDown_OfAChord_TurnsItsNotesRoundEachOther()
    {
        var screen = Open(":4 (0.6 0.5) r r r |");

        AssertDone(screen, RollOperations.FlipUpsideDown(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0+{Quarter}:40 0+{Quarter}:45", Text(screen.Score));
        Assert.Equal(2, ModelOf(screen.Score).NotesInBar(0).Count);
    }

    [Fact]
    public void FlipUpsideDown_OnADrumTrack_IsRefused()
    {
        var screen = Open(DrumKit);

        var result = RollOperations.FlipUpsideDown(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));

        Assert.True(result.IsRefused);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void FlipUpsideDown_OfOneNote_IsRefusedBecauseItIsTheMiddle()
    {
        var screen = Open(Guitar);

        AssertRefused(RollOperations.FlipUpsideDown(screen.Score, ModelOf(screen.Score), Pick(screen.Score, 0)), "Nothing to flip");
    }

    [Fact]
    public void FlipUpsideDown_IsOneUndoStepThatRestoresTheSong()
    {
        var screen = Open(Guitar);
        var result = RollOperations.FlipUpsideDown(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
    }

    [Fact]
    public void FlipUpsideDown_OfTiedNotes_KeepsTheChain()
    {
        var screen = Open(":4 0.6 -.6 5.6 r |");

        AssertDone(screen, RollOperations.FlipUpsideDown(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0+{2 * Quarter}:45 {2 * Quarter}+{Quarter}:40", Text(screen.Score));
    }

    // ----- Reverse order (FR-E19) -----

    [Fact]
    public void FlipBackToFront_ReversesTheOrderOfTheNotesInTime()
    {
        var screen = Open(Guitar);

        AssertDone(screen, RollOperations.FlipBackToFront(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0+{Quarter}:45 {Quarter}+{Quarter}:42 {2 * Quarter}+{Quarter}:40", Text(screen.Score));
    }

    [Fact]
    public void FlipBackToFront_KeepsEachNotesLength_SoALongNoteThatEndedTheSelectionStartsIt()
    {
        var screen = Open(":4 0.6 :2 2.6 :4 r |");

        AssertDone(screen, RollOperations.FlipBackToFront(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0+{2 * Quarter}:42 {2 * Quarter}+{Quarter}:40", Text(screen.Score));
    }

    [Fact]
    public void FlipBackToFront_OfAChord_KeepsItOneBeat()
    {
        var screen = Open(":4 (0.6 0.5) 2.6 r r |");

        AssertDone(screen, RollOperations.FlipBackToFront(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0+{Quarter}:42 {Quarter}+{Quarter}:40 {Quarter}+{Quarter}:45", Text(screen.Score));
    }

    [Fact]
    public void FlipBackToFront_OfATiedChain_MovesTheWholeChain()
    {
        var screen = Open(":4 0.6 -.6 5.6 r |");

        AssertDone(screen, RollOperations.FlipBackToFront(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0+{Quarter}:45 {Quarter}+{2 * Quarter}:40", Text(screen.Score));
    }

    [Fact]
    public void FlipBackToFront_OfOneNoteOrTupletNotes_IsRefused()
    {
        var one = Open(Guitar);
        var tuplets = Open(TripletsThenQuarters);

        AssertRefused(RollOperations.FlipBackToFront(one.Score, ModelOf(one.Score), Pick(one.Score, 0)), "Nothing to flip");
        AssertRefused(RollOperations.FlipBackToFront(tuplets.Score, ModelOf(tuplets.Score), Pick(tuplets.Score, 0, 1, 2)), "Nothing was changed");
    }

    [Fact]
    public void FlipBackToFront_IsOneUndoStepThatRestoresTheSong()
    {
        var screen = Open(":4 0.6 -.6 5.6 r |");
        var result = RollOperations.FlipBackToFront(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
    }

    // ----- Stretch to tempo (FR-E20) -----

    [Fact]
    public void StretchToTempo_FromADoubleTempoToTheSongsTempo_HalvesStartsAndLengths()
    {
        var screen = Open(":4 0.6 2.6 5.6 0.6 |", tempo: 60);

        AssertDone(screen, RollOperations.StretchToTempo(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 120));

        Assert.Equal($"0+{Eighth}:40 {Eighth}+{Eighth}:42 {2 * Eighth}+{Eighth}:45 {3 * Eighth}+{Eighth}:40", Text(screen.Score));
    }

    [Theory]
    [InlineData(60, 120, "0 20 40")]
    [InlineData(120, 60, "0 80 160")]
    public void StretchToTempo_StretchesTheTimingShiftsToo(int songTempo, int sourceTempo, string shifts)
    {
        var screen = Open(":4 (0.6 2.5 2.4) r r r |", tempo: songTempo);
        var chord = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes.OrderBy(note => note.RealValue).ToList();
        NotePerformances.Set(chord[1], new NotePerformance(OffsetTicks: 40));
        NotePerformances.Set(chord[2], new NotePerformance(OffsetTicks: 80));

        AssertDone(screen, RollOperations.StretchToTempo(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), sourceTempo));

        var notes = Sorted(ModelOf(screen.Score));
        Assert.Equal(shifts, string.Join(" ", notes.Select(note => note.Start - note.WrittenStart).Order()));
        Assert.Single(notes.Select(note => note.Position).Distinct());
    }

    [Fact]
    public void StretchToTempo_CountsFromTheFirstSelectedNote_AndLeavesTheOthers()
    {
        var screen = Open(":4 0.6 2.6 5.6 0.6 |", tempo: 60);

        AssertDone(screen, RollOperations.StretchToTempo(screen.Score, ModelOf(screen.Score), Pick(screen.Score, 1, 2), 120));

        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Eighth}:42 {Quarter + Eighth}+{Eighth}:45 {3 * Quarter}+{Quarter}:40", Text(screen.Score));
    }

    [Fact]
    public void StretchToTempo_MakesTheMusicLongerForASlowerSourceAndRefusesWhatLeavesTheSong()
    {
        var screen = Open(":4 0.6 2.6 5.6 0.6 |", tempo: 120);

        AssertRefused(RollOperations.StretchToTempo(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 60), "last past the end of the song");
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void StretchToTempo_WithTheSongsOwnTempoOrATempoOutOfRange_IsRefused()
    {
        var screen = Open(Guitar, tempo: 100);
        var model = ModelOf(screen.Score);
        var selection = PickAll(screen.Score);

        AssertRefused(RollOperations.StretchToTempo(screen.Score, model, selection, 100), "already");
        AssertRefused(RollOperations.StretchToTempo(screen.Score, model, selection, 5), "A tempo goes from");
    }

    [Fact]
    public void StretchToTempo_OfATiedChain_ScalesTheWholeChain_AndUndoRestoresTheSong()
    {
        var screen = Open(":4 0.6 -.6 5.6 r |", tempo: 60);
        var result = RollOperations.StretchToTempo(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 120);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
        AssertDone(screen, result);
        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Eighth}:45", Text(screen.Score));
    }

    [Theory]
    [InlineData("Ticks", true)]
    [InlineData("Exact position", true)]
    [InlineData("Milliseconds", false)]
    [InlineData("Grid steps", false)]
    public void ExactTimingNudge_PreviewSaysHowLongATickIs_WhereTheUnitIsTicks(string unit, bool saysTicks)
    {
        var screen = Open(":4 0.6 2.6 5.6 0.6 |");
        screen.Selection.SelectSong(screen.Score);
        var tool = EditorTools.Registry.ForId("exact-nudge")!;

        string preview = tool.Preview!(screen, ToolValues.Defaults(tool.Fields).With("unit", unit));

        Assert.Equal(saysTicks, preview.Contains("960 ticks = a quarter note.", StringComparison.Ordinal));
    }

    [Fact]
    public void ChangeStringUpAndDown_TellWhichWayTheStringGoes()
    {
        Assert.Contains("next higher string (as in the tab)", EditorTools.Registry.ForId("change-string-up")!.Key.Words, StringComparison.Ordinal);
        Assert.Contains("next lower string (as in the tab)", EditorTools.Registry.ForId("change-string-down")!.Key.Words, StringComparison.Ordinal);
    }

    [Fact]
    public void StretchToTempo_AsATool_AsksTheSourceTempo_AndReadsTheSongsTempo()
    {
        var screen = Open(":4 0.6 2.6 5.6 0.6 |", tempo: 60);
        screen.Selection.SelectSong(screen.Score);
        var tool = EditorTools.Registry.ForId("stretch-to-tempo")!;

        Assert.Contains("120 BPM to the song's 60 BPM", tool.Preview!(screen, ToolValues.Defaults(tool.Fields)));
        Assert.True(RunTool(screen, "stretch-to-tempo").Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(Eighth, Sorted(ModelOf(screen.Score))[0].SoundTicks);
    }

    // ----- Exact timing nudge (FR-E22) -----

    [Fact]
    public void NudgeBy_MovesTheWholeNoteByExactTicks_AndKeepsTheOffsetAsAnExactMidiValue()
    {
        var screen = Open(":4 0.6 r r r |");
        var result = RollOperations.NudgeBy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 7, RollNudgePart.WholeNote);

        AssertDone(screen, result);

        Assert.Equal($"7+{Quarter}:40", Text(screen.Score));
        Assert.Equal(7, NotePerformances.Get(FirstNote(screen.Score))?.OffsetTicks);
        Assert.NotEqual("", NotePerformances.RoundingWarning(screen.Score));
    }

    [Fact]
    public void NudgeBy_StartOnly_KeepsTheEnd_AndEndOnly_KeepsTheStart()
    {
        var startOnly = Open(":4 0.6 r r r |");
        var endOnly = Open(":4 0.6 r r r |");

        AssertDone(startOnly, RollOperations.NudgeBy(startOnly.Score, ModelOf(startOnly.Score), PickAll(startOnly.Score), Eighth / 2, RollNudgePart.StartOnly));
        AssertDone(endOnly, RollOperations.NudgeBy(endOnly.Score, ModelOf(endOnly.Score), PickAll(endOnly.Score), -Eighth, RollNudgePart.EndOnly));

        Assert.Equal($"{Eighth / 2}+{Quarter - Eighth / 2}:40", Text(startOnly.Score));
        Assert.Equal($"0+{Eighth}:40", Text(endOnly.Score));
    }

    [Fact]
    public void NudgeBy_OfAChordAndATiedChain_MovesEveryNoteTogether()
    {
        var chord = Open(":4 (0.6 0.5) r r r |");
        var tied = Open(":4 r r 0.6 -.6 |");

        AssertDone(chord, RollOperations.NudgeBy(chord.Score, ModelOf(chord.Score), PickAll(chord.Score), Eighth, RollNudgePart.WholeNote));
        AssertDone(tied, RollOperations.NudgeBy(tied.Score, ModelOf(tied.Score), PickAll(tied.Score), -Eighth, RollNudgePart.WholeNote));

        Assert.Equal($"{Eighth}+{Quarter}:40 {Eighth}+{Quarter}:45", Text(chord.Score));
        Assert.Equal($"{2 * Quarter - Eighth}+{2 * Quarter}:40", Text(tied.Score));
    }

    [Fact]
    public void NudgeBy_OutOfTheSongOrToANegativeLength_IsRefused_AndChangesNothing()
    {
        var screen = Open(":4 0.6 r r r |");
        var model = ModelOf(screen.Score);
        var selection = PickAll(screen.Score);

        AssertRefused(RollOperations.NudgeBy(screen.Score, model, selection, -7, RollNudgePart.WholeNote), "before the beginning");
        AssertRefused(RollOperations.NudgeBy(screen.Score, model, selection, BarTicks, RollNudgePart.WholeNote), "last past the end of the song");
        AssertRefused(RollOperations.NudgeBy(screen.Score, model, selection, Quarter, RollNudgePart.StartOnly), "too short to write");
        AssertRefused(RollOperations.NudgeBy(screen.Score, model, selection, 0, RollNudgePart.WholeNote), "Choose how far");
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void NudgeTo_PutsTheFirstNoteOnTheExactPlace_AndTheOthersKeepTheirDistance()
    {
        var screen = Open(Guitar);

        AssertDone(screen, RollOperations.NudgeTo(screen.Score, ModelOf(screen.Score), Pick(screen.Score, 0, 1), Eighth, RollNudgePart.WholeNote));

        Assert.Equal($"{Eighth}+{Quarter}:40 {Eighth + Quarter}+{Eighth}:42 {2 * Quarter}+{Quarter}:45", Text(screen.Score));
    }

    [Fact]
    public void NudgeTo_MeasuresFromTheEarliestNoteThatMoves_NotFromAGraceNoteThatStays()
    {
        var screen = Open(":4 r 3.5.8 {gr} 5.4 r r | 7.6 r r r | r r r r |");
        var graceAndLaterNote = Pick(screen.Score, 0, 2);

        // The note of bar 2 is the only one that moves and it stands at the bar's start already, so the grace note before it must not count as the reference.
        AssertRefused(RollOperations.NudgeTo(screen.Score, ModelOf(screen.Score), graceAndLaterNote, BarTicks, RollNudgePart.WholeNote), "at that place already");
    }

    [Fact]
    public void NudgeBy_IsOneUndoStepThatRestoresTheSong_AlsoTheExactValue()
    {
        var screen = Open(":4 0.6 -.6 5.6 r |");
        var result = RollOperations.NudgeBy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 7, RollNudgePart.WholeNote);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
    }

    private static List<long> MidiLengths(Score score)
    {
        using var stream = new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score));
        return [.. MidiFile.Read(stream).GetNotes().OrderBy(note => note.Time).Select(note => note.Length)];
    }

    // An eighth note on the first beat (written 480) that sounds the given ticks.
    private static EditorScreen OpenSounding(int sound, string alphaTex = ":8 0.6 r r r r r r r |")
    {
        var screen = Open(alphaTex);
        NotePerformances.Set(FirstNote(screen.Score), new NotePerformance(LengthTicks: sound));
        return screen;
    }

    private static string WrittenLengths(Score score) => string.Join(" ", Sorted(ModelOf(score)).Select(note => note.WrittenTicks));

    [Theory]
    [InlineData(400, 480, 480, 480)]
    [InlineData(400, 720, 720, 720)]
    [InlineData(600, 720, 720, 720)]
    public void NudgeTo_EndOnly_PutsTheSoundingAndTheWrittenEndThere(int sound, int place, int expectedSound, int expectedWritten)
    {
        var screen = OpenSounding(sound);

        AssertDone(screen, RollOperations.NudgeTo(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), place, RollNudgePart.EndOnly));

        Assert.Equal($"0+{expectedSound}:40", Text(screen.Score));
        Assert.Equal($"{expectedWritten}", WrittenLengths(screen.Score));
        Assert.Null(NotePerformances.Get(FirstNote(screen.Score))?.LengthTicks);
    }

    [Fact]
    public void NudgeTo_EndOnly_OfANoteThatEndsThereAlready_IsRefused()
    {
        var screen = OpenSounding(400);

        AssertRefused(RollOperations.NudgeTo(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 400, RollNudgePart.EndOnly), "at that place already");
    }

    [Fact]
    public void NudgeBy_EndOnly_ByAFewTicks_KeepsTheWrittenLengthThatIsNearer()
    {
        var screen = OpenSounding(400);

        AssertDone(screen, RollOperations.NudgeBy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 80, RollNudgePart.EndOnly));

        Assert.Equal("0+480:40", Text(screen.Score));
        Assert.Equal("480", WrittenLengths(screen.Score));
    }

    [Fact]
    public void NudgeTo_EndOnly_OfTwoNotes_KeepsTheDistanceOfTheirEnds()
    {
        var screen = OpenSounding(400, ":8 0.6 r 2.6 r r r r r |");

        AssertDone(screen, RollOperations.NudgeTo(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 600, RollNudgePart.EndOnly));

        Assert.Equal("0+600:40 960+680:42", Text(screen.Score));
        Assert.Equal("600 600", WrittenLengths(screen.Score));
    }

    private static List<Note> NotesOf(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes)];

    private static void ApplyNudge(EditorScreen screen, long ticks, params int[] noteNumbers)
    {
        var selection = noteNumbers.Length == 0 ? PickAll(screen.Score) : Pick(screen.Score, noteNumbers);
        AssertDone(screen, RollOperations.NudgeBy(screen.Score, ModelOf(screen.Score), selection, ticks, RollNudgePart.WholeNote));
    }

    [Theory]
    [InlineData(24)]
    [InlineData(7)]
    public void NudgeBy_LaterAndBack_LeavesNoExactLengthAndThenNoValues(int ticks)
    {
        var screen = Open(":4 0.6 2.6 5.6 r |");

        ApplyNudge(screen, ticks);
        Assert.All(NotesOf(screen.Score), note => Assert.Null(NotePerformances.Get(note)?.LengthTicks));

        ApplyNudge(screen, -ticks);
        Assert.All(NotesOf(screen.Score), note => Assert.Null(NotePerformances.Get(note)));
    }

    [Theory]
    [InlineData("0.6{pm}")]
    [InlineData("x.6")]
    [InlineData("0.6{st}")]
    [InlineData("0.6{lr}")]
    public void NudgeBy_OfMarkedEighths_KeepsHowLongTheySound(string note)
    {
        var screen = Open($":8 {note} {note} {note} {note} r r r r |");
        var before = MidiLengths(screen.Score);

        ApplyNudge(screen, 24);

        Assert.Equal(before, MidiLengths(screen.Score));
        Assert.All(NotesOf(screen.Score), each => Assert.Null(NotePerformances.Get(each)?.LengthTicks));
    }

    [Fact]
    public void Transpose_OfAHumanizedPalmMutedNote_KeepsItsShortSound()
    {
        var screen = Open(":8 0.6{pm} 0.6{pm} r r r r r r |");
        NotePerformances.Set(FirstNote(screen.Score), new NotePerformance(OffsetTicks: 24));
        var before = MidiLengths(screen.Score);

        AssertDone(screen, RollOperations.Transpose(screen.Score, ModelOf(screen.Score), Pick(screen.Score, 0), 1));

        Assert.Null(NotePerformances.Get(FirstNote(screen.Score))?.LengthTicks);
        Assert.Equal(before, MidiLengths(screen.Score));
    }

    [Theory]
    [InlineData(24)]
    [InlineData(7)]
    public void NudgeBy_LaterOnDrums_CutsNoHitAtWhereTheNextIsWritten(int ticks)
    {
        var screen = Open("\\track \"Drums\" \\instrument percussion :4 36 42 38 r |");

        ApplyNudge(screen, ticks);
        Assert.All(NotesOf(screen.Score), note => Assert.Null(NotePerformances.Get(note)?.LengthTicks));

        ApplyNudge(screen, -ticks);
        Assert.All(NotesOf(screen.Score), note => Assert.Null(NotePerformances.Get(note)));
    }

    [Fact]
    public void NudgeBy_LaterOnDrums_StillEndsAHitWithItsBar()
    {
        var screen = Open("\\track \"Drums\" \\instrument percussion :4 36 42 38 42 | r r r r |");

        ApplyNudge(screen, 24, 3);

        Assert.Equal(Quarter - 24, Sorted(ModelOf(screen.Score))[3].SoundTicks);
    }

    [Fact]
    public void NudgeBy_OfTheNextNoteIntoANote_CutsItWhereTheNextIsHeard()
    {
        var screen = Open(":4 0.6 2.6 r r |");

        ApplyNudge(screen, 264 - Quarter, 1);

        Assert.Equal($"0+264:40 264+{Quarter}:42", Text(screen.Score));
    }

    [Fact]
    public void NudgeBy_OfTheNextNoteIntoAPalmMutedNote_CutsOnlyItsWrittenLength()
    {
        var screen = Open(":4 0.6{pm} 2.6 r r |");

        ApplyNudge(screen, 264 - Quarter, 1);

        var first = FirstNote(screen.Score);
        Assert.Null(NotePerformances.Get(first)?.LengthTicks);
        Assert.Equal(240, (int)first.Beat.PlaybackDuration);
    }

    [Fact]
    public void NudgeBy_OfAMarkedNoteWithAnExactLength_KeepsThatLength()
    {
        var screen = Open(":8 0.6{pm} r r r r r r r |");
        NotePerformances.Set(FirstNote(screen.Score), new NotePerformance(LengthTicks: 200));

        ApplyNudge(screen, 24);

        Assert.Equal(200, NotePerformances.Get(FirstNote(screen.Score))?.LengthTicks);
    }

    [Fact]
    public void NudgeBy_OfANoteHeldOverABarLine_KeepsItsTiedParts()
    {
        var screen = Open(":4 r r r 0.6 | -.6 r r r |");

        ApplyNudge(screen, 24);

        Assert.Equal($"{3 * Quarter + 24}+{2 * Quarter}:40", Text(screen.Score));
        Assert.True(NotesOf(screen.Score)[^1].IsTieDestination);
    }

    [Fact]
    public void NudgeBy_OfMarkedNotes_UndoesToExactlyTheSongAsItWas()
    {
        var screen = Open(":8 0.6{pm} 0.6{st} r r r r r r |");
        var result = RollOperations.NudgeBy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 24, RollNudgePart.WholeNote);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
    }

    [Fact]
    public void NudgeBy_OfTupletNotes_IsRefused()
    {
        var screen = Open(TripletsThenQuarters);

        AssertRefused(RollOperations.NudgeBy(screen.Score, ModelOf(screen.Score), Pick(screen.Score, 0, 1, 2), 7, RollNudgePart.WholeNote), "Nothing was changed");
    }

    [Fact]
    public void ExactNudgeTool_ReadsTheUnit_MillisecondsAtTheSongsTempo_TicksAndGridSteps()
    {
        Assert.Equal(Quarter, RollOperations.MillisecondsToTicks(500, 120));
        Assert.Equal(Quarter / 2, RollOperations.MillisecondsToTicks(500, 60));

        var milliseconds = Open(":4 0.6 r r r |");
        milliseconds.Selection.SelectSong(milliseconds.Score);
        Assert.True(RunTool(milliseconds, "exact-nudge", ("unit", "Milliseconds"), ("amount", "250")).Success);
        Assert.Equal($"{Eighth}+{Quarter}:40", Text(milliseconds.Score));

        var ticks = Open(":4 0.6 r r r |");
        ticks.Selection.SelectSong(ticks.Score);
        Assert.True(RunTool(ticks, "exact-nudge", ("unit", "Ticks"), ("amount", "30")).Success);
        Assert.Equal($"30+{Quarter}:40", Text(ticks.Score));

        var grid = Open(":4 0.6 r r r |");
        grid.RollGridChoice = RollChoices.GridStepNamed("1/8");
        grid.Selection.SelectSong(grid.Score);
        Assert.True(RunTool(grid, "exact-nudge", ("amount", "2")).Success);
        Assert.Equal($"{Quarter}+{Quarter}:40", Text(grid.Score));
    }

    [Fact]
    public void ExactNudgeTool_ToAnExactBarBeatAndTick_PutsTheNoteThere()
    {
        var screen = Open(":4 0.6 r r r | r r r r |");
        screen.Selection.SelectSong(screen.Score);

        Assert.True(RunTool(screen, "exact-nudge", ("unit", "Exact position"), ("position", "2.2.120")).Success);

        Assert.Equal($"{BarTicks + Quarter + 120}+{Quarter}:40", Text(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData("9.1.0", "There is no bar 9")]
    [InlineData("1.9.0", "no beat 9")]
    [InlineData("1.1.960", "0 to 959")]
    public void ExactNudgeTool_WithAPlaceThatDoesNotExist_SaysWhy(string place, string sentence)
    {
        var screen = Open(":4 0.6 r r r | r r r r |");
        screen.Selection.SelectSong(screen.Score);

        var result = RunTool(screen, "exact-nudge", ("unit", "Exact position"), ("position", place));

        Assert.False(result.Success);
        Assert.Contains(sentence, result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData("3", false)]
    [InlineData("1.1.0", true)]
    [InlineData("12.3", true)]
    [InlineData("a.b.c", false)]
    [InlineData("0.1.0", false)]
    public void ExactNudgeTool_PositionSetting_AcceptsBarBeatTick(string text, bool isGood)
    {
        var field = EditorTools.Registry.ForId("exact-nudge")!.Fields.Single(candidate => candidate.Key == "position");

        Assert.Equal(isGood, field.Problem(text).Length == 0);
    }

    [Fact]
    public void ExactNudgeTool_HasShiftAAsItsKeyInTheRoll_AndTheDefaultsOfTheRequirement()
    {
        var tool = EditorTools.Registry.ForId("exact-nudge")!;
        var defaults = ToolValues.Defaults(tool.Fields);

        Assert.Equal(EditorAction.ExactTimingNudge, EditorKeys.Find("A", false, true, EditorKeyScope.Roll)?.Action);
        Assert.Equal("Shift+A", EditorKeys.ShortcutOf(tool.Action));
        Assert.Equal("Grid steps", defaults.Text("unit"));
        Assert.Equal("Whole note", defaults.Text("part"));
    }

    // ----- Fixed length percent, the gate (FR-E43) -----

    [Fact]
    public void SetGate_MakesTheSoundAPercentOfTheWrittenLength_AndKeepsTheWrittenNote()
    {
        var screen = Open(":4 0.6 2.6 r r |");

        AssertDone(screen, RollOperations.SetGate(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 50));

        Assert.Equal($"0+{Eighth}:40 {Quarter}+{Eighth}:42", Text(screen.Score));
        Assert.All(Sorted(ModelOf(screen.Score)), note => Assert.Equal(Quarter, note.WrittenTicks));
        Assert.Equal(Eighth, NotePerformances.Get(FirstNote(screen.Score))?.LengthTicks);
        Assert.NotEqual("", NotePerformances.RoundingWarning(screen.Score));
    }

    [Fact]
    public void SetGate_At100Percent_TakesTheExactSoundLengthAwayAgain()
    {
        var screen = Open(":4 0.6 r r r |");
        AssertDone(screen, RollOperations.SetGate(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 50));

        AssertDone(screen, RollOperations.SetGate(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 100));

        Assert.Equal($"0+{Quarter}:40", Text(screen.Score));
        Assert.Null(NotePerformances.Get(FirstNote(screen.Score))?.LengthTicks);
    }

    [Fact]
    public void SetGate_Above100Percent_LetsTheNoteRingOnPastItsWrittenEnd()
    {
        var screen = Open(":4 0.6 r r r |");

        AssertDone(screen, RollOperations.SetGate(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 150));

        Assert.Equal($"0+{Quarter + Eighth}:40", Text(screen.Score));
    }

    [Fact]
    public void SetGate_OfATiedChain_CountsTheWholeWrittenChain()
    {
        var screen = Open(":4 r r 0.6 -.6 |");

        AssertDone(screen, RollOperations.SetGate(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 50));

        Assert.Equal($"{2 * Quarter}+{Quarter}:40", Text(screen.Score));
    }

    [Fact]
    public void SetGate_OfAChord_ShortensEveryNote()
    {
        var screen = Open(":4 (0.6 0.5) r r r |");

        AssertDone(screen, RollOperations.SetGate(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 25));

        Assert.Equal($"0+{Quarter / 4}:40 0+{Quarter / 4}:45", Text(screen.Score));
    }

    [Fact]
    public void SetGate_WithTupletNotesAmongTheSelection_ChangesTheOthers_AndNamesWhatItLeft()
    {
        var screen = Open(":8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} :4 r r r | r.1 | r.1 | :4 0.6 2.6 r r |");
        var result = RollOperations.SetGate(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 50);

        AssertDone(screen, result);

        Assert.NotEqual("", result.Skipped);
        Assert.Equal(2, Sorted(ModelOf(screen.Score)).Count(note => note.SoundTicks == Eighth));
    }

    [Fact]
    public void SetGate_WithTheLengthTheNotesHaveAlready_IsRefused()
    {
        var screen = Open(":4 0.6 r r r |");

        AssertRefused(RollOperations.SetGate(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 100), "already");
        AssertRefused(RollOperations.SetGate(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 0), "1 or more");
    }

    [Fact]
    public void SetGate_IsOneUndoStepThatRestoresTheSong()
    {
        var screen = Open(":4 0.6 -.6 5.6 r |");
        var result = RollOperations.SetGate(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 80);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
    }

    // ----- The tools -----

    [Theory]
    [InlineData("duplicate-before", "Roll rhythm", "")]
    [InlineData("duplicate-into-time", "Roll rhythm", "")]
    [InlineData("flip-upside-down", "Pitch", "")]
    [InlineData("flip-back-to-front", "Roll rhythm", "")]
    [InlineData("stretch-to-tempo", "Roll rhythm", "")]
    [InlineData("exact-nudge", "Roll rhythm", "Shift+A")]
    [InlineData("fixed-length-percent", "Roll rhythm", "")]
    public void EditTools_AreRegistered_WithTheirGroupAndKeyInTheRollScope(string toolId, string group, string keyWords)
    {
        var tool = EditorTools.Registry.ForId(toolId);

        Assert.NotNull(tool);
        Assert.Equal(group, tool.Group);
        Assert.Equal(keyWords, EditorKeys.ShortcutOf(tool.Action));
        Assert.Equal(EditorKeyScope.Roll, tool.Key.Scope);
        Assert.NotEmpty(tool.Key.Words);
        Assert.Equal("", ToolValues.Defaults(tool.Fields).Problem(tool.Fields));
    }

    [Theory]
    [InlineData("duplicate-before")]
    [InlineData("duplicate-into-time")]
    [InlineData("flip-upside-down")]
    [InlineData("flip-back-to-front")]
    [InlineData("stretch-to-tempo")]
    [InlineData("exact-nudge")]
    [InlineData("fixed-length-percent")]
    public void WithNothingSelected_AnEditTool_SaysSelectNotesFirst_AndChangesNothing(string toolId)
    {
        var screen = Open(Guitar);

        var result = RunTool(screen, toolId);

        Assert.False(result.Success);
        Assert.Equal("Select notes first.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void AnEditTool_IsOneUndoStep_AndTheChangedNotesBecomeTheSelection()
    {
        var screen = Open(":4 r r 0.6 2.6 |");
        screen.Selection.SelectSong(screen.Score);

        var result = RunTool(screen, "duplicate-before");

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(2, screen.Selection.Items.Count);
        Assert.True(screen.Undo().Success);
        Assert.Equal($"{2 * Quarter}+{Quarter}:40 {3 * Quarter}+{Quarter}:42", Text(screen.Score));
    }

    [Fact]
    public void FixedLengthPercentTool_Defaults_To80Percent()
    {
        var screen = Open(":4 0.6 r r r |");
        screen.Selection.SelectSong(screen.Score);

        Assert.True(RunTool(screen, "fixed-length-percent").Success);

        Assert.Equal($"0+{Quarter * 8 / 10}:40", Text(screen.Score));
    }

    private sealed class TimeSelectionRoll(RollTimeRange range) : IRollViewHost
    {
        public RollTimeRange? TimeSelection => range;

        public EditResult LoopTimeSelection() => EditResult.Done([]);

        public EditResult ClearLoop() => EditResult.Done([]);

        public EditResult StopAllSound() => EditResult.Done([]);

        public EditResult ToggleHideEmptyDrumRows() => EditResult.Done([]);

        public EditResult ShowKeyGuesses() => EditResult.Done([]);

        public EditResult ShowOutOfScaleList() => EditResult.Done([]);

        public EditResult ToggleFoldToScale() => EditResult.Done([]);

        public EditResult ToggleCurvePoints() => EditResult.Done([]);
    }

    // ----- A note that sounds a little early or late -----

    /// <summary>Gives the notes of the song, in time order, these timing offsets.</summary>
    private static EditorScreen OpenWithOffsets(string alphaTex, params int[] offsets)
    {
        var screen = Open(alphaTex);
        var notes = ScoreFacts.AllNotes(screen.Score).ToList();
        for (int index = 0; index < offsets.Length; index++)
        {
            NotePerformances.Set(notes[index], new NotePerformance(OffsetTicks: offsets[index]));
        }

        return screen;
    }

    /// <summary>Every note as "written start/sounding start", in time order.</summary>
    private static string Places(Score score) => string.Join(" ", Sorted(ModelOf(score)).Select(note => $"{note.WrittenStart}/{note.Start}"));

    private static void AssertNudged(EditorScreen screen, RollOperationResult result, string expected)
    {
        Assert.False(result.IsRefused, result.Refusal);
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
        AssertDone(screen, result);
        Assert.Equal(expected, Places(screen.Score));
    }

    private static RollOperationResult Nudge(EditorScreen screen, long ticks, RollNudgePart part = RollNudgePart.WholeNote) =>
        RollOperations.NudgeBy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), ticks, part);

    private static RollOperationResult SendTo(EditorScreen screen, long tick) =>
        RollOperations.NudgeTo(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), tick, RollNudgePart.WholeNote);

    [Theory]
    [InlineData(":4 r 0.6 r r |", 50, -50, "960/960")]
    [InlineData(":4 0.6 r r r |", 50, -50, "0/0")]
    [InlineData(":4 r 0.6 r r |", -40, 40, "960/960")]
    [InlineData(":4 r 0.6 r r |", 40, -40, "960/960")]
    public void NudgeBy_ThatTakesAnOffsetBack_LeavesTheNoteWrittenOnItsBeat(string alphaTex, int offset, int ticks, string expected)
    {
        var screen = OpenWithOffsets(alphaTex, offset);

        AssertNudged(screen, Nudge(screen, ticks), expected);

        Assert.Equal(0, NotePerformances.Get(FirstNote(screen.Score))?.OffsetTicks ?? 0);
    }

    [Fact]
    public void NudgeBy_OfASwungNoteByAQuarter_KeepsItsSwingAsAnOffset()
    {
        var screen = OpenWithOffsets(":4 r 0.6 r r |", 153);

        AssertNudged(screen, Nudge(screen, Quarter), $"{2 * Quarter}/{(2 * Quarter) + 153}");
    }

    [Fact]
    public void NudgeBy_OfAStrummedChord_KeepsItOneBeat()
    {
        var screen = OpenWithOffsets(":4 r (0.6 0.5 0.4) r r |", 0, 10, 20);

        AssertNudged(screen, Nudge(screen, 20), "960/980 960/990 960/1000");
    }

    [Fact]
    public void NudgeBy_OfOnlyTheStart_KeepsTheWrittenEnd()
    {
        var screen = OpenWithOffsets(":4 r 0.6 r r |", 50);

        AssertNudged(screen, Nudge(screen, -50, RollNudgePart.StartOnly), "960/960");

        Assert.Equal(Quarter, Sorted(ModelOf(screen.Score))[0].WrittenTicks);
    }

    [Theory]
    [InlineData(":4 r r r r | 0.6 r r r |", new[] { 40 }, "4800/4800")]
    [InlineData(":4 r r r r | 0.6 2.6 r r |", new[] { 40, 0 }, "4800/4800 5760/5720")]
    [InlineData(":4 r r r r | (0.6 0.5) r r r |", new[] { 0, 40 }, "4800/4800 4800/4840")]
    public void NudgeTo_APlaceOnTheGrid_WritesTheEarliestNoteThere_AndKeepsTheWrittenDistances(string alphaTex, int[] offsets, string expected)
    {
        var screen = OpenWithOffsets(alphaTex, offsets);

        AssertNudged(screen, SendTo(screen, 4800), expected);
    }

    [Fact]
    public void NudgeTo_APlaceOffTheGrid_OfASwungNote_KeepsItsOffset()
    {
        var screen = OpenWithOffsets(":4 r 0.6 r r |", 153);

        AssertNudged(screen, SendTo(screen, 2080), "1920/2080");
    }

    // ----- A neighbour that is only shortened is not selected -----

    private const string HalfThenQuarter = ":2 0.6 :4 0.6 r | r r r r |";

    [Fact]
    public void DuplicateBefore_OverALongerNoteOfThePitch_ListsOnlyTheCopy()
    {
        var screen = Open(HalfThenQuarter);
        var result = RollOperations.DuplicateBefore(screen.Score, ModelOf(screen.Score), Pick(screen.Score, 1), Quarter);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
        AssertDone(screen, result);

        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Quarter}:40 {2 * Quarter}+{Quarter}:40", Text(screen.Score));
        var placed = Assert.Single(result.Command!.Placed);
        Assert.Equal(Sorted(ModelOf(screen.Score))[1].Item, placed);
    }

    [Fact]
    public void Paste_OverALongerNoteOfThePitch_ThenDelete_LeavesTheShortenedOldNote()
    {
        var screen = Open(":2 0.6 r | r r r r |");
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));
        var paste = RollOperations.PasteAt(ModelOf(screen.Score), clipboard, Quarter);
        AssertDone(screen, paste);

        Assert.True(screen.Apply(new RollChangeCommand(0, 0, 0, [.. paste.Command!.Placed], [], "Delete notes")).Success);

        Assert.Equal($"0+{Quarter}:40", Text(screen.Score));
    }

    [Fact]
    public void SetPitch_ThatShortensANeighbour_ListsOnlyTheChangedNote()
    {
        var screen = Open(":4 0.6 2.6 r r | r r r r |");
        NotePerformances.Set(ScoreFacts.AllNotes(screen.Score).First(), new NotePerformance(LengthTicks: 3 * Quarter / 2));
        var result = RollOperations.Transpose(screen.Score, ModelOf(screen.Score), Pick(screen.Score, 1), -2, null);

        AssertDone(screen, result);

        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Quarter}:40", Text(screen.Score));
        Assert.Equal(Sorted(ModelOf(screen.Score))[1].Item, Assert.Single(result.Command!.Placed));
    }

    // ----- Reverse order of notes that ring on -----

    private const string FourQuarters = ":4 0.6 2.6 5.6 7.6 | r r r r |";

    private static string Written(Score score) => string.Join(" ", Sorted(ModelOf(score)).Select(note => $"{note.WrittenStart}:{note.Pitch}"));

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ReverseOrder_WithANoteThatRingsOn_KeepsTheNotesOnTheBeats(int ringing)
    {
        var screen = Open(FourQuarters);
        NotePerformances.Set(ScoreFacts.AllNotes(screen.Score).ElementAt(ringing), new NotePerformance(LengthTicks: 1060));

        AssertDone(screen, RollOperations.FlipBackToFront(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0:47 {Quarter}:45 {2 * Quarter}:42 {3 * Quarter}:40", Written(screen.Score));
    }

    [Fact]
    public void ReverseOrder_OfAChordWhoseNotesAreNotLetGoTogether_KeepsItOneBeat()
    {
        var screen = Open(":4 (0.6 0.5) 2.6 r r | r r r r |");
        NotePerformances.Set(ScoreFacts.AllNotes(screen.Score).ElementAt(1), new NotePerformance(LengthTicks: 1000));

        AssertDone(screen, RollOperations.FlipBackToFront(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        var written = Sorted(ModelOf(screen.Score)).Select(note => note.WrittenStart).Order();
        Assert.Equal([0L, Quarter, Quarter], written);
    }

    [Fact]
    public void AShortFirstNoteThatSoundsWellBeforeTheSong_IsFoundByTheRollTools()
    {
        var screen = OpenWithOffsets(":32 3.6 r r r r r r r :4 r r r |", -480);
        var model = ModelOf(screen.Score);
        var note = Assert.Single(RollKeyEdits.EditedNotes(model));

        Assert.Equal(note, Assert.Single(RollOperationSupport.EditedNotes(model)));
        Assert.Equal([note.Item], RollSelectionExtras.NotesOfPitch(model, note.Pitch));
    }

    // ----- Exact timing nudge by a time, and at the end of the song -----

    private const string WholePart = "Whole note";

    private static void AssertNudgedByTool(EditorScreen screen, string amount, string part, string expected)
    {
        var before = EditTestHelper.SavedContent(screen.Score);
        int steps = screen.History.UndoSteps;
        screen.Selection.SelectSong(screen.Score);

        var result = RunTool(screen, "exact-nudge", ("unit", "Milliseconds"), ("amount", amount), ("part", part));

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Places(screen.Score));
        Assert.Equal(steps + 1, screen.History.UndoSteps);
        screen.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        screen.History.Redo();
    }

    [Theory]
    [InlineData("20", "-20", "960/1018 1920/1978 2880/2938")]
    [InlineData("-20", "20", "960/902 1920/1862 2880/2822")]
    public void NudgeByMilliseconds_UnderHalfASixteenth_LeavesThePage_AndTheWayBackLeavesNoExactValues(string there, string back, string expected)
    {
        var screen = Open(":4 r 0.6 0.6 0.6 |", tempo: 180);

        AssertNudgedByTool(screen, there, WholePart, expected);
        AssertNudgedByTool(screen, back, WholePart, "960/960 1920/1920 2880/2880");

        Assert.Equal("", NotePerformances.RoundingWarning(screen.Score));
    }

    [Theory]
    [InlineData("62", "960/1079")]
    [InlineData("63", "1200/1081")]
    public void NudgeByMilliseconds_MovesThePageByWholeSixteenths_HalfOfOneStays(string amount, string expected)
    {
        var screen = Open(":4 r 0.6 r r |");

        AssertNudgedByTool(screen, amount, WholePart, expected);
    }

    [Fact]
    public void NudgeByMilliseconds_UsesTheTempoOfEachNote()
    {
        var screen = Open(":4 r 0.6 r r | \\tempo 50 r 0.6 r r |", tempo: 150);

        AssertNudgedByTool(screen, "-10", WholePart, "960/936 4800/4792");
    }

    [Fact]
    public void NudgeByMilliseconds_OfAStrummedChord_KeepsItsDistances()
    {
        var screen = OpenWithOffsets(":4 r (0.6 0.5 0.4) r r |", 0, 10, 20);

        AssertNudgedByTool(screen, "20", WholePart, "960/998 960/1008 960/1018");
    }

    [Fact]
    public void NudgeByMilliseconds_OfANoteTiedOverATempoChange_MovesItWhole()
    {
        var screen = Open(":4 r r r 0.6 | \\tempo 60 -.6 r r r |");

        AssertNudgedByTool(screen, "-10", WholePart, "2880/2861");

        Assert.Equal($"2861+{2 * Quarter}:40", Text(screen.Score));
        Assert.All(ScoreFacts.AllNotes(screen.Score), note => Assert.Null(NotePerformances.Get(note)?.LengthTicks));
    }

    [Theory]
    [InlineData("250", "Start only", "960/1440", 960, 480)]
    [InlineData("-250", "End only", "960/960", 960, 480)]
    public void NudgeByMilliseconds_OfOneEnd_LeavesTheWrittenNote(string amount, string part, string expected, int written, int sound)
    {
        var screen = Open(":4 r 0.6 r r |");

        AssertNudgedByTool(screen, amount, part, expected);

        var note = Assert.Single(Sorted(ModelOf(screen.Score)));
        Assert.Equal((written, sound), (note.WrittenTicks, note.SoundTicks));
    }

    [Fact]
    public void NudgeByMilliseconds_TooShortForEveryNote_SaysSo()
    {
        var screen = Open(":4 0.6 r r r |", tempo: 30);
        screen.Selection.SelectSong(screen.Score);

        var result = RunTool(screen, "exact-nudge", ("unit", "Milliseconds"), ("amount", "1"));

        Assert.Equal("1 ms is too short to count at 30 BPM. Type a bigger number.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData(17)]
    [InlineData(20)]
    public void NudgeBy_AFewTicks_OfAWholeNoteInTheLastBar_IsDone_AndTheMidiFileHoldsIt(int ticks)
    {
        var screen = Open(":1 r | 0.6 |");

        AssertNudged(screen, Nudge(screen, ticks), $"{BarTicks}/{BarTicks + ticks}");

        var strict = new Melanchall.DryWetMidi.Core.ReadingSettings
        {
            MissedEndOfTrackPolicy = Melanchall.DryWetMidi.Core.MissedEndOfTrackPolicy.Abort,
            EndOfTrackStoringPolicy = Melanchall.DryWetMidi.Core.EndOfTrackStoringPolicy.Store,
        };
        using var stream = new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(screen.Score));
        var file = MidiFile.Read(stream, strict);
        var note = Assert.Single(file.GetNotes());
        Assert.Equal(BarTicks + ticks, note.Time);
        Assert.True(note.EndTime > 2 * BarTicks, $"The note ends at {note.EndTime}.");
        Assert.All(file.Chunks.OfType<Melanchall.DryWetMidi.Core.TrackChunk>(), chunk => Assert.IsType<Melanchall.DryWetMidi.Core.EndOfTrackEvent>(chunk.Events.Last()));
    }

    [Fact]
    public void NudgeByMilliseconds_InARepeatedSong_LeavesTheRepeatsAsTheyWere()
    {
        var screen = Open("\\ro :4 0.6 r r r | \\rc 2 r 0.6 r r |");

        AssertNudgedByTool(screen, "20", WholePart, "0/38 4800/4838");

        Assert.True(screen.Score.MasterBars[0].IsRepeatStart);
        Assert.Equal(2, screen.Score.MasterBars[1].RepeatCount);
    }
}
