using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class HumanizeCommandTests
{
    private const int VelocityRange = 10;
    private const int StartMilliseconds = 6;
    private const int EndMilliseconds = 9;
    private const int StartOffset = 7;

    private static HumanizeCommand Humanize(int seed, int velocityRange = VelocityRange, int startMilliseconds = StartMilliseconds, int endMilliseconds = 0) =>
        new(VelocityTestSong.FirstBar(), velocityRange, startMilliseconds, endMilliseconds, seed);

    private static int Ticks(Score score, int milliseconds) => (int)RollOperations.MillisecondsToTicks(milliseconds, RollPlayLine.TempoAt(score, 0));

    private static int[] Offsets(Score score) =>
        [.. ScoreFacts.AllNotes(score).Take(VelocityTestSong.Start.Length).Select(note => NotePerformances.Get(note)!.OffsetTicks)];

    private static long[] MidiStarts(string path) =>
        [.. MidiFile.Read(path).GetTimedEvents().Where(timed => timed.Event is NoteOnEvent).Select(timed => timed.Time).Order()];

    [Fact]
    public void Humanize_ValuesStayInsideTheRangesNoteByNote_AndTheNotationStaysOnTheGrid()
    {
        var score = VelocityTestSong.Make();
        var factsBefore = EditTestHelper.NoteFacts(score);

        Assert.True(Humanize(3).Apply(score).Success);

        var velocities = VelocityTestSong.Velocities(score);
        var offsets = Offsets(score);
        for (int index = 0; index < velocities.Length; index++)
        {
            Assert.InRange(velocities[index], Math.Max(1, VelocityTestSong.Start[index] - VelocityRange), Math.Min(127, VelocityTestSong.Start[index] + VelocityRange));
            Assert.InRange(offsets[index], StartOffset - Ticks(score, StartMilliseconds), StartOffset + Ticks(score, StartMilliseconds));
        }

        Assert.NotEqual(VelocityTestSong.Start, velocities);
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(score));
    }

    [Fact]
    public void Humanize_SameSeedGivesTheSameResult_AnotherSeedAnotherOne()
    {
        var first = VelocityTestSong.Make();
        var second = VelocityTestSong.Make();
        var other = VelocityTestSong.Make();

        Assert.True(Humanize(42).Apply(first).Success);
        Assert.True(Humanize(42).Apply(second).Success);
        Assert.True(Humanize(43).Apply(other).Success);

        Assert.Equal(VelocityTestSong.Velocities(first), VelocityTestSong.Velocities(second));
        Assert.Equal(Offsets(first), Offsets(second));
        Assert.NotEqual(Offsets(first).Concat(VelocityTestSong.Velocities(first)), Offsets(other).Concat(VelocityTestSong.Velocities(other)));
    }

    [Fact]
    public void Humanize_AWideRangeKeepsVelocitiesInside1To127()
    {
        var score = VelocityTestSong.Make();

        Assert.True(Humanize(9, velocityRange: 127, startMilliseconds: 0).Apply(score).Success);

        Assert.All(VelocityTestSong.Velocities(score), velocity => Assert.InRange(velocity, 1, 127));
        Assert.Equal(Enumerable.Repeat(StartOffset, 4), Offsets(score));
    }

    [Fact]
    public void Humanize_MidiSaveHoldsTheExactVelocityAndTimingChange()
    {
        using var folder = new TempFolder("humanize");
        var score = VelocityTestSong.Make();
        string before = Path.Combine(folder.Path, "before.mid");
        Assert.Equal("", VelocityTestSong.SaveAs(score, before, out _));
        var offsetsBefore = Offsets(score);
        var startsBefore = MidiStarts(before);

        Assert.True(Humanize(5).Apply(score).Success);
        string after = Path.Combine(folder.Path, "after.mid");
        Assert.Equal("", VelocityTestSong.SaveAs(score, after, out string warning));

        Assert.Equal("", warning);
        Assert.Equal(VelocityTestSong.Velocities(score), VelocityTestSong.MidiVelocities(after).Take(4));
        var startsAfter = MidiStarts(after);
        var offsetsAfter = Offsets(score);
        for (int index = 0; index < offsetsAfter.Length; index++)
        {
            Assert.Equal(offsetsAfter[index] - offsetsBefore[index], startsAfter[index] - startsBefore[index]);
        }
    }

    [Fact]
    public void Humanize_RefusesWhenAllThreeAmountsAreZero_AndWithNothingSelected()
    {
        var score = VelocityTestSong.Make();

        var none = Humanize(1, 0, 0, 0).Apply(score);
        Assert.False(none.Success);
        Assert.Equal("No selected note changes with these amounts.", none.Message);
        Assert.Equal("Select notes first.", new HumanizeCommand([], 5, 5, 5, 1).Apply(score).Message);
    }

    [Fact]
    public void Humanize_UndoPutsEveryNoteBackExactly_AlsoANoteThatHadNoValues()
    {
        var score = TestSongs.FromAlphaTex(VelocityTestSong.Tex);

        EditTestHelper.AssertUndoRestoresBytes(score, Humanize(11));

        Assert.DoesNotContain(ScoreFacts.AllNotes(score), NotePerformances.Has);
    }

    // The notes of these songs are not tied, so the written length is the beat's own.
    private static int SoundTicks(AlphaTab.Model.Note note) => NotePerformances.Get(note)?.LengthTicks ?? (int)note.Beat.DisplayDuration;

    private static int[] Lengths(Score score) =>
        [.. ScoreFacts.AllNotes(score).Take(VelocityTestSong.Start.Length).Select(note => SoundTicks(note))];

    [Fact]
    public void Humanize_EndsChangeTheSoundLengthByAtMostTheAmount_AndTheNotationAndStartsStayPut()
    {
        var score = VelocityTestSong.Make();
        var factsBefore = EditTestHelper.NoteFacts(score);
        int most = Ticks(score, EndMilliseconds);
        var lengthsBefore = Lengths(score);

        Assert.True(Humanize(3, 0, 0, EndMilliseconds).Apply(score).Success);

        var lengths = Lengths(score);
        for (int index = 0; index < lengths.Length; index++)
        {
            Assert.InRange(lengths[index], lengthsBefore[index] - most, lengthsBefore[index] + most);
        }

        Assert.NotEqual(lengthsBefore, lengths);
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(score));
        Assert.Equal(Enumerable.Repeat(StartOffset, 4), Offsets(score));
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(score));
    }

    [Fact]
    public void Humanize_AZeroEndAmountLeavesTheLengthsAlone_AndALongOneNeverMakesANoteShorterThanTheMinimum()
    {
        var score = VelocityTestSong.Make();

        Assert.True(Humanize(4).Apply(score).Success);
        Assert.All(ScoreFacts.AllNotes(score).Take(4), note => Assert.Null(NotePerformances.Get(note)!.LengthTicks));

        foreach (int seed in Enumerable.Range(0, 40))
        {
            var other = TestSongs.FromAlphaTex(":64 0.6 2.6 3.6 5.6 |");
            var items = Enumerable.Range(0, 4).Select(beat => new SelectedItem(Beat(0, beat), null)).ToList();
            Assert.True(new HumanizeCommand(items, 0, 0, 250, seed).Apply(other).Success);
            Assert.All(ScoreFacts.AllNotes(other), note => Assert.True(SoundTicks(note) >= 30));
        }
    }

    [Fact]
    public void Humanize_MidiSaveHoldsTheEndChange_AndAGuitarProSaveRoundsItWithAWarningAndReadsBackWithoutIt()
    {
        using var folder = new TempFolder("humanizeends");
        var score = VelocityTestSong.Make();
        var factsBefore = EditTestHelper.NoteFacts(score);
        Assert.True(Humanize(5, 0, 0, EndMilliseconds).Apply(score).Success);

        string midi = Path.Combine(folder.Path, "ends.mid");
        Assert.Equal("", VelocityTestSong.SaveAs(score, midi, out string midiWarning));
        Assert.Equal("", midiWarning);
        var midiLengths = MidiFile.Read(midi).GetNotes().OrderBy(note => note.Time).Take(4).Select(note => (int)note.Length).ToArray();
        Assert.Equal(Lengths(score), midiLengths);

        string guitarPro = Path.Combine(folder.Path, "ends.gp");
        Assert.Equal("", VelocityTestSong.SaveAs(score, guitarPro, out string warning));
        Assert.NotEqual("", warning);
        var reopened = ScoreReader.LoadFile(guitarPro);
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(reopened));
        Assert.DoesNotContain(ScoreFacts.AllNotes(reopened), NotePerformances.Has);
    }
}
