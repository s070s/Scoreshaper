using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab swings a pair of notes only when both last their whole written length. A grace note takes its time from one of them, so that pair stayed
/// straight. This finds such pairs by their written lengths and moves the second note, and the grace notes before it, to the swung place.
/// </summary>
internal static class GraceSwing
{
    /// <summary>A pair that alphaTab left straight: its first note, the grace notes and the second note that move, and by how many ticks.</summary>
    private sealed record Pair(Beat First, List<Beat> Moved, double Shift);

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        if (score.MasterBars.All(masterBar => masterBar.TripletFeel == TripletFeel.NoTripletFeel))
        {
            return;
        }

        var passes = new PlayedPasses(lookup);
        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count))
        {
            var straight = StraightPairs(track);
            if (straight.Count == 0)
            {
                continue;
            }

            var midiTrack = midiFile.Tracks[(int)track.Index];
            var index = new NotePerformanceMidi.TrackIndex(midiTrack);
            var claimed = new HashSet<MidiEvent>();
            // Kept until all are found: the search needs the events in their old order.
            var newTicks = new Dictionary<MidiEvent, double>();
            foreach (var pair in straight)
            {
                foreach (var pass in passes.Of(pair.First.Voice.Bar))
                {
                    double barStart = pass.Start + tickShift;
                    // The first note of the song stands after its grace notes by now.
                    double firstStart = barStart + OpeningGraces.HeardStart(pair.First, pass.Start);
                    EndFirstNotes(pair, barStart, firstStart, index, claimed, pairs, newTicks);
                    MoveLaterNotes(pair, barStart, index, claimed, pairs, newTicks);
                }
            }

            foreach (var (midiEvent, tick) in newTicks)
            {
                midiEvent.Tick = tick;
            }

            NotePerformanceMidi.Rewrite(midiTrack, midiTrack.Events.ToList());
        }
    }

    /// <summary>By how many ticks the swing here moves the start of the beat: 0 for one it leaves where it is.</summary>
    public static double ShiftOf(Beat beat)
    {
        if (beat.Voice.Bar.MasterBar.TripletFeel == TripletFeel.NoTripletFeel)
        {
            return 0;
        }

        return PairsOfVoice(beat.Voice).FirstOrDefault(pair => pair.Moved.Contains(beat))?.Shift ?? 0;
    }

    /// <summary>
    /// By how many ticks alphaTab's own swing (a pair of whole notes) moves the start and the end of the beat: the second note starts later, the first
    /// one ends later. For what reads the written beats; the MIDI file has these moves already.
    /// </summary>
    public static (double Start, double End) WholePairShift(Beat beat)
    {
        if (beat.Voice.Bar.MasterBar.TripletFeel == TripletFeel.NoTripletFeel)
        {
            return (0, 0);
        }

        var pairs = WrittenPairsOfVoice(beat.Voice).Where(IsWhole).ToList();
        double start = pairs.FirstOrDefault(pair => pair.Moved.Contains(beat))?.Shift ?? 0;
        double end = pairs.FirstOrDefault(pair => pair.First == beat)?.Shift ?? 0;
        return (start, end);
    }

    /// <summary>
    /// The length from the moved start of the beat to its end: a moved note ends where it did, a grace note moves whole, and the first note of a
    /// swung pair ends later, by as much as the second one moves.
    /// </summary>
    public static double HeardLength(Beat beat)
    {
        if (beat.Voice.Bar.MasterBar.TripletFeel == TripletFeel.NoTripletFeel)
        {
            return beat.PlaybackDuration;
        }

        var pairs = PairsOfVoice(beat.Voice);
        double laterEnd = pairs.FirstOrDefault(pair => pair.First == beat)?.Shift ?? 0;
        double laterStart = beat.GraceType == GraceType.None ? pairs.FirstOrDefault(pair => pair.Moved.Contains(beat))?.Shift ?? 0 : 0;
        return beat.PlaybackDuration + laterEnd - laterStart;
    }

    private static List<Pair> StraightPairs(Track track)
    {
        var voices = track.Staves.SelectMany(staff => staff.Bars)
            .Where(bar => bar.MasterBar.TripletFeel != TripletFeel.NoTripletFeel)
            .SelectMany(bar => bar.Voices);
        return [.. voices.SelectMany(PairsOfVoice)];
    }

    /// <summary>The pairs alphaTab leaves straight, which are swung here.</summary>
    private static List<Pair> PairsOfVoice(Voice voice) => [.. WrittenPairsOfVoice(voice).Where(pair => !IsWhole(pair))];

    /// <summary>Both notes last their whole written length, so alphaTab swings the pair by itself.</summary>
    private static bool IsWhole(Pair pair)
    {
        int noteTicks = SoundedTiming.NoteTicksOf(pair.First.Voice.Bar.MasterBar.TripletFeel);
        return pair.First.PlaybackDuration == noteTicks && pair.Moved[^1].PlaybackDuration == noteTicks;
    }

    private static List<Pair> WrittenPairsOfVoice(Voice voice)
    {
        var feel = voice.Bar.MasterBar.TripletFeel;
        int noteTicks = SoundedTiming.NoteTicksOf(feel);
        double shift = SoundedTiming.FirstNoteTicks(feel, noteTicks * 2) - noteTicks;
        var mainBeats = voice.Beats.Where(beat => beat.GraceType == GraceType.None && !beat.IsEmpty).ToList();
        var found = new List<Pair>();
        for (int position = 0; position + 1 < mainBeats.Count; position++)
        {
            var first = mainBeats[position];
            var second = mainBeats[position + 1];
            if (IsWrittenPair(first, second, noteTicks))
            {
                var moved = voice.Beats.Skip((int)first.Index + 1).Take((int)second.Index - (int)first.Index).ToList();
                found.Add(new Pair(first, moved, shift));
            }
        }

        return found;
    }

    private static bool IsWrittenPair(Beat first, Beat second, int noteTicks) =>
        first.DisplayDuration == noteTicks && second.DisplayDuration == noteTicks
        && first.DisplayStart % (noteTicks * 2) == 0 && second.DisplayStart == first.DisplayStart + noteTicks;

    /// <summary>The first note of the pair ends where it did, moved by the swing.</summary>
    private static void EndFirstNotes(Pair pair, double barStart, double firstStart, NotePerformanceMidi.TrackIndex index, HashSet<MidiEvent> claimed,
        Dictionary<NoteOnEvent, NoteOffEvent> pairs, Dictionary<MidiEvent, double> newTicks)
    {
        double oldEnd = barStart + pair.First.PlaybackStart + pair.First.PlaybackDuration;
        foreach (var on in NoteOnsOf(pair.First, firstStart, index, claimed))
        {
            // A note that is held on ends later and stays as it is.
            if (pairs.TryGetValue(on, out var off) && Math.Abs(off.Tick - oldEnd) <= 1)
            {
                newTicks[off] = Math.Max(on.Tick + 1, off.Tick + pair.Shift);
            }
        }
    }

    /// <summary>The second note starts later and still ends where it did; a grace note moves whole.</summary>
    private static void MoveLaterNotes(Pair pair, double barStart, NotePerformanceMidi.TrackIndex index, HashSet<MidiEvent> claimed,
        Dictionary<NoteOnEvent, NoteOffEvent> pairs, Dictionary<MidiEvent, double> newTicks)
    {
        foreach (var beat in pair.Moved)
        {
            foreach (var on in NoteOnsOf(beat, barStart + beat.PlaybackStart, index, claimed))
            {
                double start = on.Tick + pair.Shift;
                newTicks[on] = start;
                if (!pairs.TryGetValue(on, out var off))
                {
                    continue;
                }

                double end = beat.GraceType == GraceType.None ? off.Tick : off.Tick + pair.Shift;
                newTicks[off] = Math.Max(start + 1, end);
                MoveWheel(on, off.Tick, start, newTicks[off], index, newTicks);
            }
        }
    }

    /// <summary>The bend of a moved note goes with it, fitted into its new time.</summary>
    private static void MoveWheel(NoteOnEvent on, double oldEnd, double start, double end, NotePerformanceMidi.TrackIndex index,
        Dictionary<MidiEvent, double> newTicks)
    {
        var wheel = index.WheelByChannel.GetValueOrDefault(on.Channel) ?? [];
        foreach (var bend in wheel.Where(bend => bend.Tick >= on.Tick && bend.Tick < oldEnd))
        {
            newTicks[bend] = start + ((bend.Tick - on.Tick) * (end - start) / (oldEnd - on.Tick));
        }
    }

    private static List<NoteOnEvent> NoteOnsOf(Beat beat, double expected, NotePerformanceMidi.TrackIndex index, HashSet<MidiEvent> claimed)
    {
        var found = new List<NoteOnEvent>();
        foreach (var note in beat.Notes.Where(NoteEvents.HasOwnStart))
        {
            var candidates = index.OnByKey.GetValueOrDefault(NotePerformanceMidi.KeyOf(note)) ?? [];
            var on = NotePerformanceMidi.Nearest(candidates, expected, Math.Max(beat.PlaybackDuration / 2, 1), claimed);
            if (on is not null)
            {
                claimed.Add(on);
                found.Add(on);
            }
        }

        return found;
    }
}
