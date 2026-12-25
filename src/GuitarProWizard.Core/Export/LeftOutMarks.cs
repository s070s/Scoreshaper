using AlphaTab;
using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab writes one movement of the pitch wheel for a note (bend, else whammy bar, else slide, else vibrato) and counts most of them from the middle.
/// Here the marks it leaves out are laid on top, and every movement starts at the pitch the sounding note has at that moment. A note with one mark is
/// not touched.
/// </summary>
internal static class LeftOutMarks
{
    private const double PositionsPerSemitone = 512;
    private const double WheelCentre = 8192;

    // alphaTab's own step between two wheel events of a vibrato.
    private const double SampleTicks = 16;

    /// <summary>One played note: where it sounds and the wheel events it may own.</summary>
    private sealed record Played(MidiTrack Track, double Key, double Start, double Length, double Channel);

    private sealed record Lines(Dictionary<PitchBendEvent, double> WheelKeys, HashSet<PitchBendEvent> ChannelBends);

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift, PairedNotesHandler handler)
    {
        var lines = new Lines(handler.WheelKeys, handler.ChannelBends);
        var player = ScoreReader.CreateAlphaTabSettings().Player;
        var marked = ScoreFacts.AllNotes(score).Where(note => !note.IsPercussion && HasLeftOutMarks(note)).ToList();
        foreach (var note in marked)
        {
            int trackIndex = (int)note.Beat.Voice.Bar.Staff.Track.Index;
            if (trackIndex >= midiFile.Tracks.Count)
            {
                continue;
            }

            foreach (var pass in lookup.MasterBars.Where(pass => pass.MasterBar == note.Beat.Voice.Bar.MasterBar))
            {
                var played = PlayedAt(note, midiFile.Tracks[trackIndex], pass.Start + note.Beat.PlaybackStart + tickShift, lines);
                if (played != null)
                {
                    AddMarks(note, played, player, lines);
                }
            }
        }
    }

    private static bool HasLever(Note note) => note.HasBend || (note.Beat.HasWhammyBar && note.Index == 0);

    private static bool Slides(Note note) => note.SlideInType != SlideInType.None || note.SlideOutType != SlideOutType.None;

    private static bool HasVibrato(Note note) => note.Vibrato != VibratoType.None || (note.TieOrigin is { } held && note.IsTieDestination && held.Vibrato != VibratoType.None);

    /// <summary>The bend a held note still has from a note tied before it, in wheel positions; 0 when there is none.</summary>
    private static double HeldBend(Note note)
    {
        if (note.HasBend)
        {
            return 0;
        }

        for (var origin = note.TieOrigin; note.IsTieDestination && origin != null; origin = origin.IsTieDestination ? origin.TieOrigin : null)
        {
            if (origin.HasBend)
            {
                return Positions(origin.BendPoints![origin.BendPoints.Count - 1].Value);
            }
        }

        return 0;
    }

    // alphaTab's bend values count quarter tones.
    private static double Positions(double bendValue) => bendValue / 2 * PositionsPerSemitone;

    private static bool HasLeftOutMarks(Note note)
    {
        bool hasLever = HasLever(note);
        if (hasLever && (Slides(note) || HasVibrato(note) || note.Beat.Vibrato != VibratoType.None))
        {
            return true;
        }

        if (Slides(note) && HasVibrato(note))
        {
            return true;
        }

        return !hasLever && (Slides(note) || HasVibrato(note)) && HeldBend(note) != 0;
    }

    private static Played? PlayedAt(Note note, MidiTrack midiTrack, double start, Lines lines)
    {
        double key = NotePerformanceMidi.KeyOf(note);
        double length = note.Beat.PlaybackDuration;
        var on = TrackEvents.Between(midiTrack, start, start + length).OfType<NoteOnEvent>().FirstOrDefault(found => found.NoteKey == key);
        double? channel = on?.Channel
            ?? TrackEvents.Between(midiTrack, start, start + length).OfType<PitchBendEvent>().FirstOrDefault(bend => IsOwn(bend, key, lines))?.Channel;
        return channel is double found ? new Played(midiTrack, key, start, length, found) : null;
    }

    private static bool IsOwn(PitchBendEvent bend, double key, Lines lines) => lines.WheelKeys.TryGetValue(bend, out double of) && of == key;

    private static void AddMarks(Note note, Played played, PlayerSettings player, Lines lines)
    {
        double end = played.Start + played.Length;
        double heldBend = HeldBend(note);
        if (Slides(note) && (HasLever(note) || heldBend != 0))
        {
            AddSlide(note, played, player.Slide, heldBend, lines);
        }
        else if (heldBend != 0 && HasVibrato(note))
        {
            Rewrite(played, played.Start, end, _ => heldBend, Vibrato(note, played, player.Vibrato), lines);
        }

        bool hasAnotherMovement = HasLever(note) || Slides(note);
        if (hasAnotherMovement && HasVibrato(note))
        {
            Rewrite(played, played.Start, end, Line(played, lines), Vibrato(note, played, player.Vibrato), lines);
        }

        if (HasLever(note) && note.Beat.Vibrato != VibratoType.None)
        {
            bool isWide = note.Beat.Vibrato == VibratoType.Wide;
            var beatVibrato = Wave(played.Start, isWide ? player.Vibrato.BeatWideLength : player.Vibrato.BeatSlightLength,
                isWide ? player.Vibrato.BeatWideAmplitude : player.Vibrato.BeatSlightAmplitude);
            // alphaTab wrote the beat's vibrato around the middle, in turns with the bend: taken out before the bend's line is read.
            Remove(played, played.Start, end, bend => lines.ChannelBends.Contains(bend));
            Rewrite(played, played.Start, end, Line(played, lines), beatVibrato, lines);
        }
    }

    private static void AddSlide(Note note, Played played, SlidePlaybackSettings settings, double heldBend, Lines lines)
    {
        double end = played.Start + played.Length;
        var line = Line(played, lines);
        double slideTicks = Math.Floor(60 * settings.SimpleSlideDurationRatio) / 60 * played.Length;
        double offset = settings.SimpleSlidePitchOffset;
        if (note.SlideInType != SlideInType.None)
        {
            double from = Positions(note.SlideInType == SlideInType.IntoFromAbove ? offset : -offset);
            double until = played.Start + slideTicks;
            Rewrite(played, played.Start, until, line, tick => from * (until - tick) / slideTicks, lines);
        }

        double value = note.SlideOutType switch
        {
            SlideOutType.OutDown => -offset,
            SlideOutType.OutUp => offset,
            SlideOutType.Shift or SlideOutType.Legato when note.SlideTarget != null =>
                (note.SlideTarget.RealValue - note.RealValue) * 2,
            _ => 0,
        };
        if (value == 0)
        {
            return;
        }

        bool isGlide = note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato;
        double slideStart = isGlide
            ? played.Start + Math.Floor(60 * settings.ShiftSlideDurationRatio) / 60 * played.Length
            : end - slideTicks;
        // On a held note the slide alphaTab wrote from the middle begins on this very tick: the bend is read just before it.
        double atStart = line(heldBend != 0 ? slideStart - 1 : slideStart);
        Rewrite(played, slideStart, end, _ => atStart, tick => Positions(value) * (tick - slideStart) / (end - 1 - slideStart), lines);

        // The bend's own last value lies on the end and would jump back up, unless the same key is struck there.
        bool isStruckAgain = TrackEvents.Between(played.Track, end, end + 1).OfType<NoteOnEvent>().Any(on => on.NoteKey == played.Key && on.Tick == end);
        if (!isStruckAgain)
        {
            Remove(played, end, end + 1, bend => IsOwn(bend, played.Key, lines));
        }
    }

    private static Func<double, double> Vibrato(Note note, Played played, VibratoPlaybackSettings settings)
    {
        var type = note.Vibrato != VibratoType.None ? note.Vibrato : note.TieOrigin!.Vibrato;
        bool isWide = type == VibratoType.Wide;
        var wave = Wave(played.Start, isWide ? settings.NoteWideLength : settings.NoteSlightLength,
            isWide ? settings.NoteWideAmplitude : settings.NoteSlightAmplitude);
        double end = played.Start + played.Length;
        return tick => tick >= end - 1 ? 0 : wave(tick);
    }

    // alphaTab's vibrato: a sine whose half wave is half the phase length.
    private static Func<double, double> Wave(double start, double phaseTicks, double amplitude) =>
        tick => Positions(amplitude * Math.Sin((tick - start) % phaseTicks * Math.PI / Math.Floor(phaseTicks / 2)));

    /// <summary>The wheel as this note's events have it now, at any tick.</summary>
    private static Func<double, double> Line(Played played, Lines lines)
    {
        // A bend that starts bent is written one tick early.
        var events = TrackEvents.Between(played.Track, played.Start - 1, played.Start + played.Length).OfType<PitchBendEvent>()
            .Where(bend => bend.Channel == played.Channel && (IsOwn(bend, played.Key, lines) || lines.ChannelBends.Contains(bend)))
            .Select(bend => (bend.Tick, bend.Value))
            .ToList();
        return tick => events.LastOrDefault(found => found.Tick <= tick, (Tick: tick, Value: WheelCentre)).Value;
    }

    private static void Remove(Played played, double from, double to, Func<PitchBendEvent, bool> isTaken)
    {
        int first = TrackEvents.FirstAt(played.Track, from);
        for (int index = TrackEvents.FirstAt(played.Track, to) - 1; index >= first; index--)
        {
            if (played.Track.Events[index] is PitchBendEvent bend && bend.Channel == played.Channel && isTaken(bend))
            {
                played.Track.Events.RemoveAt(index);
            }
        }
    }

    /// <summary>
    /// Puts one line in the place of the note's events from one tick up to another: the base it moves from plus the movement laid on it. What lies on the
    /// last tick itself stays: it may be the next note's.
    /// </summary>
    private static void Rewrite(Played played, double from, double to, Func<double, double> line, Func<double, double> movement, Lines lines)
    {
        var ticks = new SortedSet<double> { from, to - 1 };
        for (double tick = from; tick < to; tick += SampleTicks)
        {
            ticks.Add(Math.Floor(tick));
        }

        // Read before the old events go.
        var values = ticks.Select(tick => (Tick: tick, Value: Math.Floor(line(tick) + movement(tick)))).ToList();
        var midiTrack = played.Track.Events[0].Track;
        Remove(played, from, to, bend => IsOwn(bend, played.Key, lines) || lines.ChannelBends.Contains(bend));
        foreach (var (tick, value) in values)
        {
            var bend = new PitchBendEvent(midiTrack, tick, played.Channel, value);
            Add(played.Track, bend);
            lines.WheelKeys[bend] = played.Key;
        }
    }

    // In front of a note struck on the same tick, so the note starts at its pitch.
    private static void Add(MidiTrack midiTrack, PitchBendEvent bend)
    {
        int index = TrackEvents.FirstAt(midiTrack, bend.Tick);
        while (index < midiTrack.Events.Count && midiTrack.Events[index].Tick == bend.Tick && midiTrack.Events[index] is not NoteOnEvent)
        {
            index++;
        }

        midiTrack.Events.Insert(index, bend);
    }
}
