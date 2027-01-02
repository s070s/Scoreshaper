using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>What a filter picks: the notes of the song, or its rests.</summary>
public enum NoteFilterTarget
{
    Notes,
    Rests,
}

/// <summary>Which way a note moves from the note before it (see <see cref="NoteFilter.SmallestInterval"/>).</summary>
public enum IntervalDirection
{
    Any,
    Up,
    Down,
}

/// <summary>Playing techniques and articulations a filter can ask for. A filter that names several takes a note that has any of them.</summary>
[Flags]
public enum NoteTechnique
{
    None = 0,
    HammerOnOrPullOff = 1,
    Slide = 2,
    Bend = 4,
    Vibrato = 8,
    PalmMute = 16,
    LetRing = 32,
    Staccato = 64,
    Accent = 128,
    Ghost = 256,
    Dead = 512,
    Harmonic = 1024,
    Tie = 2048,

    // The later values are added at the end: a keyswitch map stores names, but the numbers of the old ones stay as they were.
    HeavyAccent = 1 << 12,
    Tenuto = 1 << 13,
    Trill = 1 << 14,
    LeftHandTap = 1 << 15,
    Ornament = 1 << 16,

    // These are marks of the whole beat.
    Tapping = 1 << 17,
    Slap = 1 << 18,
    Pop = 1 << 19,
    PickStroke = 1 << 20,
    Strum = 1 << 21,
    TremoloPicking = 1 << 22,
    Fade = 1 << 23,
    WahPedal = 1 << 24,
    Golpe = 1 << 25,
    Rasgueado = 1 << 26,
    WhammyBar = 1 << 27,
}

/// <summary>
/// Picks notes (or rests) by rules. Every rule that is set must hold (AND); a rule left null (or None) is not applied.
/// The picked items are normal <see cref="SelectedItem"/>s (a note item per note, a whole-beat item per rest), so a filter
/// result can go into a <see cref="Selection"/> and every editor command accepts it. Choices where the task left room:
/// - Range: the beats of the selection given to <see cref="Find"/>; with no selection, the whole song.
/// - Pitch is the sounding MIDI note (a drum hit: its drum sound); an interval is this note minus the highest note of the nearest earlier
///   beat with notes in the same voice (the first note of a voice has none and never matches an interval rule).
/// - Duration is the written length of the beat in ticks (a quarter note is 960).
/// - Velocity is the note's exact MIDI velocity, else the one its dynamics give (ppp 15 ... fff 127, 16 apart).
/// - Grid: points every <see cref="GridTicks"/> ticks counted from the start of each bar; a beat matches when it sits on a
///   grid point whose number (0, 1, 2 ...) leaves <see cref="GridOffset"/> when divided by <see cref="GridStep"/>.
///   Step 2, offset 0 = every other point from the first (odd as people count); offset 1 = the others.
/// - Rest rules: a rest has no pitch, velocity, technique or keyswitch, so a filter for rests that sets one of those rules matches nothing.
/// </summary>
public sealed record NoteFilter
{
    // alphaTab's dynamics ppp to fff are the velocities 15, 31, ... 127: 16 apart.
    internal const int PppVelocity = 15;
    internal const int VelocityStep = 16;
    private const double GridToleranceTicks = 0.5;

    public NoteFilterTarget Target { get; init; } = NoteFilterTarget.Notes;

    /// <summary>Lowest and highest MIDI note, ends included.</summary>
    public int? LowestPitch { get; init; }

    public int? HighestPitch { get; init; }

    /// <summary>Pitch classes 0-11 (0 = C) the note must be one of; null = any.</summary>
    public IReadOnlyList<int>? PitchClasses { get; init; }

    /// <summary>Size of the step from the note before, in semitones (0 or more), ends included; <see cref="Direction"/> says up or down.</summary>
    public int? SmallestInterval { get; init; }

    public int? LargestInterval { get; init; }

    public IntervalDirection Direction { get; init; } = IntervalDirection.Any;

    /// <summary>Shortest and longest written length in ticks, ends included.</summary>
    public int? ShortestTicks { get; init; }

    public int? LongestTicks { get; init; }

    /// <summary>Lowest and highest velocity 1-127, ends included.</summary>
    public int? LowestVelocity { get; init; }

    public int? HighestVelocity { get; init; }

    public NoteTechnique Techniques { get; init; } = NoteTechnique.None;

    /// <summary>True = only notes with a keyswitch, false = only notes without; null = either.</summary>
    public bool? HasKeyswitch { get; init; }

    /// <summary>The keyswitch note (0-127) the note must have; null = any.</summary>
    public int? Keyswitch { get; init; }

    /// <summary>Distance between grid points in ticks; null = no grid rule.</summary>
    public int? GridTicks { get; init; }

    /// <summary>Every Nth grid point (1 = all).</summary>
    public int GridStep { get; init; } = 1;

    /// <summary>Which of the points in each step group count: 0 to <see cref="GridStep"/> - 1.</summary>
    public int GridOffset { get; init; }

    /// <summary>"" when every rule is usable, else the sentence that names the first one that is not.</summary>
    public string Problem()
    {
        if (LowestPitch > HighestPitch || SmallestInterval > LargestInterval || ShortestTicks > LongestTicks || LowestVelocity > HighestVelocity)
        {
            return "A lowest value is above its highest value.";
        }

        if (PitchClasses?.Any(pitchClass => pitchClass is < 0 or > 11) == true)
        {
            return "A pitch class is 0 (C) to 11 (B).";
        }

        if (SmallestInterval < 0 || LargestInterval < 0)
        {
            return "An interval size is 0 semitones or more.";
        }

        if (LowestVelocity < NotePerformance.MinVelocity || HighestVelocity > NotePerformance.MaxVelocity)
        {
            return NotePerformance.VelocityWords;
        }

        if (Keyswitch is < 0 or > NotePerformance.MaxKeyswitch)
        {
            return $"A keyswitch is a MIDI note 0 to {NotePerformance.MaxKeyswitch}.";
        }

        bool gridBad = GridTicks is <= 0 || GridStep < 1 || GridOffset < 0 || GridOffset >= GridStep;
        return gridBad ? "The grid needs a distance above 0, a step of 1 or more, and an offset from 0 up to the step minus 1." : "";
    }

    /// <summary>
    /// The notes (or rests) that match, in song order. <paramref name="range"/> limits the search to the beats of that selection
    /// (a note item = that note only); null or an empty selection = the whole song. Throws when <see cref="Problem"/> is not "".
    /// </summary>
    public IReadOnlyList<SelectedItem> Find(Score score, Selection? range = null)
    {
        string problem = Problem();
        if (problem.Length > 0)
        {
            throw new ArgumentException(problem);
        }

        var found = new List<SelectedItem>();
        foreach (var (beat, note) in Candidates(score, range))
        {
            if (Matches(beat, note))
            {
                found.Add(new SelectedItem(BeatPosition.Of(beat), note is null ? null : Selection.NoteKey(note)));
            }
        }

        return found;
    }

    /// <summary>Every (beat, note) pair in the range: one per note for a Notes filter, one per rest beat (note null) for a Rests filter.</summary>
    private IEnumerable<(Beat Beat, Note? Note)> Candidates(Score score, Selection? range)
    {
        var scoped = range is { IsEmpty: false } ? ScopedBeats(score, range) : ScoreFacts.AllBeats(score).Select(beat => (beat, (int?)null)).ToList();
        var seen = new HashSet<(Beat, Note?)>();
        foreach (var (beat, noteKey) in scoped)
        {
            if (Target == NoteFilterTarget.Rests)
            {
                if (beat.IsRest && !beat.IsEmpty && noteKey is null && seen.Add((beat, null)))
                {
                    yield return (beat, null);
                }

                continue;
            }

            foreach (var note in beat.Notes.Where(note => noteKey is null || Selection.NoteKey(note) == noteKey))
            {
                if (seen.Add((beat, note)))
                {
                    yield return (beat, note);
                }
            }
        }
    }

    /// <summary>The selection's beats in song order, each with its note key (null = the whole beat).</summary>
    private static List<(Beat Beat, int? NoteKey)> ScopedBeats(Score score, Selection range)
    {
        var scoped = new List<(Beat, int?)>();
        foreach (var item in range.Items)
        {
            var beat = Selection.Find(score, item.Position);
            if (beat is not null)
            {
                scoped.Add((beat, item.NoteKey));
            }
        }

        return scoped
            .OrderBy(pair => pair.Item1.Voice.Bar.Staff.Track.Index).ThenBy(pair => pair.Item1.Voice.Bar.Staff.Index)
            .ThenBy(pair => pair.Item1.Voice.Bar.Index).ThenBy(pair => pair.Item1.Voice.Index).ThenBy(pair => pair.Item1.Index)
            .ToList();
    }

    private bool Matches(Beat beat, Note? note)
    {
        if (!MatchesBeat(beat))
        {
            return false;
        }

        if (note is null)
        {
            return !HasNoteRule;
        }

        return MatchesPitch(note) && MatchesInterval(note) && MatchesVelocity(note) && MatchesTechnique(note) && MatchesKeyswitch(note);
    }

    private bool HasNoteRule =>
        LowestPitch is not null || HighestPitch is not null || PitchClasses is not null || SmallestInterval is not null
        || LargestInterval is not null || Direction != IntervalDirection.Any || LowestVelocity is not null
        || HighestVelocity is not null || Techniques != NoteTechnique.None || HasKeyswitch is not null || Keyswitch is not null;

    private bool MatchesBeat(Beat beat)
    {
        bool lengthOk = (ShortestTicks is null || beat.DisplayDuration >= ShortestTicks) && (LongestTicks is null || beat.DisplayDuration <= LongestTicks);
        return lengthOk && MatchesGrid(beat);
    }

    private bool MatchesGrid(Beat beat)
    {
        if (GridTicks is not { } gridTicks)
        {
            return true;
        }

        // The exact start: alphaTab cuts the beats of a group of seven or nine to whole ticks, which puts the rest of the bar beside the grid.
        double points = TupletTime.StartInBar(beat) / gridTicks;
        double nearest = Math.Round(points);
        bool onGrid = Math.Abs(points - nearest) * gridTicks < GridToleranceTicks;
        return onGrid && (long)nearest % GridStep == GridOffset;
    }

    private bool MatchesPitch(Note note)
    {
        int pitch = MusicReader.SoundingPitch(note);
        bool rangeOk = (LowestPitch is null || pitch >= LowestPitch) && (HighestPitch is null || pitch <= HighestPitch);
        return rangeOk && (PitchClasses is null || PitchClasses.Contains(((pitch % 12) + 12) % 12));
    }

    private bool MatchesInterval(Note note)
    {
        bool hasRule = SmallestInterval is not null || LargestInterval is not null || Direction != IntervalDirection.Any;
        if (!hasRule)
        {
            return true;
        }

        var before = note.Beat.PreviousBeat;
        while (before is not null && before.Notes.Count == 0)
        {
            before = before.PreviousBeat;
        }

        if (before is null)
        {
            return false;
        }

        int step = MusicReader.SoundingPitch(note) - before.Notes.Max(MusicReader.SoundingPitch);
        bool directionOk = Direction == IntervalDirection.Any || (Direction == IntervalDirection.Up ? step > 0 : step < 0);
        int size = Math.Abs(step);
        return directionOk && (SmallestInterval is null || size >= SmallestInterval) && (LargestInterval is null || size <= LargestInterval);
    }

    private bool MatchesVelocity(Note note)
    {
        if (LowestVelocity is null && HighestVelocity is null)
        {
            return true;
        }

        int velocity = VelocityNotes.Of(note);
        return (LowestVelocity is null || velocity >= LowestVelocity) && (HighestVelocity is null || velocity <= HighestVelocity);
    }

    /// <summary>
    /// The exact MIDI velocity when the note has one, else the velocity of its loudness mark, without the steps of a ghost note, accent or hammer-on:
    /// for choosing the mark of a beat. How loud a note is heard is <see cref="VelocityNotes.Of"/>.
    /// </summary>
    public static int VelocityOf(Note note) =>
        NotePerformances.Get(note)?.Velocity ?? PppVelocity + ((int)note.Dynamics * VelocityStep);

    private bool MatchesTechnique(Note note) => Techniques == NoteTechnique.None || (AllTechniquesOf(note) & Techniques) != NoteTechnique.None;

    /// <summary>Every technique the note can be picked by: its own marks and those of its beat.</summary>
    public static NoteTechnique AllTechniquesOf(Note note) => TechniquesOf(note) | BeatTechniquesOf(note.Beat);

    private static NoteTechnique BeatTechniquesOf(Beat beat)
    {
        var has = NoteTechnique.None;
        has |= beat.Tap ? NoteTechnique.Tapping : NoteTechnique.None;
        has |= beat.Slap ? NoteTechnique.Slap : NoteTechnique.None;
        has |= beat.Pop ? NoteTechnique.Pop : NoteTechnique.None;
        has |= beat.PickStroke != PickStroke.None ? NoteTechnique.PickStroke : NoteTechnique.None;
        has |= beat.BrushType != BrushType.None ? NoteTechnique.Strum : NoteTechnique.None;
        has |= beat.TremoloPicking is not null ? NoteTechnique.TremoloPicking : NoteTechnique.None;
        has |= beat.Fade != FadeType.None ? NoteTechnique.Fade : NoteTechnique.None;
        has |= beat.WahPedal != WahPedal.None ? NoteTechnique.WahPedal : NoteTechnique.None;
        has |= beat.Golpe != GolpeType.None ? NoteTechnique.Golpe : NoteTechnique.None;
        has |= beat.Rasgueado != Rasgueado.None ? NoteTechnique.Rasgueado : NoteTechnique.None;
        has |= beat.WhammyBarType != WhammyType.None || beat.WhammyBarPoints is { Count: > 0 } ? NoteTechnique.WhammyBar : NoteTechnique.None;
        return has;
    }

    /// <summary>Every playing technique and articulation of the note itself, as flags (the marks of its beat are in <see cref="AllTechniquesOf"/>).</summary>
    public static NoteTechnique TechniquesOf(Note note)
    {
        var has = NoteTechnique.None;
        has |= note.IsHammerPullOrigin || note.HammerPullOrigin is not null ? NoteTechnique.HammerOnOrPullOff : NoteTechnique.None;
        has |= note.SlideInType != SlideInType.None || note.SlideOutType != SlideOutType.None ? NoteTechnique.Slide : NoteTechnique.None;
        has |= note.BendType != BendType.None ? NoteTechnique.Bend : NoteTechnique.None;
        has |= note.Vibrato != VibratoType.None || note.Beat.Vibrato != VibratoType.None ? NoteTechnique.Vibrato : NoteTechnique.None;
        has |= TechniquesOfExactCurve(note);
        has |= note.IsPalmMute ? NoteTechnique.PalmMute : NoteTechnique.None;
        has |= note.IsLetRing ? NoteTechnique.LetRing : NoteTechnique.None;
        has |= note.IsStaccato ? NoteTechnique.Staccato : NoteTechnique.None;
        has |= note.Accentuated != AccentuationType.None ? NoteTechnique.Accent : NoteTechnique.None;
        has |= note.IsGhost ? NoteTechnique.Ghost : NoteTechnique.None;
        has |= note.IsDead ? NoteTechnique.Dead : NoteTechnique.None;
        has |= note.HarmonicType != HarmonicType.None ? NoteTechnique.Harmonic : NoteTechnique.None;
        has |= note.IsTieDestination ? NoteTechnique.Tie : NoteTechnique.None;
        // Accent covers all three kinds; a heavy accent and a tenuto also have a value of their own.
        has |= note.Accentuated == AccentuationType.Heavy ? NoteTechnique.HeavyAccent : NoteTechnique.None;
        has |= note.Accentuated == AccentuationType.Tenuto ? NoteTechnique.Tenuto : NoteTechnique.None;
        has |= note.IsTrill ? NoteTechnique.Trill : NoteTechnique.None;
        has |= note.IsLeftHandTapped ? NoteTechnique.LeftHandTap : NoteTechnique.None;
        has |= note.Ornament != NoteOrnament.None ? NoteTechnique.Ornament : NoteTechnique.None;
        return has;
    }

    /// <summary>
    /// What the note's exact pitch curve is (Bend and vibrato, or a curve drawn in the roll): a curve that swings is Vibrato and any other is Bend,
    /// as a Guitar Pro save writes it; a flat one is nothing. The marks are asked beside it.
    /// </summary>
    internal static NoteTechnique TechniquesOfExactCurve(Note note)
    {
        if (RollCurves.Of(note) is not { Source: RollCurveSource.Wheel } curve || curve.Kind == RollCurveKind.Flat)
        {
            return NoteTechnique.None;
        }

        return curve.Kind == RollCurveKind.Vibrato ? NoteTechnique.Vibrato : NoteTechnique.Bend;
    }

    private bool MatchesKeyswitch(Note note)
    {
        // A held part sounds as the first note of its tie, which alone carries the values.
        int? keyswitch = NotePerformances.Get(SkipRules.FirstOfTie(note))?.Keyswitch;
        bool presenceOk = HasKeyswitch is null || HasKeyswitch == (keyswitch is not null);
        return presenceOk && (Keyswitch is null || keyswitch == Keyswitch);
    }
}
