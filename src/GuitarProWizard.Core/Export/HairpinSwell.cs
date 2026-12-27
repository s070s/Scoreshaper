using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Makes playing follow a hairpin. alphaTab draws a crescendo or diminuendo but plays every note at its own velocity, so the note-on velocities in the MIDI that alphaTab
/// generated are raised (or lowered) in a straight line over the hairpin by <see cref="HairpinCommand.LoudnessChange"/>, from the first sounding note to the last. The
/// velocities stored in the song are never touched (a Guitar Pro save would round them and the reader would turn them into dynamics). A repeat swells each time its bar is
/// played. A note played in strokes gets the change on all of them. Over one held note the expression controller changes instead. A song without
/// hairpins is not touched.
/// </summary>
internal static class HairpinSwell
{
    private const int LowestVelocity = 1;
    private const int HighestVelocity = 127;
    private const int FullExpression = 127;
    private const int ExpressionSteps = 32;

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift)
    {
        var claimed = new HashSet<MidiEvent>();
        var passes = new PlayedPasses(lookup);
        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count))
        {
            var hairpins = track.Staves.SelectMany(HairpinsOf).ToList();
            if (hairpins.Count == 0)
            {
                continue;
            }

            var midiTrack = midiFile.Tracks[(int)track.Index];
            var index = new NotePerformanceMidi.TrackIndex(midiTrack);
            foreach (var hairpin in hairpins)
            {
                // A held note is struck once, so no velocity can change it.
                if (IsOverHeldNote(hairpin.Beats))
                {
                    SwellHeldNote(hairpin, track, midiTrack, passes, tickShift);
                    continue;
                }

                Swell(hairpin, index, passes, tickShift, claimed);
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

    private static bool IsOverHeldNote(List<Beat> beats) => beats.Skip(1).All(beat => !beat.Notes.Any(NoteEvents.HasOwnStart));

    /// <summary>
    /// The expression controller rises or falls in small steps from the start of the first beat to the end of the last one, and is full again there.
    /// It changes every note of the track, so nothing is done while another voice sounds.
    /// </summary>
    private static void SwellHeldNote((CrescendoType Type, List<Beat> Beats) hairpin, Track track, MidiTrack midiTrack, PlayedPasses passes, double tickShift)
    {
        if (hairpin.Beats.Any(IsAnotherVoiceHeard))
        {
            return;
        }

        var first = hairpin.Beats[0];
        var last = hairpin.Beats[^1];
        double length = last.Voice.Bar.MasterBar.Start + last.PlaybackStart + last.PlaybackDuration - (first.Voice.Bar.MasterBar.Start + first.PlaybackStart);
        int softer = FullExpression - HairpinCommand.LoudnessChange;
        var (from, to) = hairpin.Type == CrescendoType.Crescendo ? (softer, FullExpression) : (FullExpression, softer);
        var channels = new[] { track.PlaybackInfo.PrimaryChannel, track.PlaybackInfo.SecondaryChannel }.Distinct().ToList();
        foreach (var pass in passes.Of(first.Voice.Bar))
        {
            double start = pass.Start + first.PlaybackStart + tickShift;
            for (int step = 0; step <= ExpressionSteps; step++)
            {
                double value = step == ExpressionSteps ? FullExpression : from + Math.Round((double)(to - from) * step / ExpressionSteps);
                double tick = start + Math.Round(length * step / ExpressionSteps);
                foreach (double channel in channels)
                {
                    TrackEvents.AddBeforeNotes(midiTrack, new ControlChangeEvent(track.Index, tick, channel, ControllerType.ExpressionControllerCoarse, value));
                }
            }
        }
    }

    /// <summary>True when another voice of the track, on any of its staves, has a note while this beat sounds.</summary>
    private static bool IsAnotherVoiceHeard(Beat beat) => beat.Voice.Bar.Staff.Track.Staves
        .SelectMany(staff => staff.Bars[(int)beat.Voice.Bar.Index].Voices)
        .Where(voice => voice != beat.Voice)
        .SelectMany(voice => voice.Beats)
        .Any(other => other.Notes.Count > 0 && other.PlaybackStart < beat.PlaybackStart + beat.PlaybackDuration
            && beat.PlaybackStart < other.PlaybackStart + other.PlaybackDuration);

    private static void Swell((CrescendoType Type, List<Beat> Beats) hairpin, NotePerformanceMidi.TrackIndex index, PlayedPasses passes, double tickShift, HashSet<MidiEvent> claimed)
    {
        int change = hairpin.Type == CrescendoType.Crescendo ? HairpinCommand.LoudnessChange : -HairpinCommand.LoudnessChange;
        for (int position = 0; position < hairpin.Beats.Count; position++)
        {
            double share = (double)position / (hairpin.Beats.Count - 1);
            var beat = hairpin.Beats[position];
            foreach (var note in beat.Notes.Where(NoteEvents.HasOwnStart))
            {
                foreach (var pass in passes.Of(beat.Voice.Bar))
                {
                    var sameKey = index.OnByKey.GetValueOrDefault(NotePerformanceMidi.KeyOf(note)) ?? [];
                    double start = pass.Start + OpeningGraces.HeardStart(beat, pass.Start) + tickShift;
                    var on = NotePerformanceMidi.Nearest(sameKey, start, Math.Max(beat.PlaybackDuration, 1), claimed);
                    if (on is null)
                    {
                        continue;
                    }

                    double end = pass.Start + beat.PlaybackStart + tickShift + beat.PlaybackDuration + (NotePerformances.Get(note)?.OffsetTicks ?? 0);
                    foreach (var stroke in NoteStrokes.After(note, on, index.AllOn, end, claimed).Prepend(on))
                    {
                        claimed.Add(stroke);
                        stroke.NoteVelocity = Math.Clamp(stroke.NoteVelocity + Math.Round(change * share), LowestVelocity, HighestVelocity);
                    }
                }
            }
        }
    }
}
