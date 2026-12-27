using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The playing techniques and marks a roll note can carry, one bit each, so a set of them is one value (the "show only notes with a technique" choice, FR-Q31).
/// The composite names at the end stand for a family whose members exclude each other (one harmonic kind, one accent, one pick stroke, slap or pop).
/// </summary>
[Flags]
public enum RollMark
{
    None = 0,
    NaturalHarmonic = 1 << 0,
    ArtificialHarmonic = 1 << 1,
    PinchHarmonic = 1 << 2,
    TappedHarmonic = 1 << 3,
    Tapping = 1 << 4,
    Tremolo = 1 << 5,
    Trill = 1 << 6,
    Accent = 1 << 7,
    HeavyAccent = 1 << 8,
    Staccato = 1 << 9,
    PickDown = 1 << 10,
    PickUp = 1 << 11,
    Slap = 1 << 12,
    Pop = 1 << 13,
    PalmMute = 1 << 14,
    LetRing = 1 << 15,
    HammerOnPullOff = 1 << 16,
    Dead = 1 << 17,
    Slide = 1 << 18,
    Bend = 1 << 19,
    Vibrato = 1 << 20,
    SemiHarmonic = 1 << 21,
    FeedbackHarmonic = 1 << 22,
    PickScrapeUp = 1 << 23,
    PickScrapeDown = 1 << 24,
    Slash = 1 << 25,
    Keyswitch = 1 << 26,

    AnyHarmonic = NaturalHarmonic | ArtificialHarmonic | PinchHarmonic | TappedHarmonic | SemiHarmonic | FeedbackHarmonic,
    AnyAccent = Accent | HeavyAccent,
    AnyPickStroke = PickDown | PickUp,
    AnySlapPop = Slap | Pop,

    /// <summary>Every technique the roll knows, for "any technique".</summary>
    Any = (1 << 27) - 1,
}

/// <summary>Reads the marks of a note (FR-Q15 to Q25), their small letters in the painter and the words of the "show only" choice (FR-Q31), and the stretch of a chord (FR-Q34).</summary>
public static class RollMarks
{
    /// <summary>A chord is marked as a wide stretch when its fretted notes lie more than this many frets apart (FR-Q34).</summary>
    public const int DefaultWidestStretch = 5;

    /// <summary>The harmonic value of an artificial, pinch or tapped harmonic: it rings one octave (12 semitones) above the fretted note, the usual Guitar Pro value.</summary>
    public const int OctaveHarmonicValue = 12;

    /// <summary>The choice that shows every note as usual again.</summary>
    public const string NothingChoice = "Nothing (show every note as usual)";

    /// <summary>The choice that lights every note that carries any technique.</summary>
    public const string AnyChoice = "Any technique";

    private static readonly (RollMark Mark, string Letters)[] LetterTable =
    [
        (RollMark.NaturalHarmonic, "NH"),
        (RollMark.ArtificialHarmonic, "AH"),
        (RollMark.PinchHarmonic, "PH"),
        (RollMark.TappedHarmonic, "TH"),
        (RollMark.SemiHarmonic, "SH"),
        (RollMark.FeedbackHarmonic, "FH"),
        (RollMark.Tapping, "Tap"),
        (RollMark.Tremolo, "Trem"),
        (RollMark.Trill, "tr"),
        (RollMark.Accent, ">"),
        (RollMark.HeavyAccent, "^"),
        (RollMark.Staccato, "St"),
        (RollMark.PickDown, "Dn"),
        (RollMark.PickUp, "Up"),
        (RollMark.Slap, "Slap"),
        (RollMark.Pop, "Pop"),
        (RollMark.PickScrapeUp, "PS\u2191"),
        (RollMark.PickScrapeDown, "PS\u2193"),
        (RollMark.Slash, "/"),
        (RollMark.Keyswitch, "KS"),
    ];

    private static readonly (string Words, RollMark Mark)[] NamedMarks =
    [
        ("Natural harmonic", RollMark.NaturalHarmonic),
        ("Artificial harmonic", RollMark.ArtificialHarmonic),
        ("Pinch harmonic", RollMark.PinchHarmonic),
        ("Tapped harmonic", RollMark.TappedHarmonic),
        ("Semi harmonic", RollMark.SemiHarmonic),
        ("Feedback harmonic", RollMark.FeedbackHarmonic),
        ("Tapping", RollMark.Tapping),
        ("Tremolo picking", RollMark.Tremolo),
        ("Trill", RollMark.Trill),
        ("Accent", RollMark.Accent),
        ("Heavy accent", RollMark.HeavyAccent),
        ("Staccato", RollMark.Staccato),
        ("Down pick stroke", RollMark.PickDown),
        ("Up pick stroke", RollMark.PickUp),
        ("Slap", RollMark.Slap),
        ("Pop", RollMark.Pop),
        ("Palm mute", RollMark.PalmMute),
        ("Let ring", RollMark.LetRing),
        ("Hammer-on or pull-off", RollMark.HammerOnPullOff),
        ("Dead note", RollMark.Dead),
        ("Slide", RollMark.Slide),
        ("Bend", RollMark.Bend),
        ("Vibrato", RollMark.Vibrato),
    ];

    /// <summary>The words of the "show only" drop-down: any technique, each technique, then nothing.</summary>
    public static IReadOnlyList<string> ChoiceWords { get; } = [AnyChoice, .. NamedMarks.Select(entry => entry.Words), NothingChoice];

    /// <summary>The fixed keys of <see cref="ChoiceWords"/> that a settings file keeps: "any", the name of each mark, then "nothing".</summary>
    public static IReadOnlyList<string> ChoiceKeys { get; } = ["any", .. NamedMarks.Select(entry => entry.Mark.ToString()), "nothing"];

    /// <summary>The marks a "show only" choice stands for (None for nothing).</summary>
    public static RollMark FromChoice(string words)
    {
        if (words == AnyChoice)
        {
            return RollMark.Any;
        }

        return Array.Find(NamedMarks, entry => entry.Words == words).Mark;
    }

    /// <summary>Every technique and mark the note has, as read from the song (the beat's own marks count for each of its notes).</summary>
    public static RollMark Of(Note note)
    {
        var beat = note.Beat;
        var marks = HarmonicMarkOf(note.HarmonicType);
        marks |= beat.Tap ? RollMark.Tapping : RollMark.None;
        marks |= beat.IsTremolo ? RollMark.Tremolo : RollMark.None;
        marks |= note.IsTrill ? RollMark.Trill : RollMark.None;
        marks |= note.Accentuated switch
        {
            AccentuationType.Normal => RollMark.Accent,
            AccentuationType.Heavy => RollMark.HeavyAccent,
            _ => RollMark.None,
        };
        marks |= note.IsStaccato ? RollMark.Staccato : RollMark.None;
        marks |= beat.PickStroke switch
        {
            PickStroke.Down => RollMark.PickDown,
            PickStroke.Up => RollMark.PickUp,
            _ => RollMark.None,
        };
        marks |= beat.Slap ? RollMark.Slap : RollMark.None;
        marks |= beat.Pop ? RollMark.Pop : RollMark.None;
        marks |= note.IsPalmMute ? RollMark.PalmMute : RollMark.None;
        marks |= note.IsLetRing ? RollMark.LetRing : RollMark.None;
        marks |= note.IsHammerPullOrigin ? RollMark.HammerOnPullOff : RollMark.None;
        marks |= note.IsDead ? RollMark.Dead : RollMark.None;
        marks |= note.SlideInType != SlideInType.None || note.SlideOutType != SlideOutType.None ? RollMark.Slide : RollMark.None;
        marks |= note.SlideOutType switch
        {
            SlideOutType.PickSlideUp => RollMark.PickScrapeUp,
            SlideOutType.PickSlideDown => RollMark.PickScrapeDown,
            _ => RollMark.None,
        };
        marks |= note.HasBend ? RollMark.Bend : RollMark.None;
        marks |= note.Vibrato != VibratoType.None || beat.Vibrato != VibratoType.None ? RollMark.Vibrato : RollMark.None;
        var curve = NoteFilter.TechniquesOfExactCurve(note);
        marks |= (curve & NoteTechnique.Bend) != NoteTechnique.None ? RollMark.Bend : RollMark.None;
        marks |= (curve & NoteTechnique.Vibrato) != NoteTechnique.None ? RollMark.Vibrato : RollMark.None;
        marks |= beat.Slashed ? RollMark.Slash : RollMark.None;
        marks |= NotePerformances.Get(note)?.Keyswitch is not null ? RollMark.Keyswitch : RollMark.None;
        return marks;
    }

    /// <summary>The small letters the painter writes at a note for its harmonic, tapping, tremolo, trill, accent, staccato, pick stroke, slap, pop, pick scrape, slash and keyswitch marks.</summary>
    public static IEnumerable<string> LettersOf(RollMark marks) =>
        LetterTable.Where(entry => (marks & entry.Mark) != RollMark.None).Select(entry => entry.Letters);

    /// <summary>True when the note shows as lit while <paramref name="highlighted"/> is chosen: it carries one of those marks, or nothing is chosen.</summary>
    public static bool IsLit(RollMark highlighted, RollMark marks) => highlighted == RollMark.None || (marks & highlighted) != RollMark.None;

    /// <summary>
    /// How far apart the fretted notes of a chord lie, in frets: the highest fret less the lowest. Open strings and dead notes do not stretch the hand, and a
    /// single fretted note has no stretch, so those give 0 (FR-Q34).
    /// </summary>
    public static int FretSpanOf(Beat beat)
    {
        var frets = beat.Notes.Where(note => !note.IsDead && note.Fret > 0).Select(note => (int)note.Fret).ToList();
        return frets.Count < 2 ? 0 : frets.Max() - frets.Min();
    }

    private static RollMark HarmonicMarkOf(HarmonicType type) => type switch
    {
        HarmonicType.Natural => RollMark.NaturalHarmonic,
        HarmonicType.Artificial => RollMark.ArtificialHarmonic,
        HarmonicType.Pinch => RollMark.PinchHarmonic,
        HarmonicType.Tap => RollMark.TappedHarmonic,
        HarmonicType.Semi => RollMark.SemiHarmonic,
        HarmonicType.Feedback => RollMark.FeedbackHarmonic,
        _ => RollMark.None,
    };
}
