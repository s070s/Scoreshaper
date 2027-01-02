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
    private const double HighestWheel = 16383;

    // alphaTab's own step between two wheel events of a vibrato.
    private const double SampleTicks = 16;

    // A bend or whammy bar curve places its points on this many steps across the beat.
    private const double CurveSteps = 60;

    /// <summary>One played note: where it sounds and the wheel events it may own.</summary>
    private sealed record Played(MidiTrack Track, double Key, double Start, double Length, double Channel);

    private sealed record Lines(Dictionary<PitchBendEvent, double> WheelKeys, HashSet<PitchBendEvent> ChannelBends)
    {
        /// <summary>The channels that have the beat's whammy bar already: it is laid on once for the notes of a chord.</summary>
        public HashSet<(MidiTrack Track, double Start, double Channel)> Whammied { get; } = [];
    }

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift, PairedNotesHandler handler)
    {
        var lines = new Lines(handler.WheelKeys, handler.ChannelBends);
        var player = ScoreReader.CreateAlphaTabSettings().Player;
        var marked = ScoreFacts.AllNotes(score).Where(note => !note.IsPercussion && HasLeftOutMarks(note, player.Slide)).ToList();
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

    // alphaTab writes the whammy bar with the first note of a beat only, and not when that note is bent. All notes of such a beat share one channel and so
    // one wheel, where a bent note's own events cover the whammy bar: it is added to the bend. Strokes stay as they are.
    private static bool MissesWhammy(Note note) => note.Beat.HasWhammyBar && note.HasBend && !NoteStrokes.IsPlayedInStrokes(note);

    /// <summary>
    /// How far from its own pitch a held note still is, in wheel positions: where the last bend, whammy bar or slide off of the notes tied before it
    /// ended; 0 when there is none.
    /// </summary>
    private static double HeldHeight(Note note, SlidePlaybackSettings settings)
    {
        if (note.HasBend)
        {
            return 0;
        }

        for (var origin = note.TieOrigin; note.IsTieDestination && origin != null; origin = origin.IsTieDestination ? origin.TieOrigin : null)
        {
            if (EndHeight(origin, settings) is { } height)
            {
                return height;
            }
        }

        return 0;
    }

    private static double? EndHeight(Note note, SlidePlaybackSettings settings)
    {
        var bend = note.HasBend ? note.BendPoints![note.BendPoints.Count - 1] : null;
        var whammy = note.Beat.HasWhammyBar ? note.Beat.WhammyBarPoints![note.Beat.WhammyBarPoints.Count - 1] : null;
        bool slidesOff = note.SlideOutType is SlideOutType.OutDown or SlideOutType.OutUp;
        if (bend == null && whammy == null && !slidesOff)
        {
            return null;
        }

        double slide = slidesOff ? SlideOutValue(note, settings) : 0;
        return Positions((bend?.Value ?? 0) + (whammy?.Value ?? 0) + slide);
    }

    // alphaTab's bend values count quarter tones.
    internal static double WheelAt(double bendValue) => Math.Clamp(WheelCentre + Positions(bendValue), 0, HighestWheel);

    private static double Positions(double bendValue) => bendValue / 2 * PositionsPerSemitone;

    private static bool HasLeftOutMarks(Note note, SlidePlaybackSettings settings)
    {
        if (MissesWhammy(note))
        {
            return true;
        }

        bool hasLever = HasLever(note);
        if (hasLever && (Slides(note) || HasVibrato(note) || note.Beat.Vibrato != VibratoType.None))
        {
            return true;
        }

        if (Slides(note) && HasVibrato(note))
        {
            return true;
        }

        bool moves = Slides(note) || HasVibrato(note) || note.Beat.Vibrato != VibratoType.None;
        return !hasLever && moves && HeldHeight(note, settings) != 0;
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
        double heldHeight = HeldHeight(note, player.Slide);
        // Where the wheel stands when no event of the note says otherwise.
        double resting = WheelCentre + heldHeight;
        bool hasBeatVibrato = note.Beat.Vibrato != VibratoType.None && (HasLever(note) || heldHeight != 0);
        if (hasBeatVibrato)
        {
            // alphaTab wrote the beat's vibrato around the middle, in turns with the bend: taken out before the bend's line is read.
            Remove(played, played.Start, end, bend => lines.ChannelBends.Contains(bend));
        }

        // The whammy bar of the beat went out with the beat's vibrato too.
        bool isWhammyMissing = MissesWhammy(note) || (hasBeatVibrato && note.Beat.HasWhammyBar);
        if (isWhammyMissing && lines.Whammied.Add((played.Track, played.Start, played.Channel)))
        {
            AddWhammy(note, played, lines);
        }

        if (Slides(note) && (HasLever(note) || heldHeight != 0))
        {
            AddSlide(note, played, player.Slide, heldHeight, lines);
        }

        // A held note that neither bends nor slides itself stays at the height it is held at.
        bool isHeldStill = heldHeight != 0 && !HasLever(note) && !Slides(note);
        if (HasVibrato(note) && (HasLever(note) || Slides(note) || heldHeight != 0))
        {
            var line = isHeldStill ? _ => resting : Line(played, lines, resting);
            Rewrite(played, played.Start, end, line, Vibrato(note, played, player), lines);
        }

        if (hasBeatVibrato)
        {
            bool isWide = note.Beat.Vibrato == VibratoType.Wide;
            var beatVibrato = Wave(played.Start, isWide ? player.Vibrato.BeatWideLength : player.Vibrato.BeatSlightLength,
                isWide ? player.Vibrato.BeatWideAmplitude : player.Vibrato.BeatSlightAmplitude);
            var line = isHeldStill ? _ => resting : Line(played, lines, resting);
            Rewrite(played, played.Start, end, line, beatVibrato, lines);
        }
    }

    /// <summary>Lays the whammy bar of the beat on what the note's channel does, and puts the wheel back at the end.</summary>
    private static void AddWhammy(Note note, Played played, Lines lines)
    {
        double end = played.Start + played.Length;
        var points = note.Beat.WhammyBarPoints!;
        // Only the note's own bend is the base: a whammy bar event in this stretch is alphaTab's copy of this curve, or the end of the beat before.
        Func<double, double> bendLine = note.HasBend ? Line(played, lines, WheelCentre, withChannelBends: false) : _ => WheelCentre;
        Rewrite(played, played.Start, end, bendLine, tick => HeightAt(points, (tick - played.Start) / played.Length * CurveSteps), lines);

        bool hasWheelAtEnd = TrackEvents.Between(played.Track, end, end + 1).OfType<PitchBendEvent>().Any(bend => bend.Channel == played.Channel);
        if (note.TieDestination == null && !hasWheelAtEnd)
        {
            var back = new PitchBendEvent(played.Track.Events[0].Track, end, played.Channel, WheelCentre);
            TrackEvents.AddBeforeNotes(played.Track, back);
            lines.WheelKeys[back] = played.Key;
        }
    }

    /// <summary>The height of a curve at a place in it, along the straight line between the two points around that place.</summary>
    private static double HeightAt(IList<BendPoint> points, double place)
    {
        var after = points.FirstOrDefault(point => point.Offset > place);
        var before = points.LastOrDefault(point => point.Offset <= place);
        if (before == null || after == null)
        {
            return Positions((before ?? after)!.Value);
        }

        double share = (place - before.Offset) / (after.Offset - before.Offset);
        return Positions(before.Value + ((after.Value - before.Value) * share));
    }

    private static double SlideTicks(Played played, SlidePlaybackSettings settings) =>
        Math.Floor(60 * settings.SimpleSlideDurationRatio) / 60 * played.Length;

    /// <summary>How far the slide at the end of the note goes, in alphaTab's bend values; 0 when it moves nothing.</summary>
    private static double SlideOutValue(Note note, SlidePlaybackSettings settings) => note.SlideOutType switch
    {
        SlideOutType.OutDown => -settings.SimpleSlidePitchOffset,
        SlideOutType.OutUp => settings.SimpleSlidePitchOffset,
        SlideOutType.Shift or SlideOutType.Legato when note.SlideTarget != null => (note.SlideTarget.RealValue - note.RealValue) * 2,
        _ => 0,
    };

    private static bool IsGlide(Note note) => note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato;

    /// <summary>Where the glide to the next note begins.</summary>
    internal static double GlideStart(double noteStart, double length, SlidePlaybackSettings settings) =>
        noteStart + (Math.Floor(60 * settings.ShiftSlideDurationRatio) / 60 * length);

    private static double SlideOutStart(Note note, Played played, SlidePlaybackSettings settings) => IsGlide(note)
        ? GlideStart(played.Start, played.Length, settings)
        : played.Start + played.Length - SlideTicks(played, settings);

    private static void AddSlide(Note note, Played played, SlidePlaybackSettings settings, double heldHeight, Lines lines)
    {
        double end = played.Start + played.Length;
        double resting = WheelCentre + heldHeight;
        var line = Line(played, lines, resting);
        if (note.SlideInType != SlideInType.None)
        {
            double offset = settings.SimpleSlidePitchOffset;
            double from = Positions(note.SlideInType == SlideInType.IntoFromAbove ? offset : -offset);
            double slideTicks = SlideTicks(played, settings);
            double until = played.Start + slideTicks;
            Rewrite(played, played.Start, until, line, tick => from * (until - tick) / slideTicks, lines);
        }

        double value = SlideOutValue(note, settings);
        if (value == 0)
        {
            return;
        }

        double slideStart = SlideOutStart(note, played, settings);
        // On a held note the slide alphaTab wrote from the middle begins on this very tick: the wheel is read just before it.
        double atStart = line(heldHeight != 0 ? slideStart - 1 : slideStart);
        // A glide ends at the pitch of the note it leads to; a slide off goes down or up from where the note is.
        double atEnd = IsGlide(note) ? WheelCentre + Positions(value) : atStart + Positions(value);
        // A bent note goes off from its last height; under a slide off a whammy bar alone goes on moving.
        bool isFromLastHeight = note.HasBend || heldHeight != 0;
        Rewrite(played, slideStart, end, isFromLastHeight ? _ => atStart : line,
            tick => (atEnd - atStart) * (tick - slideStart) / (end - 1 - slideStart), lines);

        // The bend's own last value lies on the end and would jump back up, unless the same key is struck there.
        bool isStruckAgain = TrackEvents.Between(played.Track, end, end + 1).OfType<NoteOnEvent>().Any(on => on.NoteKey == played.Key && on.Tick == end);
        if (!isStruckAgain)
        {
            Remove(played, end, end + 1, bend => IsOwn(bend, played.Key, lines));
        }
    }

    /// <summary>The note's vibrato as a movement: none before a slide in is over and a bend has its height, and none from where a slide off begins.</summary>
    private static Func<double, double> Vibrato(Note note, Played played, PlayerSettings player)
    {
        var type = note.Vibrato != VibratoType.None ? note.Vibrato : note.TieOrigin!.Vibrato;
        bool isWide = type == VibratoType.Wide;
        double from = played.Start;
        if (note.SlideInType != SlideInType.None)
        {
            from += SlideTicks(played, player.Slide);
        }

        if (note.HasBend)
        {
            double height = note.BendPoints!.Max(point => point.Value);
            double top = note.BendPoints!.First(point => point.Value == height).Offset;
            // A bend that is still rising at the very end shakes on the way there, or it would not shake at all.
            if (top < CurveSteps)
            {
                from = Math.Max(from, played.Start + (played.Length * top / CurveSteps));
            }
        }

        double until = played.Start + played.Length - 1;
        if (SlideOutValue(note, player.Slide) != 0)
        {
            until = SlideOutStart(note, played, player.Slide);
        }

        var wave = Wave(from, isWide ? player.Vibrato.NoteWideLength : player.Vibrato.NoteSlightLength,
            isWide ? player.Vibrato.NoteWideAmplitude : player.Vibrato.NoteSlightAmplitude);
        return tick => tick < from || tick >= until ? 0 : wave(tick);
    }

    // alphaTab's vibrato: a sine whose half wave is half the phase length.
    private static Func<double, double> Wave(double start, double phaseTicks, double amplitude) =>
        tick => Positions(amplitude * Math.Sin((tick - start) % phaseTicks * Math.PI / Math.Floor(phaseTicks / 2)));

    /// <summary>The wheel as this note's events have it now, at any tick; <paramref name="resting"/> before the first of them.</summary>
    private static Func<double, double> Line(Played played, Lines lines, double resting, bool withChannelBends = true)
    {
        // A bend that starts bent is written one tick early.
        var events = TrackEvents.Between(played.Track, played.Start - 1, played.Start + played.Length).OfType<PitchBendEvent>()
            .Where(bend => bend.Channel == played.Channel && (IsOwn(bend, played.Key, lines) || (withChannelBends && lines.ChannelBends.Contains(bend))))
            .Select(bend => (bend.Tick, bend.Value))
            .ToList();
        return tick => events.LastOrDefault(found => found.Tick <= tick, (Tick: tick, Value: resting)).Value;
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
            TrackEvents.AddBeforeNotes(played.Track, bend);
            lines.WheelKeys[bend] = played.Key;
        }
    }
}
