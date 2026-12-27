using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollOperationsTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int BarTicks = 3840;
    private const int LowestString = 1;
    private const int OpenLowE = 40;
    private const int OpenLowA = 45;
    private const int NoStringCanPlay = 20;

    private static EditorScreen Open(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . " + alphaTex), "", SongPlace.New, [], []));

    private static RollModel ModelOf(Score score) => RollModel.Build(score, 0, 0);

    private static List<RollNote> Sorted(RollModel model) =>
        [.. model.NotesIn(0, model.Time.SongEnd + 1, 0, 127).OrderBy(note => note.Start).ThenBy(note => note.Pitch).ThenBy(note => note.NoteKey)];

    /// <summary>Every note as "start+soundLength:pitch", in time order, so a test checks note by note.</summary>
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

    private static void SetSoundTicks(Score score, int beatIndex, int stringNumber, int ticks)
    {
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beatIndex].Notes.Single(candidate => (int)candidate.String == stringNumber);
        NotePerformances.Set(note, (NotePerformances.Get(note) ?? new NotePerformance()) with { LengthTicks = ticks });
    }

    /// <summary>Two eighth notes of one pitch whose sound lengths run into each other (960 from 0, then 1440 from 480), as a MIDI import makes them.</summary>
    private static EditorScreen OverlappingPair()
    {
        var screen = Open(":8 0.6 0.6 r r r r r r |");
        SetSoundTicks(screen.Score, 0, LowestString, Quarter);
        SetSoundTicks(screen.Score, 1, LowestString, Quarter + Eighth);
        return screen;
    }

    // ----- Nothing selected -----

    [Fact]
    public void EveryOperation_WithNothingSelected_SaysSelectNotesFirst()
    {
        var score = Open(":4 0.6 2.6 r r |").Score;
        var model = ModelOf(score);
        var nothing = new List<SelectedItem>();
        var results = new[]
        {
            RollOperations.DuplicateAfter(score, model, nothing, Quarter),
            RollOperations.Join(score, model, nothing),
            RollOperations.SetPitch(score, model, nothing, OpenLowA),
            RollOperations.SplitAtGrid(score, model, nothing, Quarter),
            RollOperations.Legato(score, model, nothing),
            RollOperations.ShortenOverlaps(score, model, nothing),
            RollOperations.SetLength(score, model, nothing, Eighth),
        };

        Assert.All(results, result => Assert.Equal("Select notes first.", result.Refusal));
        Assert.All(results, result => Assert.Null(result.Command));
    }

    // ----- Duplicate after -----

    [Fact]
    public void DuplicateAfter_CopiesTheSelectionRightAfterItself_AndKeepsTheOriginals()
    {
        var screen = Open(":4 r 0.6 2.6 r | r r r r |");
        var result = RollOperations.DuplicateAfter(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Quarter);

        AssertDone(screen, result);

        Assert.Equal($"{Quarter}+{Quarter}:40 {2 * Quarter}+{Quarter}:42 {3 * Quarter}+{Quarter}:40 {4 * Quarter}+{Quarter}:42", Text(screen.Score));
        Assert.Equal(2, result.Command!.Placed.Count);
    }

    [Fact]
    public void DuplicateAfter_RoundsTheSelectionEndUpToTheGridStep()
    {
        var screen = Open(":8 r 0.6 r r r r r r | r r r r |");

        AssertDone(screen, RollOperations.DuplicateAfter(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 2 * Quarter));

        Assert.Equal($"{Eighth}+{Eighth}:40 {2 * Quarter}+{Eighth}:40", Text(screen.Score));
    }

    [Fact]
    public void DuplicateAfter_OfNotesThatStartOnABarLine_PutsTheCopyOnTheNextBarLine()
    {
        var screen = Open(":4 0.6 2.6 3.6 r | r r r r | r r r r |");

        AssertDone(screen, RollOperations.DuplicateAfter(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Quarter));

        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Quarter}:42 {2 * Quarter}+{Quarter}:43 {BarTicks}+{Quarter}:40 {BarTicks + Quarter}+{Quarter}:42 {BarTicks + (2 * Quarter)}+{Quarter}:43", Text(screen.Score));
    }

    [Fact]
    public void DuplicateAfter_IsOneUndoStepThatRestoresTheBytes()
    {
        var score = Open(":4 0.6 2.6 r r | r r r r |").Score;
        var result = RollOperations.DuplicateAfter(score, ModelOf(score), PickAll(score), Quarter);

        EditTestHelper.AssertUndoRestoresBytes(score, result.Command!);
    }

    [Fact]
    public void DuplicateAfter_SavedAndReopened_HasTheCopies()
    {
        var screen = Open(":4 0.6 2.6 r r | r r r r |");
        AssertDone(screen, RollOperations.DuplicateAfter(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Quarter));

        Assert.Equal(Text(screen.Score), Text(TestSongs.RoundTrip(screen.Score)));
    }

    [Fact]
    public void DuplicateAfter_PastTheSongEnd_IsRefusedWithTheBarsNeeded()
    {
        var oneBar = Open(":4 r r r 0.6 |").Score;
        var refusedOne = RollOperations.DuplicateAfter(oneBar, ModelOf(oneBar), PickAll(oneBar), Quarter);
        var twoBars = Open(":1 0.6 | 0.6 |").Score;
        var refusedTwo = RollOperations.DuplicateAfter(twoBars, ModelOf(twoBars), PickAll(twoBars), BarTicks);

        Assert.True(refusedOne.IsRefused);
        Assert.Contains("Add 1 bar at the end", refusedOne.Refusal);
        Assert.Contains("Add 2 bars at the end", refusedTwo.Refusal);
    }

    // ----- Join -----

    [Fact]
    public void Join_NotesOfTheSamePitchThatTouch_BecomeOneNote()
    {
        var screen = Open(":8 0.6 0.6 2.6 r r r r r |");

        AssertDone(screen, RollOperations.Join(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Eighth}:42", Text(screen.Score));
    }

    [Fact]
    public void Join_NotesThatOverlap_RunFromTheFirstStartToTheLastEnd()
    {
        var screen = OverlappingPair();
        Assert.Equal($"0+{Quarter}:40 {Eighth}+{Quarter + Eighth}:40", Text(screen.Score));

        AssertDone(screen, RollOperations.Join(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0+{2 * Quarter}:40", Text(screen.Score));
    }

    [Fact]
    public void Join_NotesWithAGap_AreRefused()
    {
        var score = Open(":4 0.6 r 0.6 r |").Score;

        var result = RollOperations.Join(score, ModelOf(score), PickAll(score));

        Assert.StartsWith("Nothing to join", result.Refusal);
    }

    [Fact]
    public void Join_IsOneUndoStepThatRestoresTheBytes()
    {
        var score = Open(":8 0.6 0.6 2.6 r r r r r |").Score;

        EditTestHelper.AssertUndoRestoresBytes(score, RollOperations.Join(score, ModelOf(score), PickAll(score)).Command!);
    }

    // ----- Set pitch -----

    [Fact]
    public void SetPitch_GivesEverySelectedNoteThePitch_AndLeavesTheOthers()
    {
        var screen = Open(":4 0.6 2.6 3.6 r |");

        AssertDone(screen, RollOperations.SetPitch(screen.Score, ModelOf(screen.Score), Pick(screen.Score, 0, 1), OpenLowA));

        Assert.Equal($"0+{Quarter}:45 {Quarter}+{Quarter}:45 {2 * Quarter}+{Quarter}:43", Text(screen.Score));
        var strings = Sorted(ModelOf(screen.Score)).Take(2).Select(note => note.Pitch);
        Assert.All(strings, pitch => Assert.Equal(OpenLowA, pitch));
    }

    [Fact]
    public void SetPitch_OnDrums_OrToAPitchNoStringPlays_IsRefusedAndNamed()
    {
        var drums = Open("\\track \"Drums\" \\instrument percussion :4 36 38 r r |").Score;
        var guitar = Open(":4 0.6 r r r |").Score;

        var drumResult = RollOperations.SetPitch(drums, ModelOf(drums), PickAll(drums), 40);
        var guitarResult = RollOperations.SetPitch(guitar, ModelOf(guitar), PickAll(guitar), NoStringCanPlay);

        Assert.Contains("on a drum track", drumResult.Refusal);
        Assert.Contains("Skipped 1 beat with a note that cannot be played there: bar 1, beat 1", guitarResult.Refusal);
        Assert.StartsWith("A pitch must be 0 to 127", RollOperations.SetPitch(guitar, ModelOf(guitar), PickAll(guitar), 128).Refusal);
    }

    // ----- Split at the grid -----

    [Fact]
    public void SplitAtGrid_CutsANoteAtEveryGridLineItCrosses()
    {
        var screen = Open(":2 0.6 r | :4 r r r r |");

        AssertDone(screen, RollOperations.SplitAtGrid(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Eighth));

        Assert.Equal($"0+{Eighth}:40 {Eighth}+{Eighth}:40 {2 * Eighth}+{Eighth}:40 {3 * Eighth}+{Eighth}:40", Text(screen.Score));
    }

    [Fact]
    public void SplitAtGrid_CountsTheGridFromTheBarStart_InAThreeFourBar()
    {
        var screen = Open("\\ts 3 4 :4 0.6 r r | r r r |");
        AssertDone(screen, RollOperations.SetLength(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 3 * Quarter));
        Assert.Equal($"0+{3 * Quarter}:40", Text(screen.Score));

        AssertDone(screen, RollOperations.SplitAtGrid(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Quarter));

        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Quarter}:40 {2 * Quarter}+{Quarter}:40", Text(screen.Score));
    }

    [Fact]
    public void SplitAtGrid_ANoteNotLongerThanTheStep_IsRefused()
    {
        var score = Open(":4 0.6 r r r |").Score;

        Assert.StartsWith("Nothing to split", RollOperations.SplitAtGrid(score, ModelOf(score), PickAll(score), Quarter).Refusal);
    }

    [Fact]
    public void SplitAtGrid_IsOneUndoStepThatRestoresTheBytes()
    {
        var score = Open(":2 0.6 r | :4 r r r r |").Score;

        EditTestHelper.AssertUndoRestoresBytes(score, RollOperations.SplitAtGrid(score, ModelOf(score), PickAll(score), Eighth).Command!);
    }

    [Fact]
    public void SplitAtGrid_ANoteInATuplet_IsLeftAndNamed()
    {
        var score = Open(":8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} r r r r r |").Score;

        var result = RollOperations.SplitAtGrid(score, ModelOf(score), PickAll(score), 60);

        Assert.True(result.IsRefused);
        Assert.Contains("Skipped 3 beats of a tuplet: bar 1, beat 1", result.Refusal);
    }

    // ----- Legato -----

    [Fact]
    public void Legato_LengthensANoteToTheNextNote_AndTheLastNoteToTheSongEnd()
    {
        var screen = Open(":4 0.6 r 2.6 r |");

        AssertDone(screen, RollOperations.Legato(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0+{2 * Quarter}:40 {2 * Quarter}+{2 * Quarter}:42", Text(screen.Score));
    }

    [Fact]
    public void Legato_LengthensTheLastSelectedNoteToTheEndOfItsBarOnly_NotThroughEmptyBarsToTheSongEnd()
    {
        var screen = Open(":4 0.6 r 2.6 r | r.1 | r.1 | :4 3.6 r r r |");
        var picked = Pick(screen.Score, 0, 1);

        AssertDone(screen, RollOperations.Legato(screen.Score, ModelOf(screen.Score), picked));

        Assert.StartsWith($"0+{2 * Quarter}:40 {2 * Quarter}+{2 * Quarter}:42", Text(screen.Score), StringComparison.Ordinal);
    }

    [Fact]
    public void Legato_ANoteThatAlreadyReachesTheNextNote_IsRefused()
    {
        var score = Open(":4 0.6 2.6 3.6 0.6 |").Score;

        Assert.StartsWith("Nothing to lengthen", RollOperations.Legato(score, ModelOf(score), Pick(score, 0, 1, 2)).Refusal);
    }

    [Fact]
    public void Legato_IsOneUndoStepThatRestoresTheBytes()
    {
        var score = Open(":4 0.6 r 2.6 r |").Score;

        EditTestHelper.AssertUndoRestoresBytes(score, RollOperations.Legato(score, ModelOf(score), PickAll(score)).Command!);
    }

    // ----- Shorten overlaps -----

    [Fact]
    public void ShortenOverlaps_EndsTheNoteWhereTheNextNoteOfTheSamePitchStarts()
    {
        var screen = OverlappingPair();

        AssertDone(screen, RollOperations.ShortenOverlaps(screen.Score, ModelOf(screen.Score), Pick(screen.Score, 0)));

        Assert.Equal($"0+{Eighth}:40 {Eighth}+{Quarter + Eighth}:40", Text(screen.Score));
    }

    [Fact]
    public void ShortenOverlaps_NotesThatDoNotOverlap_AreRefused()
    {
        var score = Open(":4 0.6 0.6 r r |").Score;

        Assert.StartsWith("Nothing to shorten", RollOperations.ShortenOverlaps(score, ModelOf(score), PickAll(score)).Refusal);
    }

    // ----- Set length -----

    [Fact]
    public void SetLength_GivesEverySelectedNoteTheLength()
    {
        var screen = Open(":4 0.6 2.6 r r |");

        AssertDone(screen, RollOperations.SetLength(screen.Score, ModelOf(screen.Score), Pick(screen.Score, 0), Eighth));

        Assert.Equal($"0+{Eighth}:40 {Quarter}+{Quarter}:42", Text(screen.Score));
    }

    [Fact]
    public void SetLength_AnOddLength_KeepsTheExactSoundLength()
    {
        const int oddTicks = 600;
        var screen = Open(":4 0.6 r r r |");

        AssertDone(screen, RollOperations.SetLength(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), oddTicks));

        Assert.Equal($"0+{oddTicks}:40", Text(screen.Score));
    }

    [Fact]
    public void SetLength_RunningIntoALaterNoteOfTheSamePitch_ShortensTheEarlierNote()
    {
        var screen = Open(":4 0.6 r 0.6 r |");

        AssertDone(screen, RollOperations.SetLength(screen.Score, ModelOf(screen.Score), Pick(screen.Score, 0), BarTicks));

        Assert.Equal($"0+{2 * Quarter}:40 {2 * Quarter}+{Quarter}:40", Text(screen.Score));
    }

    // ----- Remove duplicates -----

    /// <summary>One chord of two notes of the same pitch (low E string fret 5 and the A string open): the first sounds 480 ticks, the second 960.</summary>
    private static EditorScreen DuplicatePair()
    {
        var screen = Open(":4 (5.6 0.5) r r r |");
        SetSoundTicks(screen.Score, 0, LowestString, Eighth);
        Assert.Equal(2, Sorted(ModelOf(screen.Score)).Count);
        return screen;
    }

    [Fact]
    public void RemoveDuplicates_KeepsTheLongestOfNotesOnTopOfEachOther_OnTheWholeTrackWhenNothingIsSelected()
    {
        var screen = DuplicatePair();

        var result = RollOperations.RemoveDuplicates(screen.Score, ModelOf(screen.Score), []);
        AssertDone(screen, result);

        var kept = Sorted(ModelOf(screen.Score)).Single();
        Assert.Equal(Quarter, kept.SoundTicks);
        Assert.Contains("whole track", result.Command!.Description);
    }

    [Fact]
    public void RemoveDuplicates_OnASelection_SaysSoAndLeavesOtherNotes()
    {
        var screen = DuplicatePair();
        var selection = PickAll(screen.Score);

        var result = RollOperations.RemoveDuplicates(screen.Score, ModelOf(screen.Score), selection);
        AssertDone(screen, result);

        Assert.Contains("selected notes", result.Command!.Description);
        Assert.Single(Sorted(ModelOf(screen.Score)));
    }

    [Fact]
    public void RemoveDuplicates_WithoutDuplicates_IsRefused()
    {
        var score = Open(":4 0.6 2.6 r r |").Score;

        Assert.StartsWith("No duplicate notes on this track", RollOperations.RemoveDuplicates(score, ModelOf(score), []).Refusal);
    }

    // ----- Note underneath -----

    [Fact]
    public void NoteUnderneath_GoesDownTheStackAndBackToTheTop()
    {
        var score = Open(":4 (5.6 0.5) r r r |").Score;
        var model = ModelOf(score);
        var stack = Sorted(model);
        Assert.Equal(2, stack.Count);
        Assert.Equal(OpenLowA, stack[0].Pitch);
        Assert.Equal(OpenLowA, stack[1].Pitch);

        var below = RollOperations.NoteUnderneath(model, stack[1].Item);
        var belowThat = RollOperations.NoteUnderneath(model, below!);

        Assert.Equal(stack[0].Item, below);
        Assert.Equal(stack[1].Item, belowThat);
    }

    [Fact]
    public void NoteUnderneath_ALoneNote_HasNothingUnderIt()
    {
        var score = Open(":4 0.6 0.6 r r |").Score;
        var model = ModelOf(score);

        Assert.Null(RollOperations.NoteUnderneath(model, Sorted(model)[0].Item));
    }

    // ----- Copy and paste -----

    [Fact]
    public void PasteAt_PlacesTheCopiedNotesByTimeFromTheTick()
    {
        var screen = Open(":4 0.6 2.6 r r | r r r r |");
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));
        Assert.Equal([0L, Quarter], clipboard.Select(note => note.Offset));

        AssertDone(screen, RollOperations.PasteAt(ModelOf(screen.Score), clipboard, BarTicks + Quarter));

        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Quarter}:42 {BarTicks + Quarter}+{Quarter}:40 {BarTicks + (2 * Quarter)}+{Quarter}:42", Text(screen.Score));
    }

    [Fact]
    public void PasteAt_WithAPitchShift_MovesEveryPitch()
    {
        var screen = Open(":4 0.6 2.6 r r | r r r r |");
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));

        AssertDone(screen, RollOperations.PasteAt(ModelOf(screen.Score), clipboard, BarTicks, 5));

        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Quarter}:42 {BarTicks}+{Quarter}:45 {BarTicks + Quarter}+{Quarter}:47", Text(screen.Score));
    }

    [Fact]
    public void PasteAt_IsOneUndoStepThatRestoresTheBytes()
    {
        var score = Open(":4 0.6 2.6 r r | r r r r |").Score;
        var clipboard = RollOperations.Copy(score, ModelOf(score), PickAll(score));

        EditTestHelper.AssertUndoRestoresBytes(score, RollOperations.PasteAt(ModelOf(score), clipboard, BarTicks).Command!);
    }

    [Fact]
    public void PasteAt_SavedAndReopened_HasThePastedNotes()
    {
        var screen = Open(":4 0.6 2.6 r r | r r r r |");
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));
        AssertDone(screen, RollOperations.PasteAt(ModelOf(screen.Score), clipboard, BarTicks));

        Assert.Equal(Text(screen.Score), Text(TestSongs.RoundTrip(screen.Score)));
    }

    [Fact]
    public void PasteAt_AcrossAFourFourToThreeFourBarLine_TiesTheNote()
    {
        var screen = Open(":4 0.6 r r r | \\ts 3 4 r r r |");
        var wholeNote = new RollClipboardNote(0, BarTicks, BarTicks, OpenLowE, new Note());

        AssertDone(screen, RollOperations.PasteAt(ModelOf(screen.Score), [wholeNote], 2 * Quarter + Quarter));

        var pasted = Sorted(ModelOf(screen.Score)).Single(note => note.Start == 3 * Quarter);
        Assert.True(pasted.IsTiedChain);
        Assert.Equal(BarTicks, pasted.WrittenTicks);
        var secondBar = screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0];
        Assert.True(secondBar.Notes[0].IsTieDestination);
    }

    [Fact]
    public void PasteAt_PastTheSongEnd_IsRefusedWithTheBarsNeeded()
    {
        var screen = Open(":4 0.6 2.6 r r | r r r r |");
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));

        var result = RollOperations.PasteAt(ModelOf(screen.Score), clipboard, (2 * BarTicks) - Quarter);

        Assert.True(result.IsRefused);
        Assert.Contains("Add 1 bar at the end", result.Refusal);
    }

    private const string Techniques = ":4 0.6{h} 2.6{pm} r r | r r r r |";
    private const int ExactVelocity = 99;

    private static Note NoteOfBeat(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];

    private static EditorScreen OpenWithTechniques()
    {
        var screen = Open(Techniques);
        NotePerformances.Set(NoteOfBeat(screen.Score, 0, 1), new NotePerformance(Velocity: ExactVelocity));
        return screen;
    }

    private static void AssertTechniquesPasted(Score score)
    {
        Assert.True(NoteOfBeat(score, 1, 0).IsHammerPullOrigin);
        Assert.True(NoteOfBeat(score, 1, 1).IsPalmMute);
        Assert.Equal(ExactVelocity, NotePerformances.Get(NoteOfBeat(score, 1, 1))?.Velocity);
    }

    [Fact]
    public void PasteAt_AfterACut_KeepsTheTechniquesAndExactVelocity()
    {
        var screen = OpenWithTechniques();
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));
        AssertDone(screen, new RollOperationResult(new RollChangeCommand(0, 0, 0, PickAll(screen.Score), [], "Cut notes"), ""));

        Assert.Equal("", Text(screen.Score));
        AssertDone(screen, RollOperations.PasteAt(ModelOf(screen.Score), clipboard, BarTicks));

        Assert.Equal($"{BarTicks}+{Quarter}:{OpenLowE} {BarTicks + Quarter}+{Quarter}:{OpenLowE + 2}", Text(screen.Score));
        AssertTechniquesPasted(screen.Score);
    }

    [Fact]
    public void PasteAt_IntoAnotherSong_KeepsTheTechniquesAndExactVelocity()
    {
        var screen = OpenWithTechniques();
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));
        var other = Open(":4 r r r r | r r r r |");

        AssertDone(other, RollOperations.PasteAt(ModelOf(other.Score), clipboard, BarTicks));

        AssertTechniquesPasted(other.Score);
        Assert.Equal(LowestString, (int)NoteOfBeat(other.Score, 1, 0).String);
        Assert.Equal(2, (int)NoteOfBeat(other.Score, 1, 1).Fret);
    }

    [Fact]
    public void PasteAt_OfTechniques_IsOneUndoStepAndRedoRepeatsIt()
    {
        var undone = OpenWithTechniques();
        var undoneClipboard = RollOperations.Copy(undone.Score, ModelOf(undone.Score), PickAll(undone.Score));
        EditTestHelper.AssertUndoRestoresBytes(undone.Score, RollOperations.PasteAt(ModelOf(undone.Score), undoneClipboard, BarTicks).Command!);

        var redone = OpenWithTechniques();
        var redoneClipboard = RollOperations.Copy(redone.Score, ModelOf(redone.Score), PickAll(redone.Score));
        EditTestHelper.AssertRedoRepeatsApply(redone.Score, RollOperations.PasteAt(ModelOf(redone.Score), redoneClipboard, BarTicks).Command!);
        AssertTechniquesPasted(redone.Score);
    }

    // ----- A slide out that stands before the last tied part (R1-C10-002) -----

    /// <summary>A half note tied to a quarter, with a fall on the half.</summary>
    private static EditorScreen OpenWithAFallOnTheFirstPart()
    {
        var screen = Open(":4 r :2 5.2 :4 -.2 | r r r r | r r r r |");
        NoteOfBeat(screen.Score, 0, 1).SlideOutType = SlideOutType.OutDown;
        return screen;
    }

    /// <summary>The slide out of every written note from the bar on, in time order.</summary>
    private static List<SlideOutType> SlidesFrom(Score score, int firstBar) =>
        [.. score.Tracks[0].Staves[0].Bars.Skip(firstBar).SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note => note.SlideOutType)];

    [Fact]
    public void MovingAHeldNoteByABeat_PutsItsOneSlideOutOnItsLastPart()
    {
        var screen = OpenWithAFallOnTheFirstPart();
        var model = ModelOf(screen.Score);
        var context = new RollKeyContext(0, 0, 0, false, Quarter, false);
        var command = RollKeyEdits.MoveInTime(model, PickAll(screen.Score), context, 1, false).Command!;
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);

        Assert.True(screen.Apply(command).Success);

        Assert.Equal($"{2 * Quarter}+{3 * Quarter}:64", Text(screen.Score));
        // The note now goes over the bar line: two parts.
        Assert.Equal([SlideOutType.None, SlideOutType.OutDown], SlidesFrom(screen.Score, 0));
    }

    [Fact]
    public void PasteAt_OfAHeldNoteWithAFallOnItsFirstPart_PutsItsOneSlideOutOnItsLastPart()
    {
        var screen = OpenWithAFallOnTheFirstPart();
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));
        var command = RollOperations.PasteAt(ModelOf(screen.Score), clipboard, BarTicks + (2 * Quarter)).Command!;
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);

        Assert.True(screen.Apply(command).Success);

        Assert.Equal([SlideOutType.None, SlideOutType.OutDown], SlidesFrom(screen.Score, 1));
    }

    [Fact]
    public void PasteAt_NothingCopied_IsRefused()
    {
        var score = Open(":4 0.6 r r r |").Score;

        Assert.Empty(RollOperations.Copy(score, ModelOf(score), []));
        Assert.StartsWith("Nothing to paste", RollOperations.PasteAt(ModelOf(score), [], 0).Refusal);
    }

    // ----- Copy with grace notes, and split of humanized notes -----

    [Theory]
    [InlineData(":4 0.6 2.6{gr} 3.6 5.6 7.6 | r.1 |")]
    [InlineData(":4 2.6{gr} 0.6 3.6 5.6 7.6 | r.1 |")]
    [InlineData("\\track \"Drums\" \\instrument percussion :4 38{gr} 36 38 42 36 | r.1 |")]
    public void Copy_LeavesOutGraceNotes_NamesThem_AndPastesAllTheOthers(string alphaTex)
    {
        var screen = Open(alphaTex);
        var written = Sorted(ModelOf(screen.Score)).Where(note => !note.IsGrace).Select(note => (note.WrittenStart, note.Pitch)).ToList();

        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), out string skipped);
        AssertDone(screen, RollOperations.PasteAt(ModelOf(screen.Score), clipboard, BarTicks));

        Assert.Contains("with a grace note", skipped);
        var pasted = Sorted(ModelOf(screen.Score)).Where(note => note.WrittenStart >= BarTicks).Select(note => (note.WrittenStart - BarTicks, note.Pitch));
        Assert.Equal(written, pasted);
    }

    [Fact]
    public void Copy_OfABarWithAGraceNoteAndATriplet_CopiesTheTripletNotes()
    {
        var screen = Open(":4 2.6{gr} 0.6 :8 3.6{tu 3} 5.6{tu 3} 7.6{tu 3} :4 r r | r.1 |");

        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), out string skipped);

        Assert.Contains("with a grace note", skipped);
        Assert.Equal([0L, 960L, 1280L, 1600L], clipboard.Select(note => note.Offset));
        AssertDone(screen, RollOperations.PasteAt(ModelOf(screen.Score), clipboard, BarTicks, stepTicks: 320, tripletGrid: GridTuplet.Triplet));
        var pasted = Sorted(ModelOf(screen.Score)).Where(note => note.WrittenStart >= BarTicks).Select(note => note.WrittenStart - BarTicks);
        Assert.Equal([0L, 960L, 1280L, 1600L], pasted);
    }

    [Fact]
    public void Copy_OfOnlyAGraceNote_GivesNothing_AndSaysSo()
    {
        var screen = Open(":4 2.6{gr} 0.6 r r r |");
        var grace = Sorted(ModelOf(screen.Score)).Where(note => note.IsGrace).Select(note => note.Item).ToList();

        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), grace, out string skipped);

        Assert.Empty(clipboard);
        Assert.Contains("with a grace note", skipped);
    }

    /// <summary>A song whose first notes sound off their written place: the start is moved by the offset and the end by the end offset.</summary>
    private static EditorScreen Humanized(string alphaTex, params (int Start, int End)[] offsets)
    {
        var screen = Open(alphaTex);
        var notes = ScoreFacts.AllNotes(screen.Score).ToList();
        for (int index = 0; index < offsets.Length; index++)
        {
            var (start, end) = offsets[index];
            NotePerformances.Set(notes[index], new NotePerformance(OffsetTicks: start, LengthTicks: Quarter - start + end));
        }

        return screen;
    }

    /// <summary>Every note as "written start+written length:pitch", in time order.</summary>
    private static string Written(Score score) => string.Join(" ", Sorted(ModelOf(score)).Select(note => $"{note.WrittenStart}+{note.WrittenTicks}:{note.Pitch}"));

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(10, 0)]
    [InlineData(0, -10)]
    [InlineData(0, 10)]
    public void SplitAtGrid_OfAQuarterALittleOff_GivesTwoEighths_WithANoteOrARestAfter(int start, int end)
    {
        var withNote = Humanized(":4 r r 0.6 2.6 |", (start, end));
        var withRest = Humanized(":4 r r 0.6 r |", (start, end));

        AssertDone(withNote, RollOperations.SplitAtGrid(withNote.Score, ModelOf(withNote.Score), Pick(withNote.Score, 0), Eighth));
        AssertDone(withRest, RollOperations.SplitAtGrid(withRest.Score, ModelOf(withRest.Score), PickAll(withRest.Score), Eighth));

        Assert.Equal("1920+480:40 2400+480:40 2880+960:42", Written(withNote.Score));
        Assert.Equal("1920+480:40 2400+480:40", Written(withRest.Score));
    }

    [Fact]
    public void SplitAtGrid_OfFourHumanizedQuarters_GivesEightEighths()
    {
        var screen = Humanized(":4 0.6 0.6 0.6 0.6 |", (0, -10), (-10, 10), (10, -10), (-8, 0));

        AssertDone(screen, RollOperations.SplitAtGrid(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Eighth));

        Assert.Equal(string.Join(" ", Enumerable.Range(0, 8).Select(part => $"{part * Eighth}+{Eighth}:40")), Written(screen.Score));
    }

    [Theory]
    [InlineData(40)]
    [InlineData(0)]
    public void Chop_InTwo_OfAQuarter_WritesTwoEighths(int late)
    {
        var screen = Humanized(":4 r 0.6 r r |", (late, late));

        AssertDone(screen, RollOperations.Chop(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 2));

        Assert.Equal("960+480:40 1440+480:40", Written(screen.Score));
    }

    // ----- Paste of notes that sound off their written place -----

    private static void SetOffsets(Score score, params int[] offsets)
    {
        var notes = ScoreFacts.AllNotes(score).ToList();
        for (int index = 0; index < offsets.Length; index++)
        {
            NotePerformances.Set(notes[index], new NotePerformance(OffsetTicks: offsets[index]));
        }
    }

    /// <summary>The notes written from the tick on, each as "written place:timing offset".</summary>
    private static string Places(Score score, long fromTick, long untilTick) => string.Join(" ", Sorted(ModelOf(score))
        .Where(note => note.WrittenStart >= fromTick && note.WrittenStart < untilTick)
        .Select(note => $"{note.WrittenStart - fromTick}:{note.Start - note.WrittenStart}"));

    [Theory]
    [InlineData(76, BarTicks + Eighth)]
    [InlineData(76, BarTicks)]
    [InlineData(-40, BarTicks + Eighth)]
    [InlineData(-40, BarTicks)]
    [InlineData(10, BarTicks + Eighth)]
    [InlineData(10, BarTicks)]
    public void PasteAt_OfAPhraseWhoseFirstNoteIsOffItsPlace_KeepsWrittenPlacesAndOffsets_AlsoTwiceInARow(int offset, int tick)
    {
        var screen = Open(":4 0.6 2.6 r r | r.1 | r.1 | r.1 |");
        SetOffsets(screen.Score, offset);
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));

        AssertDone(screen, RollOperations.PasteAt(ModelOf(screen.Score), clipboard, tick));
        var pasted = Sorted(ModelOf(screen.Score)).Where(note => note.WrittenStart >= BarTicks).Select(note => note.Item).ToList();
        var again = RollOperations.Copy(screen.Score, ModelOf(screen.Score), pasted);
        AssertDone(screen, RollOperations.PasteAt(ModelOf(screen.Score), again, tick + (2 * BarTicks)));

        string expected = $"0:{offset} {Quarter}:0";
        Assert.Equal(expected, Places(screen.Score, tick, tick + (2 * BarTicks)));
        Assert.Equal(expected, Places(screen.Score, tick + (2 * BarTicks), 4 * BarTicks));
    }

    [Fact]
    public void PasteAt_OfAStrummedChord_KeepsItsBeat()
    {
        var screen = Open(":4 r (0.6 2.5) r r | r.1 |");
        SetOffsets(screen.Score, -40, 40);
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));

        AssertDone(screen, RollOperations.PasteAt(ModelOf(screen.Score), clipboard, BarTicks));

        Assert.Equal("0:-40 0:40", Places(screen.Score, BarTicks, 2 * BarTicks));
    }

    [Fact]
    public void PasteAt_OfAnEarlyNoteAtTheSongStart_StartsWithTheSong()
    {
        var screen = Open(":4 r 0.6 r r | r.1 |");
        SetOffsets(screen.Score, -40);
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));

        AssertDone(screen, RollOperations.PasteAt(ModelOf(screen.Score), clipboard, 0));

        Assert.Equal("0:0", Places(screen.Score, 0, Quarter));
    }

    [Fact]
    public void PasteAt_OfALateNoteWrittenUpToTheSongEnd_IsNotRefused()
    {
        var screen = Open(":4 r 0.6 r r | r.1 |");
        SetOffsets(screen.Score, 76);
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen.Score), PickAll(screen.Score));

        var result = RollOperations.PasteAt(ModelOf(screen.Score), clipboard, (2 * BarTicks) - Quarter);

        AssertDone(screen, result);
    }

    // ----- Legato of notes that only sound short -----

    [Fact]
    public void Legato_OfQuartersThatSoundShort_LengthensTheSound_AndKeepsThemQuarters()
    {
        var screen = Open(":4 0.6 0.6 0.6 0.6 | r.1 |");
        for (int beat = 0; beat < 4; beat++)
        {
            SetSoundTicks(screen.Score, beat, LowestString, Eighth);
        }

        AssertDone(screen, RollOperations.Legato(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        string quarters = string.Join(" ", Enumerable.Range(0, 4).Select(beat => $"{beat * Quarter}+{Quarter}:40"));
        Assert.Equal(quarters, Text(screen.Score));
        Assert.Equal(quarters, Written(screen.Score));
    }

    [Fact]
    public void Legato_LengthensShortSoundingNotesTogetherWithNotesBeforeRests()
    {
        var screen = Open(":4 0.6 r 2.6 3.6 |");
        SetSoundTicks(screen.Score, 2, LowestString, Eighth);

        AssertDone(screen, RollOperations.Legato(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0+{2 * Quarter}:40 {2 * Quarter}+{Quarter}:42 {3 * Quarter}+{Quarter}:43", Text(screen.Score));
    }

    [Fact]
    public void Legato_LeavesANoteThatRingsPastTheNextOne()
    {
        // On two strings, so the first note can ring over the second.
        var screen = Open(":4 0.6 2.5 r r |");
        SetSoundTicks(screen.Score, 0, LowestString, Quarter + Eighth);

        AssertDone(screen, RollOperations.Legato(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.StartsWith($"0+{Quarter + Eighth}:40 ", Text(screen.Score), StringComparison.Ordinal);
    }

    [Fact]
    public void DuplicateIntoTime_RefusedForTooManyNotes_AsksForAShorterTime()
    {
        var screen = Open(":32 (0.6 0.5 0.4 0.3 0.2 0.1) r r r r r r r :4 r r r |" + string.Concat(Enumerable.Repeat(" r.1 |", 12)));
        var model = ModelOf(screen.Score);

        var result = RollOperations.DuplicateIntoTimeSelection(screen.Score, model, PickAll(screen.Score), new RollTimeRange(0, model.Time.SongEnd), 120);

        Assert.Equal("The copies would be more than 2000 notes. Select a shorter time.", result.Refusal);
    }

    // ----- Join keeps the end of the last note (R7-H12-008) -----

    private static IList<Beat> BeatsOf(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats;

    private static void JoinAndKeepUndo(EditorScreen screen, params int[] noteNumbers)
    {
        var score = screen.Score;
        var command = RollOperations.Join(score, ModelOf(score), Pick(score, noteNumbers)).Command!;
        EditTestHelper.AssertUndoRestoresBytes(score, command);
        AssertDone(screen, RollOperations.Join(score, ModelOf(score), Pick(score, noteNumbers)));
    }

    [Theory]
    [InlineData("sl", SlideOutType.Legato, false)]
    [InlineData("sod", SlideOutType.OutDown, false)]
    [InlineData("h", SlideOutType.None, true)]
    public void Join_TakesTheSlideOrHammerOnOfTheLastNote(string mark, SlideOutType slide, bool isHammer)
    {
        var screen = Open($":4 5.6 5.6{{{mark}}} 7.6 r |");

        JoinAndKeepUndo(screen, 0, 1);

        var joined = BeatsOf(screen.Score, 0)[0].Notes[0];
        Assert.Equal(Duration.Half, BeatsOf(screen.Score, 0)[0].Duration);
        Assert.Equal((slide, isHammer), (joined.SlideOutType, joined.IsHammerPullOrigin));
        Assert.Equal(7, BeatsOf(screen.Score, 0)[1].Notes[0].Fret);
    }

    [Theory]
    [InlineData(":4 5.6{h} 5.6 7.6 r |")]
    [InlineData(":4 5.6{sl} 5.6 7.6 r |")]
    public void Join_WhenTheLastNoteHasNoMark_DropsTheMarkOfTheFirst(string bars)
    {
        var screen = Open(bars);

        JoinAndKeepUndo(screen, 0, 1);

        var joined = BeatsOf(screen.Score, 0)[0].Notes[0];
        Assert.Equal((SlideOutType.None, false), (joined.SlideOutType, joined.IsHammerPullOrigin));
    }

    [Fact]
    public void Join_OverABarLine_PutsTheMarkOnTheEndOfTheTiedNote()
    {
        var screen = Open(":4 r r r 5.6 | 5.6{h} 7.6 r r |");

        JoinAndKeepUndo(screen, 0, 1);

        Assert.False(BeatsOf(screen.Score, 0)[^1].Notes[0].IsHammerPullOrigin);
        Assert.True(BeatsOf(screen.Score, 1)[0].Notes[0].IsTieDestination);
        Assert.True(BeatsOf(screen.Score, 1)[0].Notes[0].IsHammerPullOrigin);
    }

    [Fact]
    public void Join_ATiedNoteThatHammersOn_WithANoteThatDoesNot_HasNoHammerOnAtItsEnd()
    {
        var screen = Open(":4 r r r 5.6 | -.6{h} 5.6 7.6 r |");

        JoinAndKeepUndo(screen, 0, 1);

        var notes = BeatsOf(screen.Score, 0).Concat(BeatsOf(screen.Score, 1)).SelectMany(beat => beat.Notes);
        Assert.DoesNotContain(notes, note => note.IsHammerPullOrigin);
    }

    [Fact]
    public void SplitAtGrid_ANoteAcrossALineThatIsNotLongerThanTheStep_IsCut()
    {
        var screen = Open(":8 r :4 0.6 :8 r :2 r |");

        AssertDone(screen, RollOperations.SplitAtGrid(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Quarter));

        Assert.Equal($"{Eighth}+{Eighth}:40 {Quarter}+{Eighth}:40", Text(screen.Score));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(-10)]
    public void SplitAtGrid_AQuarterAFewTicksBesideTheGrid_GetsNoStrayPiece(int offset)
    {
        var screen = Humanized(":4 r r 0.6 r |", (offset, offset));

        var result = RollOperations.SplitAtGrid(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), Quarter);

        Assert.Equal("Nothing to split. No selected note crosses a grid line.", result.Refusal);
    }


    [Fact]
    public void Join_TwoQuartersWrittenSideBySide_ThatStopEarly_BecomeAHalfNote()
    {
        var screen = Open(":4 0.6 0.6 r r |");
        SetSoundTicks(screen.Score, 0, LowestString, 900);
        SetSoundTicks(screen.Score, 1, LowestString, 900);

        AssertDone(screen, RollOperations.Join(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0+{Quarter + 900}:40", Text(screen.Score));
        Assert.Equal(AlphaTab.Model.Duration.Half, screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Duration);
    }

    [Fact]
    public void Join_FourQuartersPlayedALittleEarlyAndLate_BecomeOneNote()
    {
        var screen = Open(":4 0.6 0.6 0.6 0.6 |");
        (int Offset, int Length)[] played = [(0, 940), (20, 945), (-15, 950), (10, 930)];
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        for (int index = 0; index < played.Length; index++)
        {
            NotePerformances.Set(beats[index].Notes[0], new NotePerformance(OffsetTicks: played[index].Offset, LengthTicks: played[index].Length));
        }

        AssertDone(screen, RollOperations.Join(screen.Score, ModelOf(screen.Score), PickAll(screen.Score)));

        Assert.Equal($"0+{(3 * Quarter) + 940}:40", Text(screen.Score));
    }

    [Fact]
    public void Join_AStaccatoNoteAndTheNoteAfterARest_AreRefused()
    {
        var score = Open(":4 0.6{st} r 0.6 r |").Score;

        var result = RollOperations.Join(score, ModelOf(score), PickAll(score));

        Assert.StartsWith("Nothing to join", result.Refusal);
    }
}
