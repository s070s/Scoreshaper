using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// One note as the piano roll sees it. A chain of tied notes is one RollNote, addressed by its first note, so
/// <see cref="Position"/> and <see cref="NoteKey"/> are the address of that note in the Editor's selection (<see cref="SelectedItem"/>).
/// Ticks are alphaTab ticks (a quarter note is 960).
/// </summary>
/// <param name="Position">The beat of the first note of the chain.</param>
/// <param name="NoteKey">Which note of the chord: the string number on a stringed staff, else the pitch.</param>
/// <param name="Pitch">The sounding MIDI pitch (capo and tuning included); the drum sound number on a drum staff.</param>
/// <param name="Start">Where the note sounds: the written start plus its exact timing offset.</param>
/// <param name="WrittenStart">Where the note is written, on the grid.</param>
/// <param name="WrittenTicks">The written length of the whole tie chain.</param>
/// <param name="SoundTicks">How long the note sounds (the exact MIDI length, else the written length).</param>
/// <param name="Velocity">The exact MIDI velocity, else the one the note's dynamics give.</param>
/// <param name="IsFaint">True for a voice other than the edited one: drawn faintly and not edited.</param>
public sealed record RollNote(
    BeatPosition Position,
    int NoteKey,
    int Pitch,
    long Start,
    long WrittenStart,
    int WrittenTicks,
    int SoundTicks,
    int Velocity,
    int? StringNumber,
    int? Fret,
    int Voice,
    bool IsFaint,
    bool IsTiedChain,
    bool InTuplet,
    bool IsGrace,
    bool IsDead,
    bool IsGhost,
    bool IsHarmonic,
    bool HasBend,
    bool HasVibrato)
{
    /// <summary>True for a muted note on a string (x): it has no pitch, so no change of pitch moves it. A muted drum hit is still a hit on its drum.</summary>
    public bool IsMuted => IsDead && StringNumber is not null;

    /// <summary>The selection item that addresses this note.</summary>
    public SelectedItem Item => new(Position, NoteKey);

    /// <summary>A faint copy in a bar that repeats the bars before it; its address is that of the note it copies.</summary>
    public bool IsRepeated { get; init; }

    /// <summary>For a grace note: the written start of its main note, which the painter keeps it left of.</summary>
    public long MainStart { get; init; }

    /// <summary>For a grace note: how many more grace notes stand between it and its main note.</summary>
    public int GracesAfter { get; init; }

    /// <summary>How far the pitch lies above what the track's range asks about (<see cref="TrackRanges.HarmonicLift"/>).</summary>
    public int HarmonicLift { get; init; }

    /// <summary>Palm mute (FR-Q12), shown as "PM".</summary>
    public bool IsPalmMute { get; init; }

    /// <summary>Let ring (FR-Q13), shown as "LR".</summary>
    public bool IsLetRing { get; init; }

    /// <summary>The bar of the last written part of the note, where a hammer-on or slide leaves from.</summary>
    public int LastPartBar { get; init; }

    /// <summary>The note starts a hammer-on or pull-off to the next note on its string (FR-Q09), shown as "H".</summary>
    public bool IsHammerPullOrigin { get; init; }

    /// <summary>The slide into the note (FR-Q10); a short ramp before it (BR-GC31).</summary>
    public SlideInType SlideIn { get; init; }

    /// <summary>The slide out of the note (FR-Q10).</summary>
    public SlideOutType SlideOut { get; init; }

    /// <summary>
    /// For a let-ring note: how long from <see cref="Start"/> it really rings, to the next note on its string or the end of its bar (BR-GB33); 0 when
    /// it does not ring longer than <see cref="SoundTicks"/>. Only drawn: the song and every edit keep using <see cref="SoundTicks"/>.
    /// </summary>
    public int RingTicks { get; init; }

    /// <summary>How many strokes the roll of a drum hit has (FR-R11): the tremolo marks of its beat, 1 to 3; 0 for no roll and on a staff that is not a drum staff.</summary>
    public int RollStrokes { get; init; }

    /// <summary>The pitch curve of the note (FR-F01): its exact wheel, Guitar Pro bend, whammy bar or vibrato mark; null when it has none.</summary>
    public RollCurve? Curve { get; init; }

    /// <summary>Every playing technique and mark the note has (FR-Q15 to Q25); drawn as small letters and used by "show only notes with a technique" (FR-Q31).</summary>
    public RollMark Marks { get; init; }

    /// <summary>How many frets apart the fretted notes of the note's chord lie (0 for a single note); a chord wider than the roll's widest stretch is marked (FR-Q34).</summary>
    public int FretSpan { get; init; }

    /// <summary>Reads the note; <paramref name="barStart"/> is the tick where its bar starts.</summary>
    internal static RollNote Of(Note note, long barStart, int editedVoice)
    {
        var beat = note.Beat;
        var performance = NotePerformances.Get(note);
        bool isStringed = beat.Voice.Bar.Staff.IsStringed;
        long writtenStart = barStart + (long)Math.Round(TupletTime.StartInBar(beat));
        var position = BeatPosition.Of(beat);
        bool isGrace = beat.GraceType != GraceType.None;
        int soundTicks = isGrace ? (int)Math.Round(beat.PlaybackDuration) : NoteLength.SoundTicks(note);
        long soundStart = isGrace ? GraceStart(beat, barStart) : writtenStart + (performance?.OffsetTicks ?? 0);
        // The roll draws a tie as one note, so it shows the marks of every part. A hammer-on or slide is on the last part (old files often have it on the first).
        var parts = note.TieDestination is null ? [note] : SkipRules.TieOf(note);
        var slidingOut = parts.LastOrDefault(part => part.SlideOutType != SlideOutType.None);
        return new RollNote(
            position,
            Selection.NoteKey(note),
            MusicReader.SoundingPitch(note),
            soundStart,
            writtenStart,
            NoteLength.WrittenTicks(note),
            soundTicks,
            VelocityNotes.Of(note),
            isStringed ? (int)note.String : null,
            isStringed ? (int)note.Fret : null,
            position.Voice,
            position.Voice != editedVoice,
            note.TieDestination is not null,
            beat.HasTuplet,
            isGrace,
            note.IsDead,
            note.IsGhost,
            note.HarmonicType != HarmonicType.None,
            parts.Any(part => part.HasBend),
            parts.Any(part => part.Vibrato != VibratoType.None))
        {
            MainStart = isGrace ? MainStartOf(beat, barStart) : soundStart,
            GracesAfter = isGrace ? GracesAfterOf(beat) : 0,
            IsPalmMute = note.IsPalmMute,
            HarmonicLift = TrackRanges.HarmonicLift(note),
            IsLetRing = note.IsLetRing,
            IsHammerPullOrigin = parts.Any(part => part.IsHammerPullOrigin),
            SlideIn = note.SlideInType,
            SlideOut = slidingOut?.SlideOutType ?? SlideOutType.None,
            LastPartBar = (int)parts[^1].Beat.Voice.Bar.Index,
            RingTicks = isStringed ? RingTicksOf(note, soundStart, soundTicks) : 0,
            Curve = RollCurves.OfTie(note),
            Marks = parts.Aggregate(RollMark.None, (marks, part) => marks | RollMarks.Of(part)),
            FretSpan = isStringed ? RollMarks.FretSpanOf(beat) : 0,
            RollStrokes = beat.Voice.Bar.Staff.IsPercussion && beat.TremoloPicking is { } roll ? (int)roll.Marks : 0,
        };
    }

    /// <summary>Where the main note of a grace beat is written: the first beat after it that is no grace beat.</summary>
    private static long MainStartOf(Beat grace, long barStart)
    {
        var main = grace.NextBeat;
        while (main is not null && main.GraceType != GraceType.None)
        {
            main = main.NextBeat;
        }

        return main is null || main.Voice.Bar != grace.Voice.Bar ? barStart : barStart + (long)Math.Round(TupletTime.StartInBar(main));
    }

    private static int GracesAfterOf(Beat grace)
    {
        int count = 0;
        for (var next = grace.NextBeat; next is not null && next.GraceType != GraceType.None; next = next.NextBeat)
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// Where a grace note sounds (FR-H19): its own short stretch, which alphaTab puts just before the main note (a grace note takes no written time, its beat has
    /// a written length of 0). Never before the song's first tick.
    /// </summary>
    private static long GraceStart(Beat beat, long barStart) => Math.Max(0, barStart + (long)Math.Round(beat.PlaybackStart));

    /// <summary>A let-ring note rings until the next note on its string starts (looked for from the last piece of its tie chain), else to the end of that piece's bar.</summary>
    private static int RingTicksOf(Note first, long soundStart, int soundTicks)
    {
        if (!first.IsLetRing)
        {
            return 0;
        }

        var last = first;
        while (last.TieDestination is { } next)
        {
            last = next;
        }

        var after = Note.NextNoteOnSameLine(last);
        var masterBar = last.Beat.Voice.Bar.MasterBar;
        double stop = after is null ? masterBar.Start + masterBar.CalculateDuration() : after.Beat.Voice.Bar.MasterBar.Start + after.Beat.DisplayStart;
        int ring = (int)Math.Round(stop - soundStart);
        return ring > soundTicks ? ring : 0;
    }
}
