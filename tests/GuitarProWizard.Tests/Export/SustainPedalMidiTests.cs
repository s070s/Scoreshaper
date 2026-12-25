using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>The sustain pedal marks of a piano track are heard and written into the MIDI file as controller 64.</summary>
public sealed class SustainPedalMidiTests
{
    private const long Bar = 3840;
    private const int Pedal = 64;

    private const string Piano = "\\track \"P\" \\instrument 0 ";
    private const string ThreeBars = Piano + ":4 c4 c4 c4 c4 | c4 c4 c4 c4 | c4 c4 c4 c4 |";
    private const string RepeatedSecondBar = Piano + ":4 c4 c4 c4 c4 | \\ro \\rc 2 c4 c4 c4 c4 | c4 c4 c4 c4 |";

    private static void Mark(Score score, int barIndex, SustainPedalMarkerType type, double place)
    {
        var bar = score.Tracks[0].Staves[0].Bars[barIndex];
        bar.SustainPedals.Add(new SustainPedalMarker { Bar = bar, PedalType = type, RatioPosition = place });
    }

    /// <summary>The pedal messages of the track's first channel as (tick, value), in the order of the file.</summary>
    private static List<(long Tick, int Value)> PedalOf(Score score)
    {
        int channel = (int)score.Tracks[0].PlaybackInfo.PrimaryChannel;
        return [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents()
            .Where(timed => timed.Event is ControlChangeEvent change && change.ControlNumber == Pedal && change.Channel == channel)
            .Select(timed => (timed.Time, (int)((ControlChangeEvent)timed.Event).ControlValue))];
    }

    [Fact]
    public void APedalStretch_GivesOnePairOfController64()
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        Mark(score, 1, SustainPedalMarkerType.Down, 0.25);
        Mark(score, 1, SustainPedalMarkerType.Up, 0.75);

        Assert.Equal([(Bar + 960, 127), (Bar + 2880, 0)], PedalOf(score));
    }

    [Fact]
    public void ARepeatedBar_GivesTwoPairs()
    {
        var score = TestSongs.FromAlphaTex(RepeatedSecondBar);
        Mark(score, 1, SustainPedalMarkerType.Down, 0);
        Mark(score, 1, SustainPedalMarkerType.Up, 0.5);

        Assert.Equal([(Bar, 127), (Bar + 1920, 0), (Bar * 2, 127), ((Bar * 2) + 1920, 0)], PedalOf(score));
    }

    [Fact]
    public void APedalThatIsNeverLifted_EndsWithTheSong()
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        Mark(score, 1, SustainPedalMarkerType.Down, 0.5);

        Assert.Equal([(Bar + 1920, 127), (Bar * 3, 0)], PedalOf(score));
    }

    [Fact]
    public void AHoldAfterAnUp_PressesAgain()
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        Mark(score, 0, SustainPedalMarkerType.Down, 0);
        Mark(score, 0, SustainPedalMarkerType.Up, 0.5);
        Mark(score, 0, SustainPedalMarkerType.Hold, 0.75);
        Mark(score, 0, SustainPedalMarkerType.Up, 1);

        Assert.Equal([(0L, 127), (1920L, 0), (2880L, 127), (Bar, 0)], PedalOf(score));
    }

    [Fact]
    public void APedalChange_LiftsJustBeforeAndPressesAgain()
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        Mark(score, 0, SustainPedalMarkerType.Down, 0);
        Mark(score, 0, SustainPedalMarkerType.Hold, 0.5);
        Mark(score, 0, SustainPedalMarkerType.Up, 1);

        Assert.Equal([(0L, 127), (1919L, 0), (1920L, 127), (Bar, 0)], PedalOf(score));
    }

    [Fact]
    public void AStretchOverARepeatSign_IsLiftedAtTheJumpAndPressedAgainAfterIt()
    {
        var score = TestSongs.FromAlphaTex(RepeatedSecondBar);
        Mark(score, 0, SustainPedalMarkerType.Down, 0.5);
        Mark(score, 2, SustainPedalMarkerType.Up, 0.5);

        Assert.Equal([(1920L, 127), ((Bar * 2) - 1, 0), (Bar * 2, 127), ((Bar * 3) + 1920, 0)], PedalOf(score));
    }
}
