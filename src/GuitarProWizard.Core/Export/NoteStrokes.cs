using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Tremolo picking and trills in the MIDI: alphaTab writes one such note as many short notes (strokes). This finds the strokes of a note, so a step that changes the
/// note changes all of them, and it keeps the strokes of tied notes inside their own written beat.
/// </summary>
internal static class NoteStrokes
{
    private const double TicksPerWholeNote = 3840;

    // alphaTab's own rule: no stroke starts in the last few ticks of a note.
    private const double ShortestRest = 10;

    // alphaTab's own sounding times of a muted note.
    private const double DeadMilliseconds = 30;
    private const double PalmMuteMilliseconds = 80;
    private const double MillisecondsPerMinute = 60000;
    private const double TicksPerQuarter = TicksPerWholeNote / 4;

    private sealed class Sound(double start, double end, double key, double velocity)
    {
        public double Start { get; } = start;

        public double End { get; set; } = end;

        public double Key { get; } = key;

        public double Velocity { get; } = velocity;
    }

    public static bool IsPlayedInStrokes(Note note) =>
        !note.Beat.HasRasgueado && note.Ornament == NoteOrnament.None && (HasTrill(note) || note.Beat.IsTremolo);

    private static bool HasTrill(Note note) => note.IsTrill && !note.Beat.Voice.Bar.Staff.IsPercussion;

    /// <summary>
    /// The strokes of the note after its first one: the note-ons of its keys on the same channel from the first one up to <paramref name="end"/>, in time order;
    /// none for a note that is one MIDI note. <paramref name="noteOns"/> are the track's note-ons in time order.
    /// </summary>
    public static List<NoteOnEvent> After(Note note, NoteOnEvent first, List<NoteOnEvent> noteOns, double end, HashSet<MidiEvent> claimed)
    {
        var strokes = new List<NoteOnEvent>();
        if (!IsPlayedInStrokes(note))
        {
            return strokes;
        }

        for (int position = NotePerformanceMidi.FirstAtOrAfter(noteOns, first.Tick); position < noteOns.Count && noteOns[position].Tick < end; position++)
        {
            var on = noteOns[position];
            bool isOwnKey = on.NoteKey == first.NoteKey || (HasTrill(note) && on.NoteKey == note.TrillValue);
            if (on != first && on.Channel == first.Channel && isOwnKey && !claimed.Contains(on))
            {
                strokes.Add(on);
            }
        }

        return strokes;
    }

    /// <summary>
    /// alphaTab runs the strokes of a note to the end of its whole tie and writes them again for each tied note that has the sign itself. Here each part with the sign
    /// gets the strokes of its own beat only; a part without it lets the note before ring on, or is one plain note up to where the strokes begin.
    /// </summary>
    public static void StopAtTies(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count))
        {
            var ties = ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes).Where(IsTieStart).Select(TieFrom).Where(NeedsOwnStrokes).ToList();
            if (ties.Count == 0)
            {
                continue;
            }

            var midiTrack = midiFile.Tracks[(int)track.Index];
            // Made once for the track, so a song with many held tremolo notes does not go through all events for each of them.
            var index = new NotePerformanceMidi.TrackIndex(midiTrack);
            var removed = new HashSet<MidiEvent>();
            var added = new List<MidiEvent>();
            var tempo = new TempoCurve(score);
            foreach (var tie in ties)
            {
                foreach (var pass in lookup.MasterBars.Where(pass => pass.MasterBar == tie[0].Beat.Voice.Bar.MasterBar))
                {
                    RewriteTie(tie, pass.Start + tie[0].Beat.PlaybackStart + tickShift, tempo, index, removed, added, pairs);
                }
            }

            NotePerformanceMidi.Rewrite(midiTrack, midiTrack.Events.Where(midiEvent => !removed.Contains(midiEvent)).Concat(added));
        }
    }

    /// <summary>
    /// alphaTab writes the strokes of a rasgueado for their own beat only: a held part behind them is silent, and a note held into such a beat sounds under
    /// its strokes. Here the last stroke lasts over the plain parts behind it, and a sound ends where the strokes of a held part begin.
    /// </summary>
    public static void StrumsAtTies(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        var passes = new PlayedPasses(lookup);
        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count))
        {
            var ties = ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes).Where(IsTieStart).Select(TieFrom)
                .Where(tie => tie.Exists(part => part.Beat.HasRasgueado)).ToList();
            if (ties.Count == 0)
            {
                continue;
            }

            var midiTrack = midiFile.Tracks[(int)track.Index];
            var index = new NotePerformanceMidi.TrackIndex(midiTrack);
            // Kept until all are found: the search needs the events in their old order.
            var newEnds = new Dictionary<NoteOffEvent, double>();
            foreach (var tie in ties)
            {
                foreach (var pass in passes.Of(tie[0].Beat.Voice.Bar))
                {
                    EndStrums(tie, pass.Start + tie[0].Beat.PlaybackStart + tickShift, index, pairs, newEnds);
                }
            }

            foreach (var (off, tick) in newEnds)
            {
                off.Tick = tick;
            }

            NotePerformanceMidi.Rewrite(midiTrack, midiTrack.Events.ToList());
        }
    }

    /// <summary>A sound begins with the first part and with every part that has the sign, and runs up to the next such part.</summary>
    private static void EndStrums(List<Note> tie, double headStart, NotePerformanceMidi.TrackIndex index, Dictionary<NoteOnEvent, NoteOffEvent> pairs,
        Dictionary<NoteOffEvent, double> newEnds)
    {
        var head = tie[0];
        var onsOfKey = index.OnByKey.GetValueOrDefault(NotePerformanceMidi.KeyOf(head)) ?? [];
        var starters = tie.Where((part, position) => position == 0 || part.Beat.HasRasgueado).ToList();
        for (int position = 0; position < starters.Count; position++)
        {
            var starter = starters[position];
            double from = StartOfPart(starter, head, headStart);
            double end = position + 1 < starters.Count
                ? StartOfPart(starters[position + 1], head, headStart)
                : StartOfPart(tie[^1], head, headStart) + tie[^1].Beat.PlaybackDuration;
            var last = onsOfKey.Skip(NotePerformanceMidi.FirstAtOrAfter(onsOfKey, from))
                .TakeWhile(on => on.Tick < from + starter.Beat.PlaybackDuration)
                .LastOrDefault();
            if (last is null || !pairs.TryGetValue(last, out var off))
            {
                continue;
            }

            bool isHeldOn = starter.Beat.HasRasgueado && !IsCutShort(starter);
            if (off.Tick > end || isHeldOn)
            {
                newEnds[off] = end;
            }
        }
    }

    private static bool IsTieStart(Note note) => !note.IsTieDestination && note.TieDestination is not null;

    private static List<Note> TieFrom(Note first)
    {
        var parts = new List<Note> { first };
        for (var next = first.TieDestination; next is not null && !parts.Contains(next); next = next.TieDestination)
        {
            parts.Add(next);
        }

        return parts;
    }

    // alphaTab cuts the time of a muted or staccato note first and fills only that with strokes, although the short time belongs to each stroke.
    private static bool IsCutShort(Note note) => note.IsDead || note.IsPalmMute || note.IsStaccato;

    // A muted tie with a plain part stays as alphaTab writes it: the plain part would ring for its whole length.
    private static bool NeedsOwnStrokes(List<Note> tie) =>
        tie.Exists(IsPlayedInStrokes) && (!tie.Exists(IsCutShort) || tie.TrueForAll(IsPlayedInStrokes));

    /// <summary>
    /// alphaTab spaces the strokes of a tremolo note by its length (two marks on a half note are eighths). Guitar Pro's marks are fixed speeds (1, 2, 3 =
    /// eighth, sixteenth, thirty-second notes), so the strokes of each note that is not tied are written again at that speed, in the time alphaTab gave them
    /// (which holds the swing of the bar). A muted or staccato note, a trill too, gets strokes over its whole beat, each one short.
    /// The song itself is not changed. Tied notes are done by <see cref="StopAtTies"/>.
    /// </summary>
    public static void AtPickingSpeed(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count))
        {
            var picked = ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes).Where(IsPickedAlone).ToList();
            if (picked.Count == 0)
            {
                continue;
            }

            var midiTrack = midiFile.Tracks[(int)track.Index];
            var index = new NotePerformanceMidi.TrackIndex(midiTrack);
            var taken = new HashSet<MidiEvent>();
            var added = new List<MidiEvent>();
            var tempo = new TempoCurve(score);
            foreach (var note in picked)
            {
                foreach (var pass in lookup.MasterBars.Where(pass => pass.MasterBar == note.Beat.Voice.Bar.MasterBar))
                {
                    RewritePicked(note, pass.Start + note.Beat.PlaybackStart + tickShift, tempo, index, taken, added, pairs);
                }
            }

            NotePerformanceMidi.Rewrite(midiTrack, midiTrack.Events.Where(midiEvent => !taken.Contains(midiEvent)).Concat(added));
        }
    }

    private static bool IsPickedAlone(Note note) =>
        IsPlayedInStrokes(note) && !note.IsTieDestination && note.TieDestination is null
        && (HasTrill(note) ? IsCutShort(note) || FermataHold.SlowdownOf(note.Beat) > 1 : note.Beat.TremoloPicking!.Marks >= 1);

    private static void RewritePicked(Note note, double start, TempoCurve tempo, NotePerformanceMidi.TrackIndex index, HashSet<MidiEvent> taken,
        List<MidiEvent> added, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        var candidates = index.OnByKey.GetValueOrDefault(NotePerformanceMidi.KeyOf(note)) ?? [];
        if (HasTrill(note))
        {
            candidates = [.. candidates.Concat(index.OnByKey.GetValueOrDefault(note.TrillValue) ?? []).OrderBy(on => on.Tick)];
        }

        // The window reaches over the delay a swung bar gives the note.
        var first = NotePerformanceMidi.Nearest(candidates, start, Math.Max(note.Beat.PlaybackDuration, 1), taken);
        if (first is null || !pairs.ContainsKey(first))
        {
            return;
        }

        var old = StrokeChain(note, first, candidates, taken, pairs);
        double writtenEnd = pairs[old[^1]].Tick;
        double end = IsCutShort(note) ? Math.Max(writtenEnd, start + note.Beat.PlaybackDuration) : writtenEnd;
        foreach (var stroke in old)
        {
            taken.Add(stroke);
            taken.Add(pairs[stroke]);
        }

        var sounds = new List<Sound>();
        AddStrokes(sounds, note, tempo, first.Tick, end, first.NoteKey, first.NoteVelocity);
        Add(sounds, first, added, pairs);
    }

    /// <summary>The strokes alphaTab wrote for the note: at most two to the power of its marks (any number for a trill), each starting where the one before ends.</summary>
    private static List<NoteOnEvent> StrokeChain(Note note, NoteOnEvent first, List<NoteOnEvent> candidates, HashSet<MidiEvent> taken,
        Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        var chain = new List<NoteOnEvent> { first };
        int most = HasTrill(note) ? int.MaxValue : 1 << (int)note.Beat.TremoloPicking!.Marks;
        while (chain.Count < most)
        {
            double end = pairs[chain[^1]].Tick;
            var next = candidates.Skip(NotePerformanceMidi.FirstAtOrAfter(candidates, end - 1)).TakeWhile(on => on.Tick <= end + 1)
                .FirstOrDefault(on => on.Channel == first.Channel && !taken.Contains(on) && !chain.Contains(on) && pairs.ContainsKey(on));
            if (next is null)
            {
                break;
            }

            chain.Add(next);
        }

        return chain;
    }

    private static void Add(List<Sound> sounds, NoteOnEvent like, List<MidiEvent> added, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        foreach (var sound in sounds)
        {
            var soundOn = new NoteOnEvent(like.Track, sound.Start, like.Channel, sound.Key, sound.Velocity);
            var soundOff = new NoteOffEvent(like.Track, sound.End, like.Channel, sound.Key, sound.Velocity);
            added.Add(soundOn);
            added.Add(soundOff);
            pairs[soundOn] = soundOff;
        }
    }

    /// <summary>Takes out every note event of the tie in one pass and writes the sounds of its parts instead.</summary>
    private static void RewriteTie(List<Note> tie, double start, TempoCurve tempo, NotePerformanceMidi.TrackIndex index, HashSet<MidiEvent> removed,
        List<MidiEvent> added, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        var head = tie[0];
        double key = head.IsPercussion ? MusicReader.SoundingPitch(head) : head.CalculateRealValue(true, true);
        var keys = tie.Where(HasTrill).Select(part => part.TrillValue).Append(key).ToHashSet();
        double end = StartOfPart(tie[^1], head, start) + tie[^1].Beat.PlaybackDuration;
        var old = index.AllOn
            .Skip(NotePerformanceMidi.FirstAtOrAfter(index.AllOn, start))
            .TakeWhile(on => on.Tick < end)
            .Where(on => keys.Contains(on.NoteKey) && !removed.Contains(on))
            .ToList();
        if (old.Count == 0)
        {
            return;
        }

        var first = old[0];
        foreach (var on in old.Where(on => on.Channel == first.Channel))
        {
            removed.Add(on);
            var offs = index.OffByChannelKey.GetValueOrDefault((on.Channel, on.NoteKey)) ?? [];
            var off = offs.Skip(NotePerformanceMidi.FirstAtOrAfter(offs, on.Tick))
                .FirstOrDefault(off => off.Tick > on.Tick && !removed.Contains(off));
            if (off is not null)
            {
                removed.Add(off);
            }
        }

        Add(SoundsOf(tie, tempo, start, key, first, old), first, added, pairs);
    }

    private static double StartOfPart(Note part, Note head, double headStart) =>
        headStart + part.Beat.AbsolutePlaybackStart - head.Beat.AbsolutePlaybackStart;

    private static List<Sound> SoundsOf(List<Note> tie, TempoCurve tempo, double headStart, double key, NoteOnEvent first, List<NoteOnEvent> old)
    {
        var sounds = new List<Sound>();
        foreach (var part in tie)
        {
            double partStart = StartOfPart(part, tie[0], headStart);
            double end = partStart + part.Beat.PlaybackDuration;
            // A brush makes the first note start a little after its beat.
            double start = part == tie[0] ? first.Tick : partStart;
            double velocity = old.LastOrDefault(on => Math.Abs(on.Tick - start) < 1)?.NoteVelocity ?? first.NoteVelocity;
            if (IsPlayedInStrokes(part))
            {
                AddStrokes(sounds, part, tempo, start, end, key, velocity);
            }
            else if (sounds.Count > 0 && sounds[^1].Key == key)
            {
                sounds[^1].End = end;
            }
            else
            {
                sounds.Add(new Sound(start, end, key, velocity));
            }
        }

        return sounds;
    }

    /// <summary>The strokes of one beat, as alphaTab spaces them.</summary>
    private static void AddStrokes(List<Sound> sounds, Note note, TempoCurve tempo, double start, double end, double key, double velocity)
    {
        double step = StepTicks(note, end - start);
        if (step <= 0)
        {
            return;
        }

        double sounding = SoundingTicks(note, tempo, step);
        bool isSecondKey = false;
        for (double tick = start; tick + ShortestRest < end; tick += step)
        {
            double strokeKey = isSecondKey ? note.TrillValue : key;
            sounds.Add(new Sound(tick, Math.Min(tick + sounding, end), strokeKey, velocity));
            isSecondKey = HasTrill(note) && !isSecondKey;
        }
    }

    /// <summary>How long one stroke sounds: the whole time to the next one, less for a muted or staccato note.</summary>
    internal static double SoundingTicks(Note note, TempoCurve tempo, double step)
    {
        if (!IsCutShort(note))
        {
            return step;
        }

        // Whole ticks: the file cuts a fraction off every event, so the strokes behind it would move earlier and earlier.
        if (note.IsStaccato && !note.IsDead && !note.IsPalmMute)
        {
            return Math.Round(step / 2);
        }

        var bar = note.Beat.Voice.Bar;
        double beatsPerMinute = tempo.At(tempo.BarStart((int)bar.Index) + note.Beat.PlaybackStart);
        double milliseconds = note.IsDead ? DeadMilliseconds : PalmMuteMilliseconds;
        return Math.Min(step, Math.Round(milliseconds * beatsPerMinute * TicksPerQuarter / MillisecondsPerMinute));
    }

    /// <summary>The time from one stroke to the next, for a sound of <paramref name="length"/> ticks.</summary>
    private static double StepTicks(Note note, double length)
    {
        var beat = note.Beat;
        // Under a fermata the clock runs slower, so the strokes come closer in ticks and keep their speed in seconds.
        double slowdown = FermataHold.SlowdownOf(beat);
        if (HasTrill(note))
        {
            return TicksPerWholeNote / (int)note.TrillSpeed / slowdown;
        }

        int marks = (int)beat.TremoloPicking!.Marks;
        if (marks == 0)
        {
            return 0;
        }

        // 1 mark is eighth notes. A note longer than one stroke but shorter than two is struck twice; one no longer than a stroke is one plain stroke.
        double speed = TicksPerWholeNote / (4 << marks) / slowdown;
        return length > speed ? Math.Min(speed, length / 2) : length;
    }
}
