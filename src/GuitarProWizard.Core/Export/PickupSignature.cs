using AlphaTab.Midi;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Writes a pickup bar into the MIDI as a short bar of its own: alphaTab gives the bar only the length of its notes but the song's time signature, so
/// nothing in the file says where the full bars begin. The pickup gets a time signature of its own length (1/4, 3/8) each time it is played, and the next
/// bar gets its own one again. A song without a pickup is not touched.
/// </summary>
internal static class PickupSignature
{
    private const int WholeNoteTicks = 3840;
    private const int ShortestNoteValue = 64;

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, AlphaSynthMidiFileHandler handler)
    {
        if (score.MasterBars.Count == 0 || !TryShortSignature(score.MasterBars[0], out int numerator, out int denominator))
        {
            return;
        }

        var passes = lookup.MasterBars.ToList();
        for (int index = 0; index < passes.Count; index++)
        {
            if (passes[index].MasterBar != score.MasterBars[0])
            {
                continue;
            }

            Write(midiFile, handler, passes[index].Start, numerator, denominator);
            if (index + 1 < passes.Count)
            {
                var next = passes[index + 1];
                Write(midiFile, handler, next.Start, next.MasterBar.TimeSignatureNumerator, next.MasterBar.TimeSignatureDenominator);
            }
        }
    }

    /// <summary>The pickup's length in the largest note value that fits it exactly; false for a full bar, or a length no note value fits.</summary>
    private static bool TryShortSignature(MasterBar bar, out int numerator, out int denominator)
    {
        numerator = 0;
        denominator = 1;
        int length = (int)bar.CalculateDuration();
        if (!bar.IsAnacrusis || length <= 0 || length >= bar.CalculateDuration(respectAnacrusis: false))
        {
            return false;
        }

        while (denominator < ShortestNoteValue && length % (WholeNoteTicks / denominator) != 0)
        {
            denominator *= 2;
        }

        numerator = length / (WholeNoteTicks / denominator);
        return length % (WholeNoteTicks / denominator) == 0;
    }

    /// <summary>Puts the time signature at the start of a played bar, in place of one that is there.</summary>
    private static void Write(MidiFile midiFile, AlphaSynthMidiFileHandler handler, double start, double numerator, double denominator)
    {
        // The handler moves every event by its shift (grace notes before the first beat), so the old one is looked for there.
        double tick = start + handler.TickShift;
        foreach (var track in midiFile.Tracks)
        {
            foreach (var old in track.Events.OfType<TimeSignatureEvent>().Where(signature => signature.Tick == tick).ToList())
            {
                track.Events.Remove(old);
            }
        }

        handler.AddTimeSignature(start, numerator, denominator);
    }
}
