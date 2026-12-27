using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// One copied note: where it is written after the earliest written copied note (<paramref name="Offset"/>), its lengths and pitch, and a detached copy of the alphaTab note made at Copy time
/// (techniques, effects and exact values, <see cref="NotePerformance"/> included). The copy travels with the clipboard, so a note that was cut or
/// is pasted into another song keeps them too (BR-GB29, BR-GB50).
/// </summary>
public sealed record RollClipboardNote(long Offset, int WrittenTicks, int SoundTicks, int Pitch, Note Template)
{
    /// <summary>The note's own timing offset (a strummed chord's note): the note is written this many ticks before its sounding start.</summary>
    public int TimingOffset { get; init; }

    /// <summary>The tied pieces of the note and the marks of its beat, as a note read from the song has them (null for a made-up note).</summary>
    internal IReadOnlyList<ChainPiece>? Pieces { get; init; }

    internal BeatEffects? BeatEffects { get; init; }

    internal CopySource? CopiedFrom { get; init; }

    /// <summary>The tuplet group the note is copied with, kept only for a paste at the same place (move and copy to tracks).</summary>
    internal TupletCell? Cell { get; init; }
}

public static partial class RollOperations
{
    /// <summary>Copy (FR-E11): the selected notes of the edited voice with their offsets from the earliest written start; empty when no note is selected.</summary>
    public static IReadOnlyList<RollClipboardNote> Copy(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection) =>
        Copy(score, model, selection, out _);

    /// <summary>
    /// The copy, and the sentence about the grace notes it leaves out ("" when there are none): a grace note takes no written time, so it could not be pasted.
    /// </summary>
    public static IReadOnlyList<RollClipboardNote> Copy(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, out string skipped)
    {
        var selected = RollOperationSupport.SelectedNotes(score, model, selection);
        skipped = GraceNotesSentence(score, selected);
        return CopyNotes(score, model, [.. selected.Where(note => !note.IsGrace)], keepsTupletGroups: false);
    }

    private static string GraceNotesSentence(Score score, IEnumerable<RollNote> notes)
    {
        var report = new SkipReport();
        var graceBeats = notes.Where(note => note.IsGrace).Select(note => Selection.Find(score, note.Position)).OfType<Beat>().Distinct();
        foreach (var beat in graceBeats)
        {
            report.Add(beat, SkipReason.Grace);
        }

        return report.Sentence();
    }

    /// <summary>The copy of whole tuplet groups with their notes, to be written at the same time in another track.</summary>
    private static List<RollClipboardNote> CopyWithTupletGroups(Score score, RollModel model, IReadOnlyList<RollNote> notes) =>
        CopyNotes(score, model, notes, keepsTupletGroups: true);

    private static List<RollClipboardNote> CopyNotes(Score score, RollModel model, IReadOnlyList<RollNote> notes, bool keepsTupletGroups)
    {
        if (notes.Count == 0)
        {
            return [];
        }

        long earliest = notes.Min(note => note.WrittenStart);
        var copied = new List<RollClipboardNote>();
        foreach (var note in notes)
        {
            var beat = Selection.Find(score, note.Position);
            var first = beat is null ? null : Selection.NoteByKey(beat, note.NoteKey);
            if (first is null)
            {
                continue;
            }

            var cell = keepsTupletGroups && note.InTuplet ? TupletGroupOf(first.Beat, model.Time.BarStart(note.Position.Bar)) : null;
            copied.Add(CopyOf(first, note, note.WrittenStart - earliest) with { Cell = cell });
        }

        return copied;
    }

    /// <summary>The tuplet group of the beat, at its place in the song; null when the beat is in no whole group.</summary>
    private static TupletCell? TupletGroupOf(Beat beat, long barStart)
    {
        var cells = TupletCells.Read(beat.Voice.Beats.Select(other => (other, (long)other.DisplayStart)), out _);
        return cells.TryGetValue(beat, out var cell) ? cell with { Start = barStart + cell.Start } : null;
    }

    /// <summary>The copy of one note: the tied pieces come without their tuplet group, which belongs to the place they were read at.</summary>
    private static RollClipboardNote CopyOf(Note first, RollNote note, long offset)
    {
        var staff = first.Beat.Voice.Bar.Staff;
        var chain = SkipRules.TieOf(first);
        long chainStart = NoteCopies.StartOf(first.Beat);
        var drum = staff.IsPercussion ? ClipboardContent.DrumOf(first) : null;
        return new RollClipboardNote(offset, note.WrittenTicks, note.SoundTicks, note.Pitch, NoteCopies.Detach(chain))
        {
            TimingOffset = (int)(note.Start - note.WrittenStart),
            Pieces = chain.Select(piece => NoteCopies.Piece(piece, chainStart, cell: null)).ToList(),
            BeatEffects = BeatEffects.Of(first.Beat),
            CopiedFrom = new CopySource(StaffPitch.WritingOf(staff), drum) { Source = first, LeadsTo = LooseJoins.TargetOf(chain[^1]) },
        };
    }

    /// <summary>
    /// Paste (FR-E11): the copied notes placed by time from the tick on, every pitch moved by <paramref name="pitchShift"/> (null = none). A note over a
    /// bar line becomes tied notes (GL42, <see cref="VoiceLayout"/>), so a paste from a 4/4 bar into a 3/4 bar keeps every note's time. Refused when the
    /// notes would run past the end of the song, with the number of bars that are needed (GL17). Every note keeps the techniques and exact values of its
    /// copy, on this song or another; on a track of another kind it is written anew for that kind. A note that is there already at the same start (the
    /// same pitch, on strings also the same string) is not written again (<see cref="JoinEqualNotes"/>).
    /// </summary>
    public static RollOperationResult PasteAt(
        RollModel model, IReadOnlyList<RollClipboardNote> clipboardNotes, long tick, int? pitchShift = null, int stepTicks = 0, GridTuplet tripletGrid = default)
    {
        if (clipboardNotes.Count == 0)
        {
            return RollOperationResult.Refused("Nothing to paste. Copy notes first.");
        }

        if (tick < 0 || model.Time.BarCount == 0)
        {
            return RollOperationResult.Refused("Choose a place inside the song to paste at.");
        }

        long pastedEnd = tick + clipboardNotes.Max(note => note.Offset + note.WrittenTicks);
        // At the very end (the cursor behind the last note) the paste adds its bars, as the score's paste does there.
        bool startsAtEnd = tick == model.Time.SongEnd;
        if (pastedEnd > model.Time.SongEnd && !startsAtEnd)
        {
            return RollOperationResult.Refused(RollOperationSupport.PastSongEnd(model, pastedEnd));
        }

        int shift = pitchShift ?? 0;
        var outsideRange = clipboardNotes.FirstOrDefault(note => note.Pitch + shift is < 0 or > HighestPitch);
        if (outsideRange is not null)
        {
            return RollOperationResult.Refused($"The pasted notes would go outside the pitch range 0 to {HighestPitch}. Paste them lower or higher.");
        }

        if (model.Writing != NoteWriting.Drums && clipboardNotes.Any(note => note.CopiedFrom?.Writing == NoteWriting.Drums))
        {
            return RollOperationResult.Refused("Drum notes are drum sounds, not pitches: they cannot be pasted into a track that is not a drum track.");
        }

        var pasted = clipboardNotes.Select(note => PastedNote(note, tick, shift)).ToList();
        var removals = new List<SelectedItem>();
        var lengthened = new List<RollNoteChange>();
        int joined = JoinEqualNotes(model, pasted, removals, lengthened, VelocityOf, FretOf);
        if (pasted.Count == 0 && lengthened.Count == 0)
        {
            return RollOperationResult.Refused(NotesThereAlready) with { Joined = joined, IsAllThere = true };
        }

        var nothingChosen = new ChosenNotes([], new SkipReport(), "");
        var writtenPitches = pasted.Select(change => change.Pitch).ToList();
        var made = RollOperationSupport.Make(model, nothingChosen, removals, [.. pasted, .. lengthened], "Paste notes", stepTicks, tripletGrid, addsBarsAtEnd: startsAtEnd);
        return made with { Joined = joined, WrittenPitches = writtenPitches, Skipped = JoinedSentence(joined) };
    }

    /// <summary>How many notes were not written because the same note was there; "" when none.</summary>
    private static string JoinedSentence(int count) => count == 0
        ? ""
        : $"{count} {(count == 1 ? "note was" : "notes were")} not written twice, because the same note was there already.";

    /// <summary>
    /// A note that is there already, in the track or among the pasted notes, is not written again: the same pitch at the same start, and on a track
    /// with strings on the same string. The note that stays gets the longer length and the louder velocity. A note of the track that changes for this is
    /// put in <paramref name="removals"/> and <paramref name="lengthened"/>. Gives back how many notes were there already.
    /// </summary>
    private static int JoinEqualNotes(
        RollModel model, List<RollNoteChange> pasted, List<SelectedItem> removals, List<RollNoteChange> lengthened,
        Func<RollNoteChange, int> velocityOf, Func<RollNoteChange, int> fretOf)
    {
        int countBefore = pasted.Count;
        // With one pitch, the same fret is the same string.
        bool isStringed = model.Writing == NoteWriting.Strings;
        var standing = RollOperationSupport.EditedNotes(model).Where(note => !note.IsGrace)
            .ToLookup(note => (note.WrittenStart, note.Pitch, Fret: isStringed ? note.Fret ?? -1 : 0));
        var different = pasted.GroupBy(change => (WrittenStart: change.WrittenStart!.Value, change.Pitch, Fret: isStringed ? fretOf(change) : 0)).ToList();
        pasted.Clear();
        foreach (var equal in different)
        {
            var change = JoinedOf([.. equal], velocityOf);
            if (standing[equal.Key].FirstOrDefault() is { } there)
            {
                Lengthen(there, change, velocityOf(change), removals, lengthened);
                continue;
            }

            pasted.Add(change);
        }

        return countBefore - pasted.Count;
    }

    private static int VelocityOf(RollNoteChange change) => change.Velocity ?? VelocityNotes.Of(change.Template!);

    /// <summary>The fret a pasted note would have on the string it was copied from.</summary>
    private static int FretOf(RollNoteChange change) => (int)change.Template!.Fret + change.Pitch - change.TemplatePitch!.Value;

    /// <summary>Equal pasted notes as one: the first, with the longest length and the loudest velocity.</summary>
    private static RollNoteChange JoinedOf(List<RollNoteChange> equal, Func<RollNoteChange, int> velocityOf)
    {
        var first = equal[0];
        int loudest = equal.Max(velocityOf);
        return first with
        {
            WrittenTicks = equal.Max(change => change.WrittenTicks),
            SoundTicks = equal.Max(change => change.SoundTicks),
            Velocity = loudest > velocityOf(first) ? loudest : first.Velocity,
        };
    }

    private static void Lengthen(RollNote there, RollNoteChange pasted, int velocity, List<SelectedItem> removals, List<RollNoteChange> lengthened)
    {
        bool isLouder = velocity > there.Velocity;
        bool isLonger = pasted.WrittenTicks > there.WrittenTicks || pasted.SoundTicks > there.SoundTicks;
        if (!isLouder && !isLonger)
        {
            return;
        }

        removals.Add(there.Item);
        lengthened.Add(new RollNoteChange(
            there.Start, Math.Max(there.WrittenTicks, pasted.WrittenTicks), Math.Max(there.SoundTicks, pasted.SoundTicks), there.Pitch, there.Item,
            there.StringNumber, isLouder ? velocity : null, WrittenStart: there.WrittenStart)
        {
            MayStayHeld = true,
        });
    }

    private static RollNoteChange PastedNote(RollClipboardNote note, long tick, int shift) =>
        // A sound that would lie before the song starts with the song.
        new(Math.Max(0, tick + note.Offset + note.TimingOffset), note.WrittenTicks, note.SoundTicks, note.Pitch + shift, Template: note.Template, TemplatePitch: note.Pitch, WrittenStart: tick + note.Offset)
        {
            Pieces = note.Pieces,
            BeatEffects = note.BeatEffects,
            CopiedFrom = note.CopiedFrom,
            Cell = note.Cell,
        };
}
