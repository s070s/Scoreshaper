using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Note = AlphaTab.Model.Note;
using DryWetFile = Melanchall.DryWetMidi.Core.MidiFile;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The short MIDI that plays one bent note once, with its bend as pitch-wheel events, for hearing a bend as it is applied. It is cut out of the MIDI the song's own
/// export makes (<see cref="MidiWriter"/>, which turns a Guitar Pro bend or an exact pitch curve into pitch-wheel events), so the preview and the saved MIDI always agree: the
/// instrument, controller and tempo settings before the beat, then the bent notes and the wheel events over them, then the wheel back at the centre so the next sound is not bent.
/// A tied note is heard from the first note of its tie, and a note is cut from where the MIDI really starts it to where it ends it (swing, timing offset, exact length).
/// </summary>
public static class BendPreview
{
    private const int WheelCentre = 8192;

    // Half a quarter note: how far from its written place the MIDI may start a note (swing, timing offset) and it is still found.
    private const long StartReach = 480;

    // The tempo of a MIDI file without a tempo event: 120 beats a minute, in microseconds per quarter note.
    private const long DefaultTempo = 500_000;

    /// <summary>A bent note in the written MIDI: where it is written, its note-on and note-off (none when not found), and whether no tied note follows it.</summary>
    private sealed record BentSound(long WrittenStart, TimedEvent? On, TimedEvent? Off, bool EndsItsTie);

    /// <summary>Null when no note of the beat has a bend (nothing to hear), the beat is not played, or it is a rest.</summary>
    public static byte[]? Midi(Score score, Beat beat)
    {
        var bentNotes = beat.Notes.Where(note => !note.IsPercussion && (note.BendPoints is { Count: > 0 } || NotePerformances.Get(note)?.Wheel.Count > 0)).ToList();
        if (bentNotes.Count == 0)
        {
            return null;
        }

        var bytes = MidiWriter.ToBytes(score, out var playedBars);
        var played = playedBars.FirstOrDefault(candidate => (int)candidate.Bar.Index == (int)beat.Voice.Bar.Index);
        if (played is null)
        {
            return null;
        }

        var track = beat.Voice.Bar.Staff.Track;
        var channels = new HashSet<int> { (int)track.PlaybackInfo.PrimaryChannel, (int)track.PlaybackInfo.SecondaryChannel };

        using var stream = new MemoryStream(bytes);
        var file = DryWetFile.Read(stream);
        var events = file.GetTrackChunks().SelectMany(trackChunk => trackChunk.GetTimedEvents()).ToList();
        var sounds = bentNotes.Select(note => FindSound(events, channels, note, playedBars, played)).ToList();

        long writtenStart = (long)(played.StartTick + beat.PlaybackStart);
        long start = sounds.Min(sound => Math.Min(sound.WrittenStart, sound.On?.Time ?? sound.WrittenStart));
        start = Math.Max(start, 0);
        long end = (long)(played.StartTick + beat.PlaybackStart + beat.PlaybackDuration);
        // A note tied on further is stopped at the end of the selected note; only the last note of a tie may ring past it.
        end = Math.Max(end, sounds.Where(sound => sound.EndsItsTie).Select(sound => sound.Off?.Time ?? writtenStart).DefaultIfEmpty(writtenStart).Max());

        var noteOns = sounds.Select(sound => sound.On?.Event).OfType<MidiEvent>().ToHashSet(ReferenceEqualityComparer.Instance);
        var noteOffs = sounds.Select(sound => sound.Off?.Event).OfType<MidiEvent>().ToHashSet(ReferenceEqualityComparer.Instance);
        var chunk = new TrackChunk();
        using (var manager = chunk.ManageTimedEvents())
        {
            if (TempoAt(events, start) is { } tempo)
            {
                manager.Objects.Add(new TimedEvent(tempo.Clone(), 0));
            }

            foreach (var timed in events)
            {
                if (noteOns.Contains(timed.Event) || noteOffs.Contains(timed.Event) || Keeps(timed, channels, start, end))
                {
                    long time = Math.Min(timed.Time, end);
                    manager.Objects.Add(new TimedEvent(timed.Event.Clone(), Math.Max(0, time - start)));
                }
            }

            long length = end - start;
            foreach (int channel in channels)
            {
                manager.Objects.Add(new TimedEvent(new PitchBendEvent((ushort)WheelCentre) { Channel = (FourBitNumber)channel }, length + 1));
            }
        }

        using var result = new MemoryStream();
        new DryWetFile(chunk) { TimeDivision = file.TimeDivision }.Write(result);
        return result.ToArray();
    }

    /// <summary>
    /// The sound of a bent note: of the first note of its tie, as a tied note has no start of its own. The note-on is the one of its key nearest to the
    /// written place, so a neighbour of the same pitch stays out, and the note-off is the next one of that key.
    /// </summary>
    private static BentSound FindSound(
        List<TimedEvent> events, HashSet<int> channels, Note bent, IReadOnlyList<PlayedMasterBar> playedBars, PlayedMasterBar played)
    {
        var first = SkipRules.FirstOfTie(bent);
        int firstBar = (int)first.Beat.Voice.Bar.Index;
        var startBar = playedBars.LastOrDefault(candidate => (int)candidate.Bar.Index == firstBar && candidate.StartTick <= played.StartTick) ?? played;
        long writtenStart = (long)(startBar.StartTick + first.Beat.PlaybackStart);
        long expected = writtenStart + (NotePerformances.Get(first)?.OffsetTicks ?? 0);
        int key = (int)first.RealValue;
        var on = events
            .Where(timed => timed.Event is NoteOnEvent start && start.Velocity > 0 && start.NoteNumber == key && channels.Contains(start.Channel))
            .Where(timed => Math.Abs(timed.Time - expected) <= StartReach)
            .MinBy(timed => Math.Abs(timed.Time - expected));
        var off = on is null ? null : events.Skip(events.IndexOf(on) + 1).FirstOrDefault(timed => EndsNote(timed.Event, (NoteOnEvent)on.Event));
        return new BentSound(writtenStart, on, off, bent.TieDestination is null);
    }

    private static bool EndsNote(MidiEvent midiEvent, NoteOnEvent start) => midiEvent switch
    {
        NoteOffEvent off => off.NoteNumber == start.NoteNumber && off.Channel == start.Channel,
        NoteOnEvent on => on.Velocity == 0 && on.NoteNumber == start.NoteNumber && on.Channel == start.Channel,
        _ => false,
    };

    /// <summary>The tempo that runs where the cut starts; null when it is the 120 a file without a tempo has.</summary>
    private static SetTempoEvent? TempoAt(List<TimedEvent> events, long start)
    {
        var tempo = events.Where(timed => timed.Event is SetTempoEvent && timed.Time <= start).OrderBy(timed => timed.Time).LastOrDefault()?.Event as SetTempoEvent;
        return tempo?.MicrosecondsPerQuarterNote == DefaultTempo ? null : tempo;
    }

    /// <summary>
    /// The settings before the cut (instrument, controllers) on the track's channels, and inside it the settings, the wheel and tempo changes.
    /// The notes are chosen one by one by the caller.
    /// </summary>
    private static bool Keeps(TimedEvent timed, HashSet<int> channels, long start, long end)
    {
        bool isInside = timed.Time >= start && timed.Time <= end;
        if (timed.Event is SetTempoEvent)
        {
            return timed.Time > start && timed.Time <= end;
        }

        if (timed.Event is not ChannelEvent channelEvent || !channels.Contains(channelEvent.Channel))
        {
            return false;
        }

        return channelEvent switch
        {
            ProgramChangeEvent or ControlChangeEvent => timed.Time < start || isInside,
            PitchBendEvent => isInside,
            _ => false,
        };
    }
}
