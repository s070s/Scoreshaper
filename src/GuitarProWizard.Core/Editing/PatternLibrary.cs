using System.Text.Json.Serialization;
using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>The kinds of pattern the library holds; a generator that saves its settings names its own kind (any text of 1-40 letters).</summary>
public static class PatternKinds
{
    /// <summary>Notes and rests (a melodic or a drum pattern), see <see cref="PatternNotes"/>.</summary>
    public const string Notes = "notes";

    /// <summary>The settings of the Chord to arpeggio tool.</summary>
    public const string Arpeggio = "arpeggio";

    /// <summary>The settings of the Chord to strum tool.</summary>
    public const string Strum = "strum";

    /// <summary>The settings of the Random pattern tool.</summary>
    public const string Random = "random";

    /// <summary>The settings of the Euclidean pattern tool.</summary>
    public const string Euclid = "euclid";

    /// <summary>The settings of the Ostinato tool.</summary>
    public const string Ostinato = "ostinato";

    /// <summary>The settings of the Polymeter tool.</summary>
    public const string Polymeter = "polymeter";

    /// <summary>The settings of the Polyrhythm tool.</summary>
    public const string Polyrhythm = "polyrhythm";

    /// <summary>The settings of the Chord progression tool.</summary>
    public const string Progression = "progression";
}

/// <summary>A step that is written as a note of a tuplet (<c>Numerator</c> notes in the time of <c>Denominator</c>): the written length of the note in ticks (480 = an eighth note).</summary>
public sealed record StepTuplet(int Numerator, int Denominator, int WrittenTicks);

/// <summary>
/// The marks of one note of a step, found by its pitch: the drum's own id when it is not the number it plays (a rim shot), its exact velocity and how it is played.
/// For a note on a string also the string, counted from the highest one (1), and that string's open pitch with the capo counted in.
/// Only what a note has is written to the library file.
/// </summary>
public sealed record StepNote(
    int Pitch,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Drum = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Velocity = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Ghost = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] AccentuationType Accent = AccentuationType.None,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Muted = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool PalmMute = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool LetRing = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Staccato = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? StringFromHighest = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? OpenPitch = null);

/// <summary>
/// One sounding step of a note pattern: where it starts and how long it sounds (ticks, a quarter note is 960), the sounding MIDI pitches (a drum sound number for drums),
/// its velocity (null = the track's own) and, for a note of a tuplet, how it is written (then the length is the whole number of ticks nearest to its real length).
/// A rest inside a tuplet is a step too, with no pitches. The loudness mark of the beat (null = that of the place it goes to) and the marks of single notes are
/// there only when the music they were saved from has them, so older files and versions read a pattern as before.
/// </summary>
public sealed record PatternStep(int Start, int Length, IReadOnlyList<int> Pitches, int? Velocity = null, StepTuplet? Tuplet = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DynamicValue? Loudness = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<StepNote>? Entries = null)
{
    /// <summary>The marks of the note with this pitch, or null when the step keeps none for it.</summary>
    public StepNote? EntryFor(int pitch) => Entries?.FirstOrDefault(entry => entry.Pitch == pitch);

    /// <summary>The marks of the note at this place of <see cref="Pitches"/>: of two notes with one pitch (two strings) the second has the second entry.</summary>
    public StepNote? EntryAt(int index)
    {
        int pitch = Pitches[index];
        int earlierSame = Pitches.Take(index).Count(earlier => earlier == pitch);
        return Entries?.Where(entry => entry.Pitch == pitch).ElementAtOrDefault(earlierSame);
    }

    /// <summary>The step with every pitch moved; the marks of a note move with its pitch.</summary>
    public PatternStep Moved(Func<int, int> move) => this with
    {
        Pitches = [.. Pitches.Select(move)],
        Entries = Entries?.Select(entry => entry with { Pitch = move(entry.Pitch) }).ToList(),
    };
}

/// <summary>
/// The notes of a pattern: its length in ticks, whether it is a drum pattern, the scale and root it was written in (so it can be moved into the
/// key of another song, degree by degree), and its steps in time order. Time between steps is rest.
/// </summary>
public sealed record PatternNotes(int LengthTicks, bool IsDrum, int Root, string Scale, IReadOnlyList<PatternStep> Steps);

/// <summary>
/// One pattern of the library: a name, the folder it is filed in ("" = none), its kind (<see cref="PatternKinds"/>), the settings of the tool that
/// made it (plain text values by field key, empty when it has none) and, for a note pattern, its notes. Built-in patterns live in the folder
/// <see cref="BuiltInFolder"/> and are never stored in the person's file.
/// </summary>
public sealed record LibraryPattern(string Name, string Folder, string Kind, IReadOnlyDictionary<string, string> Settings, PatternNotes? Notes = null)
{
    /// <summary>The folder of the patterns ScoreShaper ships; a person's pattern cannot go there.</summary>
    public const string BuiltInFolder = "Built-in";

    public const int LongestName = 40;
    public const int LongestPattern = 61440; // 16 bars of 4/4
    public const int MostSteps = 1024;

    public bool IsBuiltIn => Folder == BuiltInFolder;

    /// <summary>"" when the pattern can be stored, else the sentence that names the first thing that is wrong.</summary>
    public string Problem()
    {
        if (Name.Trim().Length is 0 or > LongestName)
        {
            return $"Give the pattern a name of 1 to {LongestName} letters.";
        }

        if (Folder.Trim().Length > LongestName || Kind.Trim().Length is 0 or > LongestName)
        {
            return $"A folder or kind name is 0 to {LongestName} letters.";
        }

        if ((Kind == PatternKinds.Notes) != (Notes is not null))
        {
            return Kind == PatternKinds.Notes ? "A note pattern needs its notes." : "Only a note pattern holds notes.";
        }

        return Notes is null ? "" : NotesProblem(Notes);
    }

    private static string NotesProblem(PatternNotes notes)
    {
        if (notes.LengthTicks > LongestPattern)
        {
            return "The pattern is too long. It can last as long as 16 bars of 4/4.";
        }

        // A rest inside a tuplet is a step without pitches; only the steps with notes count as notes.
        int noteSteps = notes.Steps.Count(step => step.Pitches.Count > 0);
        if (noteSteps > MostSteps)
        {
            return $"The pattern has too many notes. It can hold at most {MostSteps} beats with notes.";
        }

        if (notes.LengthTicks <= 0 || noteSteps == 0)
        {
            return "A pattern needs at least one note.";
        }

        if (notes.Root is < 0 or > 11 || ScaleCatalog.Find(notes.Scale) is null)
        {
            return "The pattern's scale or root note is not known.";
        }

        int previousStart = -1;
        foreach (var step in notes.Steps)
        {
            bool fits = step.Start > previousStart && step.Length > 0 && step.Start + step.Length <= notes.LengthTicks;
            bool pitchesGood = (step.Pitches.Count > 0 || step.Tuplet is not null) && step.Pitches.All(pitch => pitch is >= 0 and <= 127);
            bool velocityGood = step.Velocity is null or (>= NotePerformance.MinVelocity and <= NotePerformance.MaxVelocity);
            if (!fits || !pitchesGood || !velocityGood)
            {
                return "A pattern's notes must start one after the other, inside its length, with MIDI pitches 0 (lowest) to 127 (highest) and a velocity from 1 (softest) to 127 (loudest).";
            }

            if (!AreMarksGood(step))
            {
                return "A pattern's loudness marks and note marks must be ones ScoreShaper knows.";
            }

            previousStart = step.Start;
        }

        return "";
    }

    // The library file can be edited by hand, so what it says about the marks is checked too.
    private static bool AreMarksGood(PatternStep step)
    {
        bool isLoudnessGood = step.Loudness is not { } loudness || Enum.IsDefined(loudness);
        bool areEntriesGood = step.Entries is null || step.Entries.All(entry => entry is not null && Enum.IsDefined(entry.Accent)
            && entry.Velocity is null or (>= NotePerformance.MinVelocity and <= NotePerformance.MaxVelocity)
            && entry.StringFromHighest is null or >= 1 && entry.OpenPitch is null or (>= 0 and <= 127));
        return isLoudnessGood && areEntriesGood;
    }
}
