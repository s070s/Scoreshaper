using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// One note as the piano roll sees it: a start and a length in ticks (a quarter note is 960), a pitch and, on a stringed staff, a string
/// (alphaTab's number, 1 = lowest). <see cref="Start"/> is the written start plus the exact timing offset; <see cref="WrittenTicks"/> is the whole
/// tie chain as written; <see cref="SoundTicks"/> is how long it sounds (<see cref="NoteLength.SoundTicks"/>). The two lengths differ only for a note
/// with its own sound length: to resize a note, change both. <see cref="Template"/> is a detached copy of the alphaTab note (techniques, effects,
/// its <see cref="NotePerformance"/>) from which the written notes are made again; a brand-new note gets a fresh <see cref="Note"/>.
/// </summary>
public sealed record PlacedNote(long Start, int WrittenTicks, int SoundTicks, int Pitch, int? StringNumber, Note Template)
{
    /// <summary>
    /// The pitch the <see cref="Template"/> itself plays; null for a fresh note, whose pitch is written from <see cref="Pitch"/>.
    /// When it differs from <see cref="Pitch"/> the note was moved to another pitch: fret or written pitch are worked out again.
    /// </summary>
    public int? TemplatePitch { get; init; }

    /// <summary>The note's own timing offset: <see cref="Start"/> minus where it is written. A strummed chord's notes share one written start.</summary>
    public int OffsetTicks { get; init; }

    /// <summary>Where the note is written (<see cref="Start"/> without its own offset): notes with the same written start are one beat.</summary>
    public long WrittenStart => Start - OffsetTicks;

    /// <summary>The pieces of the tie chain the note was read from (null when it was one note): each tied piece keeps its own bend, accent and release.</summary>
    internal IReadOnlyList<ChainPiece>? Pieces { get; init; }

    /// <summary>The effects of the beat the note was read from; they travel with the note when it moves. Null for a new note.</summary>
    internal BeatEffects? BeatEffects { get; init; }

    /// <summary>The tuplet group of the beat the note was read from (null = a plain beat or a new note). The layout keeps the note in it while the note still sits on whole places of it.</summary>
    internal TupletCell? Cell { get; init; }

    /// <summary>A brand-new note with the same written and sound length; a null string is chosen when it is written.</summary>
    public static PlacedNote New(long start, int ticks, int pitch, int? stringNumber = null) =>
        new(start, ticks, ticks, pitch, stringNumber, new Note());
}

/// <summary>One written piece of a tie chain: where it starts (ticks after the chain's first piece), a detached copy of its note and the effects of its beat.</summary>
internal sealed record ChainPiece(int RelativeStart, Note Template, BeatEffects Effects);

/// <summary>Where the first written note of a placed note is: its beat, and its <see cref="Selection.NoteKey"/> in that beat.</summary>
public sealed record PlacedResult(PlacedNote Note, BeatPosition Position, int NoteKey);

/// <summary>What <see cref="VoiceLayout.Write"/> did: Problem is the plain refusal sentence when Success is false, else "".</summary>
public sealed record LayoutWriteResult(bool Success, string Problem, IReadOnlyList<int> ChangedBars, IReadOnlyList<PlacedResult> Placed);
