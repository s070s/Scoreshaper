using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

public class RandomizeCommandTests
{
    private const int QuarterTicks = 960;
    private const int GridOffset = 7;
    private const int TickRange = 40;

    private static RandomizeCommand Randomize(RandomizeSettings settings, int seed = 3) => new(VelocityTestSong.FirstBar(), settings, seed);

    private static int[] Lengths(Score score) =>
        [.. ScoreFacts.AllNotes(score).Take(VelocityTestSong.Start.Length).Select(note => NotePerformances.Get(note)?.LengthTicks ?? QuarterTicks)];

    [Fact]
    public void Randomize_LengthAndVelocityStayInsideTheirAmountsNoteByNote_AndNotationAndOffsetStay()
    {
        var score = VelocityTestSong.Make();
        var factsBefore = EditTestHelper.NoteFacts(score);

        Assert.True(Randomize(new RandomizeSettings(LengthPercent: 20, VelocityPoints: 25)).Apply(score).Success);

        var lengths = Lengths(score);
        var velocities = VelocityTestSong.Velocities(score);
        for (int index = 0; index < lengths.Length; index++)
        {
            Assert.InRange(lengths[index], QuarterTicks * 80 / 100, QuarterTicks * 120 / 100);
            Assert.InRange(velocities[index], Math.Max(1, VelocityTestSong.Start[index] - 25), Math.Min(127, VelocityTestSong.Start[index] + 25));
        }

        Assert.NotEqual(Enumerable.Repeat(QuarterTicks, 4), lengths);
        Assert.NotEqual(VelocityTestSong.Start, velocities);
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(score));
        Assert.All(ScoreFacts.AllNotes(score).Take(4), note => Assert.Equal(7, NotePerformances.Get(note)!.OffsetTicks));
    }

    [Fact]
    public void Randomize_NoteStarts_KeepTheWholeLengthOfATiedNote()
    {
        // A quarter note tied to a quarter note in the same bar: the note sounds for 1920 ticks, not for its first 960.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 -.6 5.6 5.6 |");
        var first = ScoreFacts.AllNotes(score).First();
        var items = new List<SelectedItem> { new(NoteCommandTests.Beat(0, 0), null) };

        Assert.True(new RandomizeCommand(items, new RandomizeSettings(StartTicks: 30), 3).Apply(score).Success);

        // The start moves by at most 30 ticks and the end stays, so the sound stays about two quarters long.
        int sound = NotePerformances.Get(first)!.LengthTicks ?? 2 * QuarterTicks;
        Assert.InRange(sound, (2 * QuarterTicks) - 30, (2 * QuarterTicks) + 30);
    }

    [Fact]
    public void Randomize_APropertyThatIsOffIsUntouched()
    {
        var lengthOnly = VelocityTestSong.Make();
        var velocityOnly = VelocityTestSong.Make();

        Assert.True(Randomize(new RandomizeSettings(LengthPercent: 50)).Apply(lengthOnly).Success);
        Assert.True(Randomize(new RandomizeSettings(VelocityPoints: 50)).Apply(velocityOnly).Success);

        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(lengthOnly));
        Assert.All(ScoreFacts.AllNotes(velocityOnly).Take(4), note => Assert.Null(NotePerformances.Get(note)!.LengthTicks));
    }

    [Fact]
    public void Randomize_SameSeedGivesTheSameResult_AndTheOtherPropertiesDoNotMoveWhenOneIsSwitched()
    {
        var first = VelocityTestSong.Make();
        var second = VelocityTestSong.Make();
        var other = VelocityTestSong.Make();
        var velocityOnly = VelocityTestSong.Make();

        Assert.True(Randomize(new RandomizeSettings(30, 30), 42).Apply(first).Success);
        Assert.True(Randomize(new RandomizeSettings(30, 30), 42).Apply(second).Success);
        Assert.True(Randomize(new RandomizeSettings(30, 30), 43).Apply(other).Success);
        Assert.True(Randomize(new RandomizeSettings(VelocityPoints: 30), 42).Apply(velocityOnly).Success);

        Assert.Equal(Lengths(first), Lengths(second));
        Assert.Equal(VelocityTestSong.Velocities(first), VelocityTestSong.Velocities(second));
        Assert.NotEqual(Lengths(first).Concat(VelocityTestSong.Velocities(first)), Lengths(other).Concat(VelocityTestSong.Velocities(other)));
        Assert.Equal(VelocityTestSong.Velocities(first), VelocityTestSong.Velocities(velocityOnly));
    }

    [Fact]
    public void Randomize_TheMostKeepsVelocitiesInside1To127_AndLengthsAtLeastThirtyTicks()
    {
        var score = VelocityTestSong.Make();

        Assert.True(Randomize(new RandomizeSettings(100, 63), 21).Apply(score).Success);

        Assert.All(VelocityTestSong.Velocities(score), velocity => Assert.InRange(velocity, 1, 127));
        Assert.All(Lengths(score), length => Assert.InRange(length, 30, 2 * QuarterTicks));
    }

    [Fact]
    public void Randomize_MidiSaveHoldsTheExactSoundLengths()
    {
        using var folder = new TempFolder("randomize");
        var score = VelocityTestSong.Make();
        Assert.True(Randomize(new RandomizeSettings(LengthPercent: 40, VelocityPoints: 40)).Apply(score).Success);
        string path = Path.Combine(folder.Path, "song.mid");

        Assert.Equal("", VelocityTestSong.SaveAs(score, path, out string warning));

        Assert.Equal("", warning);
        Assert.Equal(Lengths(score), MidiFile.Read(path).GetNotes().OrderBy(note => note.Time).Take(4).Select(note => (int)note.Length));
        Assert.Equal(VelocityTestSong.Velocities(score), VelocityTestSong.MidiVelocities(path).Take(4));
    }

    private static (int[] Starts, int[] Ends) Edges(Score score)
    {
        var values = ScoreFacts.AllNotes(score).Take(VelocityTestSong.Start.Length).Select(note => NotePerformances.Get(note)!).ToList();
        return ([.. values.Select(value => value.OffsetTicks)], [.. values.Select(value => value.OffsetTicks + (value.LengthTicks ?? QuarterTicks))]);
    }

    [Fact]
    public void Randomize_StartsMoveTheStartOnly_EndsMoveTheEndOnly_BothInsideTheTickRange()
    {
        var starts = VelocityTestSong.Make();
        var ends = VelocityTestSong.Make();
        var both = VelocityTestSong.Make();
        var factsBefore = EditTestHelper.NoteFacts(starts);

        Assert.True(Randomize(new RandomizeSettings(StartTicks: TickRange)).Apply(starts).Success);
        Assert.True(Randomize(new RandomizeSettings(EndTicks: TickRange)).Apply(ends).Success);
        Assert.True(Randomize(new RandomizeSettings(StartTicks: TickRange, EndTicks: TickRange)).Apply(both).Success);

        var (startsStart, startsEnd) = Edges(starts);
        var (endsStart, endsEnd) = Edges(ends);
        var (bothStart, bothEnd) = Edges(both);
        for (int index = 0; index < startsStart.Length; index++)
        {
            Assert.InRange(startsStart[index], GridOffset - TickRange, GridOffset + TickRange);
            Assert.Equal(GridOffset + QuarterTicks, startsEnd[index]);
            Assert.Equal(GridOffset, endsStart[index]);
            Assert.InRange(endsEnd[index], GridOffset + QuarterTicks - TickRange, GridOffset + QuarterTicks + TickRange);
            Assert.InRange(bothStart[index], GridOffset - TickRange, GridOffset + TickRange);
            Assert.InRange(bothEnd[index], GridOffset + QuarterTicks - TickRange, GridOffset + QuarterTicks + TickRange);
        }

        Assert.NotEqual(Enumerable.Repeat(GridOffset, 4), startsStart);
        Assert.NotEqual(Enumerable.Repeat(GridOffset + QuarterTicks, 4), endsEnd);
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(starts));
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(both));
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(both));
    }

    [Fact]
    public void Randomize_AShortNoteNeverGetsShorterThanItWas()
    {
        var score = VelocityTestSong.Make();
        foreach (var note in ScoreFacts.AllNotes(score).Take(4))
        {
            NotePerformances.Set(note, new NotePerformance(Velocity: 64, OffsetTicks: 0, LengthTicks: 5));
        }

        Assert.True(Randomize(new RandomizeSettings(StartTicks: 400, EndTicks: 400), 17).Apply(score).Success);
        Assert.True(Randomize(new RandomizeSettings(StartTicks: 400), 18).Apply(score).Success);
        Assert.True(Randomize(new RandomizeSettings(EndTicks: 400), 19).Apply(score).Success);

        var (starts, ends) = Edges(score);
        Assert.All(starts.Zip(ends), edge => Assert.True(edge.Second - edge.First >= 5));
    }

    [Fact]
    public void Randomize_MidiSaveHoldsTheExactStartsAndEnds_AndGuitarProRoundsWithOneWarning()
    {
        using var folder = new TempFolder("randomizetiming");
        var score = VelocityTestSong.Make();
        Assert.True(Randomize(new RandomizeSettings(StartTicks: TickRange, EndTicks: TickRange)).Apply(score).Success);
        string path = Path.Combine(folder.Path, "song.mid");

        Assert.Equal("", VelocityTestSong.SaveAs(score, path, out string warning));

        Assert.Equal("", warning);
        var (starts, ends) = Edges(score);
        var written = MidiFile.Read(path).GetNotes().OrderBy(note => note.Time).Take(4).ToList();
        Assert.Equal(starts.Select((start, index) => (long)(index * QuarterTicks) + start), written.Select(note => note.Time));
        Assert.Equal(ends.Zip(starts, (end, start) => (long)(end - start)), written.Select(note => note.Length));
        Assert.Equal("", VelocityTestSong.SaveAs(score, Path.Combine(folder.Path, "song.gp"), out string gpWarning));
        Assert.Contains("timing", gpWarning, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Randomize_UndoRestoresStartsAndEndsExactly()
    {
        var score = VelocityTestSong.Make();

        EditTestHelper.AssertUndoRestoresBytes(score, Randomize(new RandomizeSettings(LengthPercent: 30, StartTicks: TickRange, EndTicks: TickRange), 23));
    }

    private const string MiddleTex = "\\title \"T\" . \\track \"A\" :4 5.3 7.3 5.2 8.2 | 5.3 7.3 5.2 8.2 |";
    private const string LowestTex = "\\title \"T\" . \\track \"A\" :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |";
    private const int LowestPitch = 40;
    private static readonly int[] CMajorClasses = [0, 2, 4, 5, 7, 9, 11];

    private static List<SelectedItem> FirstBeats() => [.. Enumerable.Range(0, 4).Select(beat => new SelectedItem(NoteCommandTests.Beat(0, beat), null))];

    private static int[] Pitches(Score score) => [.. ScoreFacts.AllNotes(score).Take(4).Select(note => (int)note.RealValue)];

    private static RandomizeCommand RandomPitch(RandomPitchRange range, int seed, int? velocityPoints = null) =>
        new(FirstBeats(), new RandomizeSettings(VelocityPoints: velocityPoints, Pitch: range), seed);

    [Fact]
    public void Randomize_SemitoneRangeKeepsEveryPitchInsideTheRange_OnAPlayableStringAndFret()
    {
        for (int seed = 1; seed <= 12; seed++)
        {
            var score = TestSongs.FromAlphaTex(MiddleTex);
            int[] before = Pitches(score);

            var result = RandomPitch(new RandomPitchRange(3), seed).Apply(score);

            Assert.True(result.Success, result.Message);
            var after = Pitches(score);
            Assert.All(after.Zip(before), pair => Assert.InRange(pair.First, pair.Second - 3, pair.Second + 3));
            Assert.All(ScoreFacts.AllNotes(score).Take(4), note => Assert.InRange(note.Fret, 0, 24));
        }
    }

    [Fact]
    public void Randomize_SameSeedGivesTheSamePitches_AndSomeSeedChangesThem()
    {
        var first = TestSongs.FromAlphaTex(MiddleTex);
        var second = TestSongs.FromAlphaTex(MiddleTex);
        var notChanged = Pitches(first);

        Assert.True(RandomPitch(new RandomPitchRange(5), 6).Apply(first).Success);
        Assert.True(RandomPitch(new RandomPitchRange(5), 6).Apply(second).Success);

        Assert.Equal(Pitches(first), Pitches(second));
        Assert.NotEqual(notChanged, Pitches(first));
    }

    [Fact]
    public void Randomize_DiatonicRangeGivesNotesOfTheScaleInsideTheSteps()
    {
        var cMajor = new ScaleChoice(ScaleTable.Find("Major")!, 0);
        for (int seed = 1; seed <= 12; seed++)
        {
            var score = TestSongs.FromAlphaTex(MiddleTex);
            int[] before = Pitches(score);

            var result = RandomPitch(new RandomPitchRange(2, cMajor), seed).Apply(score);

            Assert.True(result.Success, result.Message);
            var after = Pitches(score);
            Assert.All(after, pitch => Assert.Contains(pitch % 12, CMajorClasses));
            for (int index = 0; index < after.Length; index++)
            {
                Assert.InRange(after[index], DiatonicStep.Step(before[index], cMajor, -2, OutsideDirection.Up), DiatonicStep.Step(before[index], cMajor, 2, OutsideDirection.Up));
            }
        }
    }

    [Fact]
    public void Randomize_ABeatWithNoPlayableResultKeepsItsPitchAndIsListed()
    {
        bool anySkipped = false;
        for (int seed = 1; seed <= 12; seed++)
        {
            var score = TestSongs.FromAlphaTex(LowestTex);

            var result = RandomPitch(new RandomPitchRange(5), seed).Apply(score);

            Assert.All(Pitches(score), pitch => Assert.InRange(pitch, LowestPitch, LowestPitch + 5));
            anySkipped |= result.Message.StartsWith("Skipped", StringComparison.Ordinal);
            Assert.True(result.Success || result.Message.StartsWith("Skipped", StringComparison.Ordinal));
        }

        Assert.True(anySkipped);
    }

    [Fact]
    public void Randomize_PitchTogetherWithVelocityIsOneUndoStep_ThatRestoresTheSongExactly()
    {
        var score = TestSongs.FromAlphaTex(MiddleTex);
        var command = RandomPitch(new RandomPitchRange(4), 9, velocityPoints: 40);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(command.Apply(score).Success);
        Assert.NotEqual(before, EditTestHelper.SavedContent(score));
        Assert.Contains(ScoreFacts.AllNotes(score).Take(4), NotePerformances.Has);
        command.Undo(score);

        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.DoesNotContain(ScoreFacts.AllNotes(score), NotePerformances.Has);
    }

    [Fact]
    public void Randomize_PitchThatMovesSingleNotesToOtherStrings_GivesEveryNoteTheSameVelocityAsWithoutPitch()
    {
        const string song = "\\title \"T\" . \\track \"A\" :4 1.6 1.5 1.4 1.3 | 1.2 1.1 1.6 1.5 |";
        static List<SelectedItem> Singles(Score score) =>
            [.. ScoreFacts.AllNotes(score).Select(note => new SelectedItem(BeatPosition.Of(note.Beat), (int)note.String))];
        static List<int?> VelocitiesOf(Score score) => [.. ScoreFacts.AllNotes(score).Select(note => NotePerformances.Get(note)?.Velocity)];
        bool anyStringChanged = false;
        for (int seed = 1; seed <= 8; seed++)
        {
            var plain = TestSongs.FromAlphaTex(song);
            var pitched = TestSongs.FromAlphaTex(song);
            var strings = ScoreFacts.AllNotes(pitched).Select(note => note.String).ToList();
            var settings = new RandomizeSettings(VelocityPoints: 30);
            var withPitch = new RandomizeCommand(Singles(pitched), settings with { Pitch = new RandomPitchRange(7) }, seed);

            Assert.True(new RandomizeCommand(Singles(plain), settings, seed).Apply(plain).Success);
            EditTestHelper.AssertUndoAndRedo(pitched, withPitch);
            Assert.True(withPitch.Apply(pitched).Success);

            Assert.Equal(VelocitiesOf(plain), VelocitiesOf(pitched));
            anyStringChanged |= !strings.SequenceEqual(ScoreFacts.AllNotes(pitched).Select(note => note.String));
        }

        Assert.True(anyStringChanged);
    }

    [Fact]
    public void Randomize_RefusesWithNoPropertyOnOrNothingSelected()
    {
        var score = VelocityTestSong.Make();

        var none = Randomize(new RandomizeSettings()).Apply(score);
        Assert.False(none.Success);
        Assert.Equal("No selected note changes with these settings.", none.Message);
        Assert.Equal("Nothing is selected.", new RandomizeCommand([], new RandomizeSettings(10, 10), 1).Apply(score).Message);
    }

    [Fact]
    public void Randomize_UndoPutsEveryNoteBackExactly_AlsoANoteThatHadNoValues()
    {
        var score = TestSongs.FromAlphaTex(VelocityTestSong.Tex);

        EditTestHelper.AssertUndoRestoresBytes(score, Randomize(new RandomizeSettings(30, 30), 11));

        Assert.DoesNotContain(ScoreFacts.AllNotes(score), NotePerformances.Has);
    }

    [Theory]
    [InlineData("3.6 -.6 5.6 5.6 |", 0, 0, 0, 1)]
    [InlineData("5.6 5.6 5.6 3.6 | -.6 r r r |", 0, 3, 1, 0)]
    [InlineData("(3.6 5.5) (-.6 7.5) r r |", 0, 0, 0, 1)]
    public void RandomPitch_GivesBothPartsOfAHeldNoteTheSamePitch(string bars, int firstBar, int firstBeat, int heldBar, int heldBeat)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 " + bars);
        var voices = score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0]).ToList();
        SelectedItem[] items = [.. voices.SelectMany((voice, bar) => voice.Beats.Select((beat, index) => new SelectedItem(new BeatPosition(0, 0, bar, 0, index), null)))];
        var before = EditTestHelper.SavedContent(score);

        for (int seed = 0; seed < 20; seed++)
        {
            var command = new RandomizePitchCommand(items, new RandomPitchRange(2), seed);

            var result = command.Apply(score);

            Assert.True(result.Success, result.Message);
            Assert.DoesNotContain("tied", result.Message, StringComparison.Ordinal);
            var held = score.Tracks[0].Staves[0].Bars[heldBar].Voices[0].Beats[heldBeat].Notes.Single(note => note.IsTieDestination);
            var struck = score.Tracks[0].Staves[0].Bars[firstBar].Voices[0].Beats[firstBeat].Notes.Single(note => note.TieDestination is not null);
            Assert.Equal((int)struck.RealValue, (int)held.RealValue);
            command.Undo(score);
            Assert.Equal(before, EditTestHelper.SavedContent(score));
        }
    }
}
