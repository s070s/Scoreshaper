using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Makes playing follow a hairpin. alphaTab draws a crescendo or diminuendo but plays every note at its own velocity, so the note-on velocities in the MIDI that alphaTab
/// generated are raised (or lowered) in a straight line over the hairpin by <see cref="HairpinCommand.LoudnessChange"/>, from the first sounding note to the last. The
/// velocities stored in the song are never touched (a Guitar Pro save would round them and the reader would turn them into dynamics). A repeat swells each time its bar is
/// played. A note played in strokes gets the change on all of them. A song without hairpins is not touched.
/// </summary>
internal static class HairpinSwell
{
    private const int LowestVelocity = 1;
    private const int HighestVelocity = 127;

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift)
    {
        var claimed = new HashSet<MidiEvent>();
        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count))
        {
            var hairpins = track.Staves.SelectMany(HairpinsOf).ToList();
            if (hairpins.Count == 0)
            {
                continue;
            }

            var noteOns = midiFile.Tracks[(int)track.Index].Events.OfType<NoteOnEvent>().ToList();
            foreach (var hairpin in hairpins)
            {
                Swell(hairpin, noteOns, lookup, tickShift, claimed);
            }
        }
    }

    /// <summary>The runs of beats with the same hairpin type, per voice, each as the beats that have notes; a run needs two such beats.</summary>
    private static List<(CrescendoType Type, List<Beat> Beats)> HairpinsOf(Staff staff)
    {
        var found = new List<(CrescendoType, List<Beat>)>();
        int voiceCount = staff.Bars.Count == 0 ? 0 : staff.Bars.Max(bar => bar.Voices.Count);
        for (int voiceIndex = 0; voiceIndex < voiceCount; voiceIndex++)
        {
            var current = new List<Beat>();
            var currentType = CrescendoType.None;
            foreach (var beat in staff.Bars.Where(bar => voiceIndex < bar.Voices.Count).SelectMany(bar => bar.Voices[voiceIndex].Beats))
            {
                if (beat.Crescendo != currentType)
                {
                    AddRun(found, currentType, current);
                    current = [];
                    currentType = beat.Crescendo;
                }

                if (beat.Notes.Count > 0)
                {
                    current.Add(beat);
                }
            }

            AddRun(found, currentType, current);
        }

        return found;
    }

    private static void AddRun(List<(CrescendoType, List<Beat>)> found, CrescendoType type, List<Beat> beats)
    {
        if (type != CrescendoType.None && beats.Count >= 2)
        {
            found.Add((type, beats));
        }
    }

    private static void Swell((CrescendoType Type, List<Beat> Beats) hairpin, List<NoteOnEvent> noteOns, MidiTickLookup lookup, double tickShift, HashSet<MidiEvent> claimed)
    {
        int change = hairpin.Type == CrescendoType.Crescendo ? HairpinCommand.LoudnessChange : -HairpinCommand.LoudnessChange;
        for (int position = 0; position < hairpin.Beats.Count; position++)
        {
            double share = (double)position / (hairpin.Beats.Count - 1);
            var beat = hairpin.Beats[position];
            foreach (var note in beat.Notes)
            {
                foreach (var pass in lookup.MasterBars.Where(pass => pass.MasterBar == beat.Voice.Bar.MasterBar))
                {
                    var on = Nearest(noteOns, note, pass.Start + beat.PlaybackStart + tickShift, Math.Max(beat.PlaybackDuration, 1), claimed);
                    if (on is null)
                    {
                        continue;
                    }

                    double end = pass.Start + beat.PlaybackStart + tickShift + beat.PlaybackDuration + (NotePerformances.Get(note)?.OffsetTicks ?? 0);
                    foreach (var stroke in NoteStrokes.After(note, on, noteOns, end, claimed).Prepend(on))
                    {
                        claimed.Add(stroke);
                        stroke.NoteVelocity = Math.Clamp(stroke.NoteVelocity + Math.Round(change * share), LowestVelocity, HighestVelocity);
                    }
                }
            }
        }
    }

    /// <summary>The unclaimed note-on of the note's key closest to the expected tick, within the window (a drum note matches any key).</summary>
    private static NoteOnEvent? Nearest(List<NoteOnEvent> noteOns, Note note, double expected, double window, HashSet<MidiEvent> claimed)
    {
        double key = note.CalculateRealValue(true, true);
        return noteOns
            .Where(midiEvent => Math.Abs(midiEvent.Tick - expected) <= window && !claimed.Contains(midiEvent) && (note.IsPercussion || midiEvent.NoteKey == key))
            .OrderBy(midiEvent => Math.Abs(midiEvent.Tick - expected))
            .FirstOrDefault();
    }
}
