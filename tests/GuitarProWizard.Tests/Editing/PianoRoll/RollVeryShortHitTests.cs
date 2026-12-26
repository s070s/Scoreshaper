using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A drum pad ends its note at once: the hits count however short they are, and a pad that fires twice gives one (R7-U05-003).</summary>
public class RollVeryShortHitTests
{
    private const int Step = 240;
    private const int Snare = 38;

    private static RollTakeRecorder Started(bool isDrumTake)
    {
        var recorder = new RollTakeRecorder();
        recorder.Start(RollTempoMap.Steady(120), 0, 0, Step, isDrumTake: isDrumTake);
        return recorder;
    }

    private static void Hit(RollTakeRecorder recorder, double on, double length, int velocity = 90)
    {
        recorder.Feed(MidiInputEvent.NoteOn(Snare, velocity, on));
        recorder.Feed(MidiInputEvent.NoteOff(Snare, on + length));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void AVeryShortDrumHit_IsKeptAndDrawn(double length)
    {
        var recorder = Started(isDrumTake: true);
        Hit(recorder, 500, length, velocity: 77);

        Assert.Equal(77, Assert.Single(recorder.LiveNotes(600)).Velocity);
        var note = Assert.Single(recorder.Stop(1000).Notes);
        Assert.Equal((Snare, 77, 960L), (note.Pitch, note.Velocity, note.WrittenStartTick));
    }

    [Theory]
    [InlineData(500)]
    [InlineData(12)] // the two hits lie on both sides of a place of the finest grid
    public void TwoDrumHitsWithinTwentyMilliseconds_AreOne_WithTheLouderVelocity(double first)
    {
        var recorder = Started(isDrumTake: true);
        Hit(recorder, first, 5, velocity: 60);
        Hit(recorder, first + 8, 5, velocity: 110);

        var note = Assert.Single(recorder.Stop(1000).Notes);
        Assert.Equal(110, note.Velocity);
        Assert.Equal((long)Math.Round(first * 960 / 500), note.ExactStartTick + note.TidiedTicks);
    }

    [Fact]
    public void TwoDrumHitsFortyMillisecondsApart_StayTwo()
    {
        var recorder = Started(isDrumTake: true);
        Hit(recorder, 500, 5);
        Hit(recorder, 540, 5);

        Assert.Equal(2, recorder.Stop(1000).Notes.Count);
    }

    [Fact]
    public void AVeryShortTouchOfAPianoKey_IsStillLeftOut()
    {
        var recorder = Started(isDrumTake: false);
        Hit(recorder, 500, 5);

        Assert.Empty(recorder.LiveNotes(600));
        Assert.Empty(recorder.Stop(1000).Notes);
    }
}
