using AlphaTab.Model;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>SS-QB7-C04-C02: a note held into a bar that a repeat or an ending jumps to is struck there, and a note held out of the bar before ends.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class JumpedTieTests
{
    private const long Quarter = 960;
    private const long Bar = 4 * Quarter;
    private const int Centre = 8192;
    private const int Semitone = 512;
    private const int LowString = 40; // fret n of the low E string sounds 40 + n
    private const int HighString = 64;

    private static List<TimedEvent> Events(string bars) => Events(TestSongs.FromAlphaTex("\\tempo 120 . " + bars));

    private static List<TimedEvent> Events(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents()];

    /// <summary>The notes as (start, end, key).</summary>
    private static List<(long Start, long End, int Key)> Notes(List<TimedEvent> events)
    {
        var notes = new List<(long Start, long End, int Key)>();
        for (int place = 0; place < events.Count; place++)
        {
            if (events[place].Event is NoteOnEvent on && on.Velocity > 0)
            {
                var end = events.Skip(place).First(timed => timed.Event is NoteOffEvent off && off.Channel == on.Channel && off.NoteNumber == on.NoteNumber);
                notes.Add((events[place].Time, end.Time, on.NoteNumber));
            }
        }

        return notes;
    }

    /// <summary>The wheel value a note is struck with: the last one written in front of its note-on, on its own channel.</summary>
    private static int WheelAtStrike(List<TimedEvent> events, long tick, int key)
    {
        int place = events.FindIndex(timed => timed.Time == tick && timed.Event is NoteOnEvent on && on.Velocity > 0 && on.NoteNumber == key);
        var channel = ((NoteOnEvent)events[place].Event).Channel;
        return events.Take(place).Select(timed => timed.Event).OfType<PitchBendEvent>().Last(bend => bend.Channel == channel).PitchValue;
    }

    private static List<int> WheelValues(List<TimedEvent> events, long from, long until) =>
        [.. events.Where(timed => timed.Time >= from && timed.Time < until).Select(timed => timed.Event).OfType<PitchBendEvent>().Select(bend => (int)bend.PitchValue)];

    [Fact]
    public void ANoteHeldIntoARepeat_IsStruckInTheSecondRound()
    {
        var events = Events(":1 5.6 | \\ro \\rc 2 :2 -.6 r | r |");

        Assert.Equal([(0, Bar + (2 * Quarter), LowString + 5), (2 * Bar, (2 * Bar) + (2 * Quarter), LowString + 5)], Notes(events));
        var struck = events.Select(timed => timed.Event).OfType<NoteOnEvent>().ToList();
        Assert.Equal(struck[0].Velocity, struck[1].Velocity);
        Assert.Equal(struck[0].Channel, struck[1].Channel);
    }

    [Fact]
    public void ANoteHeldIntoASecondEnding_IsStruck_AndTheOneHeldIntoTheFirstEnds()
    {
        // Bar 1 is held into the first ending, whose last note is held into the second one.
        var events = Events("\\ro :1 5.6 | \\ae 1 \\rc 2 :2 -.6 7.6 | \\ae 2 :1 -.6 |");

        Assert.Equal(
            [
                (0, Bar + (2 * Quarter), LowString + 5),
                (Bar + (2 * Quarter), 2 * Bar, LowString + 7),
                (2 * Bar, 3 * Bar, LowString + 5),
                (3 * Bar, 4 * Bar, LowString + 7),
            ],
            Notes(events));
    }

    [Fact]
    public void ANoteHeldThroughBothEndings_RingsOnIntoTheSecond()
    {
        var events = Events("\\ro :1 5.6 | \\ae 1 \\rc 2 -.6 | \\ae 2 -.6 |");

        Assert.Equal([(0, 2 * Bar, LowString + 5), (2 * Bar, 4 * Bar, LowString + 5)], Notes(events));
    }

    [Fact]
    public void ALegatoSlideIntoARepeat_StrikesItsSecondNoteInTheSecondRound()
    {
        var events = Events(":1 5.6{sl} | \\ro \\rc 2 7.6{v} | r |");

        Assert.Equal([(0, 2 * Bar, LowString + 5), (2 * Bar, 3 * Bar, LowString + 7)], Notes(events));
        Assert.All(WheelValues(events, Bar, 2 * Bar), value => Assert.InRange(value, Centre + Semitone, Centre + (3 * Semitone)));
        Assert.Equal(Centre, WheelAtStrike(events, 2 * Bar, LowString + 7));
        Assert.All(WheelValues(events, (2 * Bar) + 1, 3 * Bar), value => Assert.InRange(value, Centre - Semitone, Centre + Semitone));
    }

    [Fact]
    public void ARunOfLegatoSlidesIntoARepeat_CountsFromTheStruckNote()
    {
        var events = Events(":1 5.6{sl} | \\ro \\rc 2 :2 7.6{sl} 9.6 | r |");

        Assert.Equal([(0, 2 * Bar, LowString + 5), (2 * Bar, 3 * Bar, LowString + 7)], Notes(events));
        Assert.Equal(Centre + (4 * Semitone), WheelValues(events, Bar, 2 * Bar)[^1]);
        Assert.Equal(Centre, WheelAtStrike(events, 2 * Bar, LowString + 7));
        Assert.Equal(Centre + (2 * Semitone), WheelValues(events, 2 * Bar, 3 * Bar)[^1]);
    }

    [Fact]
    public void ASlideBackToTheFirstPitch_CountsFromTheStruckNoteToo()
    {
        var events = Events(":1 5.6{sl} | \\ro \\rc 2 :2 7.6{sl} 5.6{v} | r |");

        var last = WheelValues(events, (2 * Bar) + (2 * Quarter) + 1, 3 * Bar);
        Assert.All(last, value => Assert.InRange(value, Centre - (3 * Semitone), Centre - Semitone));
    }

    [Fact]
    public void ALegatoSlideIntoAFirstEnding_IsNotHeardInTheSecondRound()
    {
        var events = Events("\\ro :1 5.6{sl} | \\ae 1 \\rc 2 7.6 | \\ae 2 3.6 |");

        Assert.Equal([(0, 2 * Bar, LowString + 5), (2 * Bar, 3 * Bar, LowString + 5), (3 * Bar, 4 * Bar, LowString + 3)], Notes(events));
        Assert.Contains(WheelValues(events, 0, Bar), value => value > Centre + Semitone);
        Assert.All(WheelValues(events, 2 * Bar, 4 * Bar), value => Assert.Equal(Centre, value));
    }

    [Fact]
    public void ABentNoteHeldIntoARepeat_IsStruckAtItsBentHeight()
    {
        var events = Events(":1 5.3{be (0 0 60 4)} | \\ro \\rc 2 (-.3 0.1) | r |");

        int key = Notes(events)[0].Key;
        Assert.Equal(Centre + (2 * Semitone), WheelAtStrike(events, 2 * Bar, key));
        Assert.Equal(Centre, WheelAtStrike(events, 2 * Bar, HighString));
    }

    [Fact]
    public void AHeldNoteWithItsOwnRelease_IsStruckWhereTheReleaseBegins()
    {
        var events = Events(":1 5.3{be (0 0 60 4)} | \\ro \\rc 2 -.3{be (0 4 60 0)} | r |");

        Assert.Equal(Centre + (2 * Semitone), WheelAtStrike(events, 2 * Bar, Notes(events)[0].Key));
        Assert.Equal(Centre, WheelValues(events, 2 * Bar, (3 * Bar) + 1)[^1]);
    }

    [Fact]
    public void APlainHeldNoteAfterARoundThatEndsWithABend_StartsInTheMiddle()
    {
        var events = Events(":1 5.6 | \\ro -.6 | \\rc 2 5.3{be (0 0 60 4)} | r |");

        Assert.Equal(Centre, WheelAtStrike(events, 3 * Bar, LowString + 5));
    }

    [Theory]
    // A slide target with a bend of its own and a held tremolo note have note-ons of their own in every round.
    [InlineData(":1 5.6{sl} | \\ro \\rc 2 7.6{be (0 0 60 4)} | r |", LowString + 7, 2)]
    [InlineData(":1 5.6{tp 1} | \\ro \\rc 2 -.6{tp 1} | r |", LowString + 5, 18)]
    public void ANoteWithItsOwnStart_IsNotStruckTwice(string bars, int key, int times)
    {
        Assert.Equal(times, Notes(Events(bars)).Count(note => note.Key == key));
    }

    [Fact]
    public void AHeldDrumHit_IsNotStruckAgain()
    {
        var events = Events("\\track \"D\" \\instrument percussion \\ro :1 49 | \\ae 1 \\rc 2 49{t} | \\ae 2 49{t} |");

        Assert.Equal(2, Notes(events).Count);
    }
}
