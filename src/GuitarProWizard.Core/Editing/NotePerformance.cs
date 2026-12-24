using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One point of a pitch-wheel curve: Tick counts from the start of the note, Value is the MIDI wheel position (-8192 to 8191,
/// 0 = centre). alphaTab's MIDI sets the wheel's full swing to 16 semitones, so 512 is one semitone.
/// </summary>
public sealed record PitchWheelPoint(int Tick, int Value);

/// <summary>
/// The exact MIDI values of one note that Guitar Pro's notation cannot hold. Every field is optional: a note without
/// values sounds exactly as before. Ticks are alphaTab ticks (a quarter note is 960). A Guitar Pro save rounds the
/// values (see SongSaver); MIDI saves and drags write them exactly.
/// </summary>
/// <param name="Velocity">MIDI velocity 1-127; null = the velocity that the note's dynamics give.</param>
/// <param name="OffsetTicks">How far the note starts after (positive) or before (negative) its place on the grid; 0 = on the grid.</param>
/// <param name="LengthTicks">How long the sound lasts, even past the next note; null = the note's own length.</param>
/// <param name="PitchWheel">Pitch-wheel points over the note, in time order; empty = no wheel movement.</param>
/// <param name="Keyswitch">MIDI note 0-127 played just before the note to pick a sample articulation; null = none.</param>
/// <param name="SwingTicks">The part of <paramref name="OffsetTicks"/> that Apply swing put on this note, so a new swing replaces just that; 0 = not swung.</param>
public sealed record NotePerformance(
    int? Velocity = null,
    int OffsetTicks = 0,
    int? LengthTicks = null,
    IReadOnlyList<PitchWheelPoint>? PitchWheel = null,
    int? Keyswitch = null,
    int SwingTicks = 0)
{
    public const int MinVelocity = 1;
    public const int MaxVelocity = 127;
    public const int MinWheel = -8192;
    public const int MaxWheel = 8191;
    public const int MaxKeyswitch = 127;

    /// <summary>The sentence for a velocity out of range, in words a player knows.</summary>
    public static readonly string VelocityWords = $"Velocity goes from {MinVelocity} (softest) to {MaxVelocity} (loudest).";

    /// <summary>The wheel points; never null.</summary>
    public IReadOnlyList<PitchWheelPoint> Wheel => PitchWheel ?? [];

    /// <summary>True when no value is set (such a record is never stored).</summary>
    public bool IsEmpty => Velocity is null && OffsetTicks == 0 && LengthTicks is null && Wheel.Count == 0 && Keyswitch is null && SwingTicks == 0;

    /// <summary>
    /// These values with a new delay in place of the old one, for a tool that does not add to the delay: another delay also ends what the note
    /// remembers of its swing.
    /// </summary>
    public NotePerformance WithOffset(int offsetTicks) => offsetTicks == OffsetTicks ? this : this with { OffsetTicks = offsetTicks, SwingTicks = 0 };

    /// <summary>"" when every value is in range, else the sentence that names the first value that is not.</summary>
    public string Problem()
    {
        if (Velocity is < MinVelocity or > MaxVelocity)
        {
            return VelocityWords;
        }

        if (LengthTicks is <= 0)
        {
            return "Sound length must be more than 0 ticks (960 = one beat).";
        }

        if (Keyswitch is < 0 or > MaxKeyswitch)
        {
            return $"A keyswitch is a MIDI note 0 to {MaxKeyswitch}.";
        }

        bool wheelOutOfRange = Wheel.Any(point => point.Tick < 0 || point.Value is < MinWheel or > MaxWheel);
        bool wheelOutOfOrder = Wheel.Zip(Wheel.Skip(1)).Any(pair => pair.Second.Tick < pair.First.Tick);
        return wheelOutOfRange || wheelOutOfOrder ? "Pitch-bend points need a position of 0 or more, a bend from -8192 (all the way down) to 8191 (all the way up), and time order." : "";
    }
}

/// <summary>
/// The one place that reads and writes the per-note MIDI values (<see cref="NotePerformance"/>). alphaTab's Note has no
/// room for them, so they live in a side table keyed by the note object (weak: a removed note frees its entry).
/// Rules for the code that changes them:
/// - Read with <see cref="Get"/>, write with <see cref="Set"/> (null or an empty record clears); nothing else touches the table.
/// - Undo: take a BeatSnapshot of the note's beat before <see cref="Set"/> and Restore it to undo; the snapshot copies the values.
/// - Copy, paste, cut and undo copy the values with the note (BeatSnapshot.Copy calls <see cref="CopyAll"/>); a command that
///   makes a new note out of an old one calls <see cref="Copy"/>; a command that keeps the same Note object needs nothing.
/// </summary>
public static class NotePerformances
{
    private sealed class Box(NotePerformance value)
    {
        public NotePerformance Value { get; } = value;
    }

    private static readonly ConditionalWeakTable<Note, Box> Table = [];

    /// <summary>The note's values, or null when it has none.</summary>
    public static NotePerformance? Get(Note note) => Table.TryGetValue(note, out var box) ? box.Value : null;

    /// <summary>Gives the note these values; null or an empty record takes them away. Out-of-range values throw (the tool checks them first with Problem).</summary>
    public static void Set(Note note, NotePerformance? value)
    {
        string problem = value?.Problem() ?? "";
        if (problem.Length > 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), problem);
        }

        Table.Remove(note);
        if (value is not null && !value.IsEmpty)
        {
            Table.Add(note, new Box(value));
        }
    }

    /// <summary>True when the note has any value.</summary>
    public static bool Has(Note note) => Table.TryGetValue(note, out _);

    /// <summary>
    /// What a Guitar Pro save would round, as the one sentence the save warns with, so the Editor can say it before the save (FR-O20); "" when no note has
    /// values. The song is as it was afterwards.
    /// </summary>
    public static string RoundingWarning(Score score)
    {
        var rounding = NotePerformanceRounding.Apply(score);
        try
        {
            return rounding.Warning;
        }
        finally
        {
            rounding.Restore();
        }
    }

    /// <summary>Copies the values note by note between two songs of the same notes in the same order (a song and its saved-and-read copy); nothing is copied when the note counts differ.</summary>
    internal static void CopyAll(Score source, Score target)
    {
        var sourceNotes = ScoreFacts.AllNotes(source).ToList();
        var targetNotes = ScoreFacts.AllNotes(target).ToList();
        if (sourceNotes.Count != targetNotes.Count)
        {
            return;
        }

        for (int index = 0; index < sourceNotes.Count; index++)
        {
            Copy(sourceNotes[index], targetNotes[index]);
        }
    }

    /// <summary>Gives <paramref name="target"/> the same values as <paramref name="source"/> (none when the source has none).</summary>
    public static void Copy(Note source, Note target) => Set(target, Get(source));

    /// <summary>Copies the values note by note between two beats with the same notes in the same order (a beat and its copy).</summary>
    internal static void CopyAll(Beat source, Beat target)
    {
        for (int index = 0; index < source.Notes.Count; index++)
        {
            Copy(source.Notes[index], target.Notes[index]);
        }
    }
}
