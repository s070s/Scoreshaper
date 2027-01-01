using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Core.Midi;

/// <summary>
/// Where a part ends, one rule for joining parts, for the notes strip and for practising: the shortest end mark of the tracks that have notes, cut down
/// to whole bars, and never before the end of the bar in which the last note starts. The tempo track does not count (its mark stands at its last
/// tempo or time signature), and a note that rings on adds no bar.
/// </summary>
public static class PartEnd
{
    private const int DefaultNumerator = 4;
    private const int DefaultDenominator = 4;
    private const int QuartersPerWhole = 4;

    /// <summary>0 without a track with notes, or when the file was read without its end marks.</summary>
    internal static long ShortestMarkOfNoteTracks(MidiFile file) => file.GetTrackChunks()
        .Where(chunk => chunk.Events.OfType<NoteOnEvent>().Any())
        .Select(chunk => chunk.GetTimedEvents().Where(timed => timed.Event is EndOfTrackEvent).Select(timed => timed.Time).DefaultIfEmpty(0).Max())
        .DefaultIfEmpty(0)
        .Min();

    /// <summary>The end of the part from its end marks; null when they say nothing usable (the part then ends with its last note).</summary>
    public static long? Of(MidiSong song)
    {
        var starts = song.Parts.SelectMany(part => part.Notes).Select(note => note.StartTick).ToList();
        return starts.Count == 0 ? null : OfMark(song.NoteTracksEndTick, starts.Max(), song.TimeSignatures, song.TicksPerQuarter);
    }

    /// <summary>The whole bars up to <paramref name="endMark"/>; null when they stop before the bar of the last note is over.</summary>
    public static long? OfMark(long endMark, long lastNoteStart, IReadOnlyList<MidiTimeSignature> signatures, long ticksPerQuarter)
    {
        long end = BarStartOf(endMark, signatures, ticksPerQuarter);
        return end >= BarEndOf(lastNoteStart, signatures, ticksPerQuarter) ? end : null;
    }

    /// <summary>The tick where the bar that holds <paramref name="tick"/> starts; the bars are counted from the last time signature before it.</summary>
    public static long BarStartOf(long tick, IReadOnlyList<MidiTimeSignature> signatures, long ticksPerQuarter)
    {
        long barsStart = signatures.LastOrDefault(signature => signature.Tick <= tick)?.Tick ?? 0;
        long barTicks = BarTicks(tick, signatures, ticksPerQuarter);
        return barsStart + ((tick - barsStart) / barTicks * barTicks);
    }

    public static long BarEndOf(long tick, IReadOnlyList<MidiTimeSignature> signatures, long ticksPerQuarter) =>
        BarStartOf(tick, signatures, ticksPerQuarter) + BarTicks(tick, signatures, ticksPerQuarter);

    /// <summary>The length of the bar that holds the given time.</summary>
    public static long BarTicks(long tick, IReadOnlyList<MidiTimeSignature> signatures, long ticksPerQuarter)
    {
        var signature = signatures.LastOrDefault(candidate => candidate.Tick <= tick);
        int numerator = signature?.Numerator ?? DefaultNumerator;
        int denominator = signature?.Denominator ?? DefaultDenominator;
        return Math.Max(1, ticksPerQuarter * QuartersPerWhole * numerator / denominator);
    }
}
