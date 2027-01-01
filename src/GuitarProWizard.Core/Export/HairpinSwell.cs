using System.Runtime.CompilerServices;
using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Makes playing follow a hairpin. alphaTab draws a crescendo or diminuendo but plays every note at its own velocity, so the note-on velocities in the MIDI that alphaTab
/// generated are raised (or lowered) in a straight line over the hairpin, from the loudness of the mark on its first sounding note to the loudness of the mark its last note
/// or the note after it gives when that lies in the direction of the line, else by <see cref="HairpinCommand.LoudnessChange"/>. The
/// velocities stored in the song are never touched (a Guitar Pro save would round them and the reader would turn them into dynamics). A repeat swells each time its bar is
/// played. A note played in strokes gets the change on all of them. Over one held note the expression controller changes instead. A song without
/// hairpins is not touched. A part cut out of a song remembers how far each of its beats had come in the song (<see cref="RememberShares"/>).
/// </summary>
internal static class HairpinSwell
{
    private const int LowestVelocity = 1;
    private const int HighestVelocity = 127;
    private const int FullExpression = 127;
    private const int ExpressionSteps = 32;

    /// <summary>
    /// How far a line has come (0 to 1) where a beat starts and ends. <c>Line</c> tells the beats of one line from those of another, and
    /// <c>IsHeld</c> says whether the whole line lies over one held note. <c>StartLoudness</c> and <c>EndLoudness</c> are the velocities the whole
    /// line goes from and to.
    /// </summary>
    private sealed record Share(object Line, bool IsHeld, double Start, double End, int StartLoudness, int EndLoudness);

    private static readonly ConditionalWeakTable<Beat, Share> Shares = [];

    /// <summary>
    /// Keeps the share of every beat under a hairpin beside the song. Call it on a freshly loaded song before bars or notes are taken out: the beats that
    /// move into a part keep their shares. A beat that has one already keeps it.
    /// </summary>
    public static void RememberShares(Score score)
    {
        foreach (var (type, beats) in score.Tracks.SelectMany(track => track.Staves).SelectMany(HairpinsOf))
        {
            var shares = CountShares(type, beats);
            for (int position = 0; position < beats.Count; position++)
            {
                Shares.TryAdd(beats[position], shares[position]);
            }
        }
    }

    /// <summary>A copy of a beat (a written out percent bar, a copy of a bar) takes the share of the beat it copies.</summary>
    public static void CopyShare(Beat from, Beat to)
    {
        if (Shares.TryGetValue(from, out var share))
        {
            Shares.AddOrUpdate(to, share);
        }
    }

    private static List<Share> CountShares(CrescendoType type, List<Beat> beats)
    {
        var line = new object();
        var (from, to) = LoudnessOf(type, beats);
        if (!IsOverHeldNote(beats))
        {
            return [.. beats.Select((_, position) => (double)position / (beats.Count - 1)).Select(share => new Share(line, false, share, share, from, to))];
        }

        // Over a held note the line goes by time, not by the beats.
        double lineStart = StartOf(beats[0]);
        double length = StartOf(beats[^1]) + beats[^1].PlaybackDuration - lineStart;
        return [.. beats.Select(beat => new Share(
            line, true, (StartOf(beat) - lineStart) / length, (StartOf(beat) + beat.PlaybackDuration - lineStart) / length, from, to))];
    }

    /// <summary>
    /// The velocities a line goes from and to: from the mark of its first beat, to the mark of its last beat or of the first note after it when that
    /// mark lies in the direction of the line, else two dynamic steps on.
    /// </summary>
    private static (int From, int To) LoudnessOf(CrescendoType type, List<Beat> beats)
    {
        int direction = type == CrescendoType.Crescendo ? 1 : -1;
        int from = NotePerformanceRounding.VelocityOf(beats[0].Dynamics);
        var targets = new[] { beats[^1], FirstNoteBeatAfter(beats[^1]) }.OfType<Beat>().Select(beat => NotePerformanceRounding.VelocityOf(beat.Dynamics));
        foreach (int target in targets)
        {
            if ((target - from) * direction > 0)
            {
                return (from, target);
            }
        }

        return (from, from + (HairpinCommand.LoudnessChange * direction));
    }

    private static Beat? FirstNoteBeatAfter(Beat beat)
    {
        var next = BarRules.BeatAfter(beat);
        while (next is not null && next.Notes.Count == 0)
        {
            next = BarRules.BeatAfter(next);
        }

        return next;
    }

    private static double StartOf(Beat beat) => beat.Voice.Bar.MasterBar.Start + beat.PlaybackStart;

    /// <summary>The shares remembered from the song when every beat has one; else the run of beats counts for itself, as in an edited song.</summary>
    private static List<Share> SharesOf(CrescendoType type, List<Beat> beats)
    {
        var remembered = new List<Share>();
        foreach (var beat in beats)
        {
            if (!Shares.TryGetValue(beat, out var share))
            {
                return CountShares(type, beats);
            }

            remembered.Add(share);
        }

        return remembered;
    }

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
                var shares = SharesOf(hairpin.Type, hairpin.Beats);
                // A held note is struck once, so no velocity can change it.
                if (shares[0].IsHeld)
                {
                    SwellHeldLines(hairpin, shares, track, midiTrack, passes, tickShift);
                    continue;
                }

                Swell(hairpin.Beats, shares, index, passes, tickShift, claimed);
            }
        }
    }

    /// <summary>Two lines that only touch because the bars between them were left out stay two lines.</summary>
    private static void SwellHeldLines(
        (CrescendoType Type, List<Beat> Beats) hairpin, List<Share> shares, Track track, MidiTrack midiTrack, PlayedPasses passes, double tickShift)
    {
        int first = 0;
        for (int next = 1; next <= shares.Count; next++)
        {
            if (next < shares.Count && shares[next].Line == shares[first].Line)
            {
                continue;
            }

            var beats = hairpin.Beats.GetRange(first, next - first);
            SwellHeldNote((hairpin.Type, beats), shares[first].Start, shares[next - 1].End, track, midiTrack, passes, tickShift);
            first = next;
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
        // One beat of a longer line, left alone in a part, is played too.
        bool isLine = beats.Count >= 2 || (beats.Count == 1 && Shares.TryGetValue(beats[0], out _));
        if (type != CrescendoType.None && isLine)
        {
            found.Add((type, beats));
        }
    }

    private static bool IsOverHeldNote(List<Beat> beats) => beats.Skip(1).All(beat => !beat.Notes.Any(NoteEvents.HasOwnStart));

    /// <summary>
    /// The expression controller rises or falls in small steps from the start of the first beat to the end of the last one, and is full again there.
    /// It changes every note of the track, so nothing is done while another voice sounds.
    /// </summary>
    private static void SwellHeldNote(
        (CrescendoType Type, List<Beat> Beats) hairpin, double startShare, double endShare, Track track, MidiTrack midiTrack, PlayedPasses passes, double tickShift)
    {
        if (hairpin.Beats.Any(IsAnotherVoiceHeard))
        {
            return;
        }

        var first = hairpin.Beats[0];
        var last = hairpin.Beats[^1];
        double length = last.Voice.Bar.MasterBar.Start + last.PlaybackStart + last.PlaybackDuration - (first.Voice.Bar.MasterBar.Start + first.PlaybackStart);
        double ValueAt(double share) =>
            FullExpression - (HairpinCommand.LoudnessChange * (hairpin.Type == CrescendoType.Crescendo ? 1 - share : share));
        var (from, to) = (ValueAt(startShare), ValueAt(endShare));
        var channels = new[] { track.PlaybackInfo.PrimaryChannel, track.PlaybackInfo.SecondaryChannel }.Distinct().ToList();
        foreach (var pass in passes.Of(first.Voice.Bar))
        {
            double start = pass.Start + first.PlaybackStart + tickShift;
            for (int step = 0; step <= ExpressionSteps; step++)
            {
                double value = step == ExpressionSteps ? FullExpression : from + Math.Round((to - from) * step / ExpressionSteps);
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

    private static void Swell(
        List<Beat> beats, List<Share> shares, NotePerformanceMidi.TrackIndex index, PlayedPasses passes, double tickShift, HashSet<MidiEvent> claimed)
    {
        for (int position = 0; position < beats.Count; position++)
        {
            var share = shares[position];
            var beat = beats[position];
            double wanted = share.StartLoudness + ((share.EndLoudness - share.StartLoudness) * share.Start);
            foreach (var note in beat.Notes.Where(NoteEvents.HasOwnStart))
            {
                // The mark of the note's own beat is in its velocity already; an exact velocity does not hear its mark.
                bool isExact = NotePerformances.Get(note)?.Velocity is not null;
                double change = wanted - (isExact ? share.StartLoudness : NotePerformanceRounding.VelocityOf(note.Dynamics));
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
                        stroke.NoteVelocity = Math.Clamp(stroke.NoteVelocity + Math.Round(change), LowestVelocity, HighestVelocity);
                    }
                }
            }
        }
    }
}
