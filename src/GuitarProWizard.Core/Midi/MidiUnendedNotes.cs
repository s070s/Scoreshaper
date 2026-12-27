using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Core.Midi;

/// <summary>
/// The notes of one MIDI track, also those that start and never end (a damaged file, or one saved while a key was held). The library leaves
/// such a start out and joins the first start of a pitch with its end, so a pitch with more starts than ends is gone through event by event.
/// </summary>
internal static class MidiUnendedNotes
{
    /// <param name="ownEvents">The events of the track in time order.</param>
    /// <param name="heldToTheEnd">How many notes had no end and were held to the end of the track.</param>
    public static List<Note> NotesOf(TrackChunk chunk, List<TimedEvent> ownEvents, out int heldToTheEnd)
    {
        heldToTheEnd = 0;
        var unbalanced = ownEvents.Where(timed => timed.Event is NoteEvent)
            .GroupBy(timed => KeyOf((NoteEvent)timed.Event))
            .Where(events => events.Count(IsStart) * 2 > events.Count())
            .ToList();
        var notes = chunk.GetNotes().ToList();
        if (unbalanced.Count == 0)
        {
            return notes;
        }

        var unbalancedKeys = unbalanced.Select(events => events.Key).ToHashSet();
        notes.RemoveAll(note => unbalancedKeys.Contains((note.Channel, note.NoteNumber)));
        // The end mark of the track is one of its events.
        long trackEnd = ownEvents[^1].Time;
        foreach (var events in unbalanced)
        {
            heldToTheEnd += AddInOrder(notes, [.. events], trackEnd);
        }

        return [.. notes.OrderBy(note => note.Time)];
    }

    /// <summary>A start ends the note of its pitch that sounds, an end ends it too; 1 when a note still sounds after the last event.</summary>
    private static int AddInOrder(List<Note> notes, List<TimedEvent> events, long trackEnd)
    {
        TimedEvent? sounding = null;
        foreach (var timed in events)
        {
            if (sounding != null)
            {
                notes.Add(NoteFrom(sounding, timed.Time));
            }

            sounding = IsStart(timed) ? timed : null;
        }

        if (sounding == null)
        {
            return 0;
        }

        // A file cut inside a held note ends with its start; the note still needs a length.
        notes.Add(NoteFrom(sounding, Math.Max(trackEnd, sounding.Time + 1)));
        return 1;
    }

    private static Note NoteFrom(TimedEvent start, long end)
    {
        var noteOn = (NoteEvent)start.Event;
        return new Note(noteOn.NoteNumber, end - start.Time, start.Time) { Channel = noteOn.Channel, Velocity = noteOn.Velocity };
    }

    private static (FourBitNumber Channel, SevenBitNumber Pitch) KeyOf(NoteEvent noteEvent) => (noteEvent.Channel, noteEvent.NoteNumber);

    // A start with velocity 0 is another way to write an end.
    private static bool IsStart(TimedEvent timed) => timed.Event is NoteOnEvent noteOn && noteOn.Velocity > 0;
}
