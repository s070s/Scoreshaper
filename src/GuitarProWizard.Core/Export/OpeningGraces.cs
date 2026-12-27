using AlphaTab.Midi;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Grace notes at the very start of the song have no time before them: alphaTab puts them before tick 0. They get their times from 0 on, and the first
/// note of their voice starts after them (together they take at most half of it), so the music stays on the grid. Any other event before 0 (alphaTab
/// writes one for a whammy bar that begins above the pitch) is set to 0. A song with neither is not touched.
/// </summary>
internal static class OpeningGraces
{
    /// <summary>The grace beats before a voice's first note of the song, their written length, and the length they are played in.</summary>
    private sealed record Opening(List<Beat> Graces, Beat FirstBeat, double Written, double Heard)
    {
        /// <summary>The new place of an event: the grace notes' time runs from 0, and nothing of the first note comes before its end.</summary>
        public double PlaceOf(double tick) => tick < 0 ? Math.Max(0, (tick + Written) * Heard / Written) : Math.Max(tick, Heard);
    }

    /// <summary>Where the beat is heard, in ticks from the start of its bar, for the pass of the bar that starts at <paramref name="passStart"/>.</summary>
    public static double HeardStart(Beat beat, double passStart) => OpenedStart(beat, passStart) + GraceSwing.ShiftOf(beat);

    private static double OpenedStart(Beat beat, double passStart)
    {
        if (passStart > 0 || beat.Voice.Bar.Index != 0 || OpeningOf(beat.Voice) is not { } opening)
        {
            return beat.PlaybackStart;
        }

        bool isMoved = beat.PlaybackStart < 0 || beat == opening.FirstBeat;
        return isMoved ? opening.PlaceOf(beat.PlaybackStart) : beat.PlaybackStart;
    }

    public static void Apply(Score score, MidiFile midiFile, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        for (int trackIndex = 0; trackIndex < midiFile.Tracks.Count; trackIndex++)
        {
            var midiTrack = midiFile.Tracks[trackIndex];
            var moved = new HashSet<MidiEvent>();
            foreach (var opening in OpeningsOf(score, trackIndex))
            {
                Move(opening, midiTrack, pairs, moved);
            }

            foreach (var early in midiTrack.Events.Where(midiEvent => midiEvent.Tick < 0))
            {
                early.Tick = 0;
                moved.Add(early);
            }

            if (moved.Count > 0)
            {
                // The moved events go last, so at the start they stand behind the track's settings.
                var stayed = midiTrack.Events.Where(midiEvent => !moved.Contains(midiEvent));
                NotePerformanceMidi.Rewrite(midiTrack, stayed.Concat(midiTrack.Events.Where(moved.Contains)));
            }
        }
    }

    private static List<Opening> OpeningsOf(Score score, int trackIndex)
    {
        if (trackIndex >= score.Tracks.Count)
        {
            return [];
        }

        var firstBars = score.Tracks[trackIndex].Staves.Where(staff => staff.Bars.Count > 0).Select(staff => staff.Bars[0]);
        return [.. firstBars.SelectMany(bar => bar.Voices).Select(OpeningOf).OfType<Opening>()];
    }

    private static Opening? OpeningOf(Voice voice)
    {
        var graces = voice.Beats.TakeWhile(beat => beat.PlaybackStart < 0).ToList();
        if (graces.Count == 0 || graces.Count == voice.Beats.Count)
        {
            return null;
        }

        var first = voice.Beats[graces.Count];
        double written = -graces[0].PlaybackStart;
        return new Opening(graces, first, written, Math.Min(written, Math.Floor(first.PlaybackDuration / 2)));
    }

    /// <summary>Moves the events of the grace notes, of the first note after them and of their pitch wheel to their places.</summary>
    private static void Move(Opening opening, MidiTrack midiTrack, Dictionary<NoteOnEvent, NoteOffEvent> pairs, HashSet<MidiEvent> moved)
    {
        var index = new NotePerformanceMidi.TrackIndex(midiTrack);
        var claimed = new HashSet<MidiEvent>();
        var found = new List<NoteOnEvent>();
        foreach (var beat in opening.Graces.Append(opening.FirstBeat))
        {
            foreach (var note in beat.Notes.Where(NoteEvents.HasOwnStart))
            {
                var candidates = index.OnByKey.GetValueOrDefault(NotePerformanceMidi.KeyOf(note)) ?? [];
                var on = NotePerformanceMidi.Nearest(candidates, beat.PlaybackStart, Math.Max(beat.PlaybackDuration / 2, 1), claimed);
                if (on is not null)
                {
                    claimed.Add(on);
                    found.Add(on);
                }
            }
        }

        var events = new List<MidiEvent>(found);
        events.AddRange(found.Where(pairs.ContainsKey).Select(on => (MidiEvent)pairs[on]));
        var channels = found.Select(on => on.Channel).ToHashSet();
        events.AddRange(channels.SelectMany(channel => index.WheelByChannel.GetValueOrDefault(channel) ?? []).Where(wheel => wheel.Tick < opening.Heard));
        foreach (var midiEvent in events.Where(moved.Add))
        {
            midiEvent.Tick = opening.PlaceOf(midiEvent.Tick);
        }

        // A first note that is over before its new start still sounds for a moment.
        foreach (var on in found.Where(pairs.ContainsKey))
        {
            pairs[on].Tick = Math.Max(pairs[on].Tick, on.Tick + 1);
        }
    }
}
