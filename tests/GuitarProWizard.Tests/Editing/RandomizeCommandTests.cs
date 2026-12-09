using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

public class RandomizeCommandTests
{
    private const int QuarterTicks = 960;

    private static RandomizeCommand Randomize(RandomizeSettings settings, int seed = 3) => new(VelocityTestSong.FirstBar(), settings, seed);

    private static int[] Lengths(Score score) =>
        [.. ScoreFacts.AllNotes(score).Take(VelocityTestSong.Start.Length).Select(note => NotePerformances.Get(note)?.LengthTicks ?? QuarterTicks)];

    [Fact]
    public void Randomize_LengthAndVelocityStayInsideTheirPercentNoteByNote_AndNotationAndOffsetStay()
    {
        var score = VelocityTestSong.Make();
        var factsBefore = EditTestHelper.NoteFacts(score);

        Assert.True(Randomize(new RandomizeSettings(LengthPercent: 20, VelocityPercent: 25)).Apply(score).Success);

        var lengths = Lengths(score);
        var velocities = VelocityTestSong.Velocities(score);
        for (int index = 0; index < lengths.Length; index++)
        {
            Assert.InRange(lengths[index], QuarterTicks * 80 / 100, QuarterTicks * 120 / 100);
            Assert.InRange(velocities[index], Math.Max(1, (int)Math.Floor(VelocityTestSong.Start[index] * 0.75)), Math.Min(127, (int)Math.Ceiling(VelocityTestSong.Start[index] * 1.25)));
        }

        Assert.NotEqual(Enumerable.Repeat(QuarterTicks, 4), lengths);
        Assert.NotEqual(VelocityTestSong.Start, velocities);
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(score));
        Assert.All(ScoreFacts.AllNotes(score).Take(4), note => Assert.Equal(7, NotePerformances.Get(note)!.OffsetTicks));
    }

    [Fact]
    public void Randomize_APropertyThatIsOffIsUntouched()
    {
        var lengthOnly = VelocityTestSong.Make();
        var velocityOnly = VelocityTestSong.Make();

        Assert.True(Randomize(new RandomizeSettings(LengthPercent: 50)).Apply(lengthOnly).Success);
        Assert.True(Randomize(new RandomizeSettings(VelocityPercent: 50)).Apply(velocityOnly).Success);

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
        Assert.True(Randomize(new RandomizeSettings(VelocityPercent: 30), 42).Apply(velocityOnly).Success);

        Assert.Equal(Lengths(first), Lengths(second));
        Assert.Equal(VelocityTestSong.Velocities(first), VelocityTestSong.Velocities(second));
        Assert.NotEqual(Lengths(first).Concat(VelocityTestSong.Velocities(first)), Lengths(other).Concat(VelocityTestSong.Velocities(other)));
        Assert.Equal(VelocityTestSong.Velocities(first), VelocityTestSong.Velocities(velocityOnly));
    }

    [Fact]
    public void Randomize_AFullPercentKeepsVelocitiesInside1To127_AndLengthsAtLeastOneTick()
    {
        var score = VelocityTestSong.Make();

        Assert.True(Randomize(new RandomizeSettings(100, 100), 21).Apply(score).Success);

        Assert.All(VelocityTestSong.Velocities(score), velocity => Assert.InRange(velocity, 1, 127));
        Assert.All(Lengths(score), length => Assert.InRange(length, 1, 2 * QuarterTicks));
    }

    [Fact]
    public void Randomize_MidiSaveHoldsTheExactSoundLengths()
    {
        using var folder = new TempFolder("randomize");
        var score = VelocityTestSong.Make();
        Assert.True(Randomize(new RandomizeSettings(LengthPercent: 40, VelocityPercent: 40)).Apply(score).Success);
        string path = Path.Combine(folder.Path, "song.mid");

        Assert.Equal("", VelocityTestSong.SaveAs(score, path, out string warning));

        Assert.Equal("", warning);
        Assert.Equal(Lengths(score), MidiFile.Read(path).GetNotes().OrderBy(note => note.Time).Take(4).Select(note => (int)note.Length));
        Assert.Equal(VelocityTestSong.Velocities(score), VelocityTestSong.MidiVelocities(path).Take(4));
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
}
