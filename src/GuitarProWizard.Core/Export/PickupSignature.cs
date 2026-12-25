using AlphaTab.Midi;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Puts the right time signature at each played bar. A pickup bar is written into the MIDI as a short bar of its own: alphaTab gives the bar only the
/// length of its notes but the song's time signature, so nothing in the file says where the full bars begin. The pickup gets a time signature of its own
/// length (1/4, 3/8) each time it is played, and the next bar gets its own one again. A signature that alphaTab leaves out after a skipped ending is
/// added. A song without a pickup where nothing is missing is not touched.
/// </summary>
internal static class PickupSignature
{
    private const int WholeNoteTicks = 3840;
    private const int ShortestNoteValue = 64;

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, AlphaSynthMidiFileHandler handler)
    {
        if (score.MasterBars.Count == 0)
        {
            return;
        }

        bool hasPickup = TryShortSignature(score.MasterBars[0], out int shortNumerator, out int shortDenominator);
        var written = WrittenSignatures(midiFile);
        bool isAfterPickup = false;
        // alphaTab writes a time signature where a bar differs from the bar it looked at last, also when that one was left out (a skipped ending). The next
        // bar it plays can then have none, although the one played before it had another. So each played bar is compared with what is in force in the file.
        foreach (var pass in lookup.MasterBars)
        {
            bool isPickup = hasPickup && pass.MasterBar == score.MasterBars[0];
            var signature = isPickup
                ? (shortNumerator, shortDenominator)
                : ((int)pass.MasterBar.TimeSignatureNumerator, (int)pass.MasterBar.TimeSignatureDenominator);
            double tick = pass.Start + handler.TickShift;
            if (isPickup || isAfterPickup || InForce(written, tick) != signature)
            {
                Write(midiFile, handler, pass.Start, signature.Item1, signature.Item2);
                written[tick] = signature;
            }

            isAfterPickup = isPickup;
        }
    }

    private static SortedList<double, (int, int)> WrittenSignatures(MidiFile midiFile)
    {
        var written = new SortedList<double, (int, int)>();
        foreach (var signature in midiFile.Tracks.SelectMany(track => track.Events).OfType<TimeSignatureEvent>())
        {
            written[signature.Tick] = ((int)signature.Numerator, 1 << (int)signature.DenominatorIndex);
        }

        return written;
    }

    private static (int, int)? InForce(SortedList<double, (int, int)> written, double tick)
    {
        var before = written.LastOrDefault(signature => signature.Key <= tick);
        return before.Value.Item1 > 0 ? before.Value : null;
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
        // The handler adds its shift to what it writes, so the old one is looked for there.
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
