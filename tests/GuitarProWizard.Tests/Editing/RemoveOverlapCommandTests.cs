using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Editing;

public class RemoveOverlapCommandTests
{
    private const int Quarter = 960;

    private static RemoveOverlapCommand Remove(params int[] beats) => new([.. beats.Select(beat => new SelectedItem(Beat(0, beat), null))]);

    private static Note NoteAt(Score score, int beat) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Notes[0];

    private static void Ring(Score score, int beat, int lengthTicks) => NotePerformances.Set(NoteAt(score, beat), new NotePerformance(LengthTicks: lengthTicks));

    private static int? Sound(Score score, int beat) => NotePerformances.Get(NoteAt(score, beat))?.LengthTicks;

    [Fact]
    public void ALongerSoundIsCutAtTheNextNoteStart_AndClearedWhenThatIsTheWrittenLength()
    {
        // Beat 1 is a rest, so the first note may sound until the third beat; the third note may not pass the fourth.
        var score = TestSongs.FromAlphaTex(Song("1.6 r 3.6 4.6 |"));
        Ring(score, 0, 3 * Quarter);
        Ring(score, 2, 3 * Quarter / 2);

        var result = Remove(0, 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(2 * Quarter, Sound(score, 0));
        Assert.Null(Sound(score, 2));
    }

    [Fact]
    public void OnlyTheSelectedNotesChange_AndLetRingGoesOffOnThem()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6 r 3.6 4.6 |"));
        Ring(score, 0, 3 * Quarter);
        Ring(score, 2, 3 * Quarter / 2);
        NoteAt(score, 0).IsLetRing = true;
        NoteAt(score, 2).IsLetRing = true;

        Assert.True(Remove(0).Apply(score).Success);

        Assert.False(NoteAt(score, 0).IsLetRing);
        Assert.True(NoteAt(score, 2).IsLetRing);
        Assert.Equal(3 * Quarter / 2, Sound(score, 2));
    }

    [Fact]
    public void ASoundIsNeverCutBelowTheWrittenLength_WhenAnotherVoiceStartsInsideTheNote()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6.1 | 2.6.1 | \\voice r.4 5.5.4 r.2 | 7.5.1 |"));
        NotePerformances.Set(ScoreFacts.AllNotes(score).First(), new NotePerformance(LengthTicks: 5000));

        Assert.True(new RemoveOverlapCommand([new SelectedItem(Beat(0, 0), null)]).Apply(score).Success);

        Assert.Null(NotePerformances.Get(ScoreFacts.AllNotes(score).First()));
    }

    [Fact]
    public void ASamePitchInTwoVoicesAtOnceIsLeftAndNamed()
    {
        // A2 on string 6 (fret 5) and the open string 5 are the same pitch.
        string song = Song("5.6.1 | 2.6.1 | \\voice 0.5.2 r.2 | 7.5.1 |");

        AssertRefused(song, Remove(0), "Left as it is (the same pitch in two voices at once): bar 1.");
    }

    [Fact]
    public void RefusesWhenNothingRingsPastTheNextNote()
    {
        AssertRefused(Song("1.6 2.6 3.6 4.6 |"), Remove(0, 1), "No selected note rings past the next note.");
        AssertRefused(Song("1.6 2.6 3.6 4.6 |"), Remove(), "Nothing is selected.");
    }

    [Fact]
    public void TheCutSoundIsExactInAMidiSave_AndUndoPutsTheValuesAndLetRingBack()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6 r 3.6 4.6 |"));
        Ring(score, 0, 3 * Quarter);
        NoteAt(score, 0).IsLetRing = true;
        var before = EditTestHelper.SavedContent(score);
        var command = Remove(0);

        Assert.True(command.Apply(score).Success);
        var lengths = MidiFile.Read(new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score)))
            .GetNotes().OrderBy(note => note.Time).Select(note => (int)note.Length).ToList();
        Assert.Equal(2 * Quarter, lengths[0]);

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(NoteAt(score, 0).IsLetRing);
        Assert.Equal(3 * Quarter, Sound(score, 0));
    }

    private static Beat RingBeat(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static SelectedItem RingItem(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    [Fact]
    public void LetRingOffByRemoveOverlap_TakesTheLineOffTheBeatAndTheRestsAfterIt_AndUndoPutsItBack()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6 r r r |"));
        Assert.True(new LetRingCommand([RingItem(0, 0)]).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var command = Remove(0);

        Assert.True(command.Apply(score).Success);

        Assert.False(NoteAt(score, 0).IsLetRing);
        Assert.All(Enumerable.Range(0, 4), beat => Assert.False(RingBeat(score, 0, beat).IsLetRing));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.All(Enumerable.Range(0, 4), beat => Assert.True(RingBeat(score, 0, beat).IsLetRing));
    }

    [Fact]
    public void LetRingOffByRemoveOverlap_ReachesEveryPartOfAHeldNote_AndUndoPutsBothBack()
    {
        var score = TestSongs.FromAlphaTex(Song("r.4 r.4 r.4 3.6.4 | -.6.4 r.4 r.4 r.4 |"));
        Assert.True(new LetRingCommand([RingItem(0, 3), RingItem(1, 0)]).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var command = new RemoveOverlapCommand([RingItem(0, 3)]);

        Assert.True(command.Apply(score).Success);

        Assert.False(RingBeat(score, 0, 3).Notes[0].IsLetRing);
        Assert.False(RingBeat(score, 1, 0).Notes[0].IsLetRing);
        Assert.All(Enumerable.Range(0, 4), beat => Assert.False(RingBeat(score, 1, beat).IsLetRing));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(RingBeat(score, 0, 3).Notes[0].IsLetRing);
        Assert.True(RingBeat(score, 1, 0).Notes[0].IsLetRing);
    }

    [Fact]
    public void LetRingOffByRemoveOverlap_OnAGraceNoteAndInTheSecondVoice_IsUndoneExactly()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6.8{gr} 1.6.2 r.2 | 7.5.1 | \\voice 5.5.2 r.2 | 7.5.1 |"));
        var items = new List<SelectedItem> { RingItem(0, 0), RingItem(0, 1), new(new BeatPosition(0, 0, 0, 1, 0), null) };
        var ringing = new LetRingCommand(items).Apply(score);
        Assert.True(ringing.Success, ringing.Message);

        EditTestHelper.AssertUndoRestoresBytes(score, new RemoveOverlapCommand(items));
    }
}
