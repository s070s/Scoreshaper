using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using DryWetFile = Melanchall.DryWetMidi.Core.MidiFile;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The short MIDI that plays one bent note once, with its bend as pitch-wheel events, for hearing a bend as it is applied. It is cut out of the MIDI the song's own
/// export makes (<see cref="MidiWriter"/>, which turns a Guitar Pro bend or an exact pitch curve into pitch-wheel events), so the preview and the saved MIDI always agree: the
/// instrument and controller settings before the beat, then the notes of the beat and the wheel events over it, then the wheel back at the centre so the next sound is not bent.
/// </summary>
public static class BendPreview
{
    private const int WheelCentre = 8192;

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

        double start = played.StartTick + beat.PlaybackStart;
        double end = start + beat.PlaybackDuration;
        var track = beat.Voice.Bar.Staff.Track;
        var channels = new HashSet<int> { (int)track.PlaybackInfo.PrimaryChannel, (int)track.PlaybackInfo.SecondaryChannel };
        var keys = bentNotes.Select(note => (int)note.RealValue).ToHashSet();

        using var stream = new MemoryStream(bytes);
        var file = DryWetFile.Read(stream);
        var chunk = new TrackChunk();
        using (var manager = chunk.ManageTimedEvents())
        {
            foreach (var timed in file.GetTrackChunks().SelectMany(trackChunk => trackChunk.GetTimedEvents()))
            {
                if (Keeps(timed, channels, keys, start, end))
                {
                    manager.Objects.Add(new TimedEvent(timed.Event.Clone(), Math.Max(0, timed.Time - (long)start)));
                }
            }

            long length = (long)(end - start);
            foreach (int channel in channels)
            {
                manager.Objects.Add(new TimedEvent(new PitchBendEvent((ushort)WheelCentre) { Channel = (FourBitNumber)channel }, length + 1));
            }
        }

        using var result = new MemoryStream();
        new DryWetFile(chunk) { TimeDivision = file.TimeDivision }.Write(result);
        return result.ToArray();
    }

    /// <summary>The settings before the beat (instrument, controllers) on the track's channels, and inside the beat the wheel and the beat's own notes.</summary>
    private static bool Keeps(TimedEvent timed, HashSet<int> channels, HashSet<int> keys, double start, double end)
    {
        if (timed.Event is not ChannelEvent channelEvent || !channels.Contains(channelEvent.Channel))
        {
            return false;
        }

        bool isBefore = timed.Time < start;
        bool isInside = timed.Time >= start && timed.Time <= end;
        return channelEvent switch
        {
            ProgramChangeEvent or ControlChangeEvent => isBefore || isInside,
            PitchBendEvent => isInside,
            NoteOnEvent on => isInside && timed.Time < end && keys.Contains(on.NoteNumber),
            NoteOffEvent off => isInside && keys.Contains(off.NoteNumber),
            _ => false,
        };
    }
}
