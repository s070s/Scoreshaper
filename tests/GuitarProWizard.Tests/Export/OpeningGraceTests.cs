using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>SS-QB-C04-B11: a song that begins with grace notes stays on the grid; only the grace notes take their time from the first note.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OpeningGraceTests
{
    private const int Quarter = 960;
    private const int Bar = 4 * Quarter;

    private static MidiFile Midi(Score score) => MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));

    private static List<long> Starts(MidiFile midi) => [.. midi.GetNotes().OrderBy(note => note.Time).Select(note => note.Time)];

    [Fact]
    public void BendsBehindAGraceNote_AreNotLate()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . :4 5.6{gr} 5.6 r r r | 5.5{ss} 7.5 7.4{tb (-4 -4)} r |");
        const int centre = 8192;

        var wheel = Midi(score).GetTimedEvents().Where(timed => timed.Event is PitchBendEvent)
            .Select(timed => (timed.Time, Value: (int)((PitchBendEvent)timed.Event).PitchValue)).OrderBy(point => point.Time).ToList();

        // The slide reaches its end where the second note starts, and the whammy bar move starts with its note.
        Assert.Equal(Bar + Quarter, wheel.Last(point => point.Time < Bar + (2 * Quarter)).Time);
        Assert.Equal(Bar + (2 * Quarter), wheel.First(point => point.Time >= Bar + (2 * Quarter) && point.Value != centre).Time);
    }

    [Fact]
    public void OneGraceNote_TakesItsTimeFromTheFirstNote_AndTheRestStaysOnTheGrid()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . :4 3.6{gr} 1.6 1.6 1.6 1.6 | \\ts 3 4 2.6 2.6 2.6 |");
        score.MasterBars[0].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 60, RatioPosition = 0.5, IsVisible = true });

        var midi = Midi(score);

        Assert.Equal([0, 120, 960, 1920, 2880, Bar, Bar + Quarter, Bar + (2 * Quarter)], Starts(midi));
        var events = midi.GetTimedEvents();
        Assert.Contains(events, timed => timed.Time == Bar && timed.Event is TimeSignatureEvent { Numerator: 3 });
        Assert.Contains(events, timed => timed.Time == 2 * Quarter && timed.Event is SetTempoEvent);
        Assert.All(events.Where(timed => timed.Event is ProgramChangeEvent), timed => Assert.Equal(0, timed.Time));
    }

    [Fact]
    public void TwoGraceNotes_StandOneAfterTheOther_AndTheBarsFitTheNotes()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . :4 3.6{gr} 4.6{gr} 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 |");
        var playback = new EditorPlayback(score);
        Assert.True(playback.TryPrepare(out var sound, out string problem), problem);

        Assert.Equal([0, 60, 120, 960, 1920], Starts(Midi(score)).Take(5));
        Assert.Equal([0, 2000], playback.PlayedBars().Select(bar => Math.Round(bar.StartMilliseconds)));
        Assert.Equal(500, sound!.Events.Where(message => message.IsNoteOn).Select(message => Math.Round(message.Milliseconds)).ElementAt(3));
        Assert.All(playback.StartsInMilliseconds(0, new PlayPosition(0, 0)), start => Assert.Equal(0, start));
    }

    [Fact]
    public void AGraceNoteBeforeAVeryShortNote_LeavesBothAudible()
    {
        var score = TestSongs.FromAlphaTex(":32 3.6{gr} 1.6 1.6 1.6 1.6 |");

        var notes = Midi(score).GetNotes().OrderBy(note => note.Time).Take(2).ToList();

        Assert.Equal([0, 60], notes.Select(note => note.Time));
        Assert.All(notes, note => Assert.True(note.Length >= 30, $"length {note.Length}"));
    }

    [Fact]
    public void ASlideAfterAnOpeningGraceNote_EndsAtTheStartOfTheNextNote()
    {
        var score = TestSongs.FromAlphaTex(":4 3.6{gr} 1.6 1.6 1.6 1.6 | 1.6{sl} 3.6 r r |");

        var events = Midi(score).GetTimedEvents();

        long lastBend = events.Last(timed => timed.Event is PitchBendEvent { PitchValue: not 8192 }).Time;
        Assert.InRange(lastBend, Bar, Bar + Quarter);
    }

    [Fact]
    public void AWhammyBarThatBeginsAboveThePitch_DoesNotDelayTheSong()
    {
        var score = TestSongs.FromAlphaTex("\\track \"A\" :4 1.6{tb (4 0)} 1.6 r r | \\track \"B\" :4 2.5 2.5 r r |");

        Assert.Equal([0, 0, 960, 960], Starts(Midi(score)));
    }
}
