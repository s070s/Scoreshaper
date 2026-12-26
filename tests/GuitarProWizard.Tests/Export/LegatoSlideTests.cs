using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>SS-QB6-C04-A01: after a legato slide the second note sounds at its own pitch, and the pitch wheel stays in its range.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class LegatoSlideTests
{
    private const long Quarter = 960;
    private const int Centre = 8192;
    private const int Semitone = 512;
    private const int LowString = 40; // fret n of the low E string sounds 40 + n

    private static Score Tex(string bars) => TestSongs.FromAlphaTex("\\tempo 120 . " + bars);

    private static List<TimedEvent> Events(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents()];

    /// <summary>The struck notes as (tick, key).</summary>
    private static List<(long Time, int Key)> Struck(List<TimedEvent> events) =>
        [.. events.Where(IsStruck).Select(timed => (timed.Time, (int)((NoteOnEvent)timed.Event).NoteNumber))];

    private static bool IsStruck(TimedEvent timed) => timed.Event is NoteOnEvent on && on.Velocity > 0;

    /// <summary>The wheel value in force at a tick on the channel of the first note.</summary>
    private static int WheelAt(List<TimedEvent> events, long tick)
    {
        var channel = events.Select(timed => timed.Event).OfType<NoteOnEvent>().First().Channel;
        var last = events.LastOrDefault(timed => timed.Time <= tick && timed.Event is PitchBendEvent bend && bend.Channel == channel);
        return last is null ? Centre : ((PitchBendEvent)last.Event).PitchValue;
    }

    private static List<int> WheelValues(List<TimedEvent> events, long from, long until) =>
        [.. events.Where(timed => timed.Time >= from && timed.Time < until).Select(timed => timed.Event).OfType<PitchBendEvent>().Select(bend => (int)bend.PitchValue)];

    [Fact]
    public void ARunOfLegatoSlides_CountsFromTheStruckNote()
    {
        var events = Events(Tex(":4 5.6{sl} 7.6{sl} 9.6 r |"));

        Assert.Equal([(0, LowString + 5)], Struck(events));
        Assert.All(WheelValues(events, Quarter, 2 * Quarter), value => Assert.True(value >= Centre + (2 * Semitone)));
        Assert.Equal(Centre + (2 * Semitone), WheelAt(events, Quarter));
        Assert.Equal(Centre + (4 * Semitone), WheelAt(events, (3 * Quarter) - 1));
    }

    [Theory]
    [InlineData(":4 5.6{sl} 7.6{v} r r |", 2 * Quarter)]
    [InlineData(":4 5.6{sl} 7.6 -.6{v} r |", 3 * Quarter)]
    public void VibratoAndASlideOutOfTheSecondNote_MoveAroundItsOwnPitch(string bars, long until)
    {
        var events = Events(Tex(bars));

        var moved = WheelValues(events, Quarter + 1, Math.Min(until, (2 * Quarter) - 1));
        var all = WheelValues(events, Quarter + 1, until);

        Assert.Equal([(0, LowString + 5)], Struck(events));
        Assert.All(moved, value => Assert.InRange(value, Centre + Semitone, Centre + (3 * Semitone)));
        Assert.NotEmpty(all);
    }

    [Fact]
    public void ASlideOutOfTheSecondNote_StartsAtItsOwnPitch()
    {
        var events = Events(Tex(":4 5.6{sl} 7.6{sod} r r |"));

        var slide = WheelValues(events, Quarter + (Quarter / 2), 2 * Quarter);

        Assert.InRange(slide[0], Centre + (2 * Semitone) - 100, Centre + (2 * Semitone));
        Assert.InRange(slide[^1], Centre - Semitone, Centre - Semitone + 100);
    }

    [Theory]
    // A bend of the second note, a note picked beside it, a muted first note, and a way past the wheel's range.
    [InlineData(":4 5.6{sl} 7.6{be (0 0 60 4)} r r |", LowString + 7)]
    [InlineData(":4 5.6{sl} (7.6 0.5) r r |", LowString + 7)]
    [InlineData(":4 5.6{sl pm} 7.6 r r |", LowString + 7)]
    [InlineData(":4 7.6{sl} 24.6 r r |", LowString + 24)]
    [InlineData(":4 22.6{sl} 0.6 r r |", LowString)]
    public void ASecondNoteTheWheelCannotGive_IsStruckAtItsWrittenStart(string bars, int key)
    {
        var score = Tex(bars);
        var slide = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].SlideOutType;

        var events = Events(score);

        Assert.Contains((Quarter, key), Struck(events));
        Assert.All(WheelValues(events, 0, 4 * Quarter), value => Assert.InRange(value, 0, 16383));
        Assert.Equal(slide, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].SlideOutType);
    }

    [Theory]
    [InlineData(":4 5.6{sl pm} 3.6 r r |")]
    [InlineData(":4 5.6{sl pm} 3.6{pm} r r |")]
    [InlineData(":4 5.6{sl x} 3.6 r r |")]
    public void ANoteSlidTowardsFromAMutedOne_HasANoteOnAtItsWrittenStart(string bars)
    {
        Assert.Contains((Quarter, LowString + 3), Struck(Events(Tex(bars))));
    }

    [Fact]
    public void TheSameInsideARepeat_EachTime()
    {
        var events = Events(Tex("\\ro \\rc 2 :4 5.6{sl} (7.6 0.5) r r |"));

        Assert.Equal(2, Struck(events).Count(note => note.Key == LowString + 7));
    }

    [Theory]
    [InlineData(240)]
    [InlineData(475)]
    public void AnExactLengthOfTheFirstNote_StrikesTheSecondOne(int length)
    {
        var score = Tex(":4 5.6{sl} 7.6 r r |");
        NotePerformances.Set(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0], new NotePerformance(LengthTicks: length));
        NotePerformances.Set(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0], new NotePerformance(Velocity: 33));

        var events = Events(score);

        var second = events.Single(timed => timed.Time == Quarter && IsStruck(timed));
        Assert.Equal(33, (int)((NoteOnEvent)second.Event).Velocity);
    }

    [Theory]
    [InlineData("sl", "7.6", "23.6")]
    [InlineData("ss", "7.6", "24.6")]
    [InlineData("ss", "22.6", "0.6")]
    public void AWideGlide_NeverTurnsBack(string slide, string from, string to)
    {
        var events = Events(Tex($":4 {from}{{{slide}}} {to} r r |"));

        var glide = WheelValues(events, 0, Quarter);
        bool rises = to != "0.6";

        Assert.All(glide, value => Assert.InRange(value, 0, 16383));
        Assert.Equal(rises ? glide.Order() : glide.OrderDescending(), glide);
    }

    // Each question walks the whole chain back: asked again for every note of it, the time doubled with each further slide.
    private static async Task<List<TimedEvent>> EventsInTime(string bars)
    {
        var score = Tex(bars);
        return await Task.Run(() => Events(score)).WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(40)]
    public async Task ALongRunOfLegatoSlides_IsWritten(int count)
    {
        var frets = Enumerable.Range(0, count).Select(index => index % 2 == 0 ? "5.6" : "7.6").ToList();
        var bars = ":4 " + string.Join(' ', frets.Select((fret, index) => index < count - 1 ? fret + "{sl}" : fret));

        var events = await EventsInTime(bars);

        Assert.Equal([(0, LowString + 5)], Struck(events));
        for (int index = 0; index < count; index++)
        {
            Assert.Equal(Centre + (index % 2 * 2 * Semitone), WheelAt(events, (index * Quarter) + 100));
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(24)]
    public async Task ALongRunOfSlidingDoubleStops_IsWritten(int count)
    {
        var chords = Enumerable.Range(0, count).Select(index =>
        {
            int fret = index % 2 == 0 ? 5 : 7;
            string mark = index < count - 1 ? "{sl}" : "";
            return $"({fret}.6{mark} {fret}.5{mark})";
        });

        var events = await EventsInTime(":4 " + string.Join(' ', chords));

        Assert.Equal([(0, LowString + 5), (0, LowString + 10)], Struck(events).Order().ToList());
        for (int index = 0; index < count; index++)
        {
            Assert.Equal(Centre + (index % 2 * 2 * Semitone), WheelAt(events, (index * Quarter) + 100));
        }
    }
}
