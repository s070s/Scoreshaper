using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// One copied note: where it starts after the earliest copied note, its lengths and pitch, and a detached copy of the alphaTab note made at Copy time
/// (techniques, effects and exact values, <see cref="NotePerformance"/> included). The copy travels with the clipboard, so a note that was cut or
/// is pasted into another song keeps them too (BR-GB29, BR-GB50).
/// </summary>
public sealed record RollClipboardNote(long Offset, int WrittenTicks, int SoundTicks, int Pitch, Note Template)
{
    /// <summary>The note's own timing offset (a strummed chord's note): the note is written this many ticks before its sounding start.</summary>
    public int TimingOffset { get; init; }
}

public static partial class RollOperations
{
    /// <summary>Copy (FR-E11): the selected notes of the edited voice with their offsets from the earliest start; empty when no note is selected.</summary>
    public static IReadOnlyList<RollClipboardNote> Copy(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection)
    {
        var notes = RollOperationSupport.SelectedNotes(score, model, selection);
        if (notes.Count == 0)
        {
            return [];
        }

        long earliest = notes.Min(note => note.Start);
        var copied = new List<RollClipboardNote>();
        foreach (var note in notes)
        {
            var beat = Selection.Find(score, note.Position);
            var first = beat is null ? null : Selection.NoteByKey(beat, note.NoteKey);
            if (first is null)
            {
                continue;
            }

            var template = NoteCopies.Detach(first, SkipRules.TieOf(first)[^1]);
            copied.Add(new RollClipboardNote(note.Start - earliest, note.WrittenTicks, note.SoundTicks, note.Pitch, template) { TimingOffset = (int)(note.Start - note.WrittenStart) });
        }

        return copied;
    }

    /// <summary>
    /// Paste (FR-E11): the copied notes placed by time from the tick on, every pitch moved by <paramref name="pitchShift"/> (null = none). A note over a
    /// bar line becomes tied notes (GL42, <see cref="VoiceLayout"/>), so a paste from a 4/4 bar into a 3/4 bar keeps every note's time. Refused when the
    /// notes would run past the end of the song, with the number of bars that are needed (GL17). Every note keeps the techniques and exact values of its
    /// copy, on this song or another.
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

        long pastedEnd = tick + clipboardNotes.Max(note => note.Offset + RollOperationSupport.ReachTicks(note.WrittenTicks, note.SoundTicks));
        if (pastedEnd > model.Time.SongEnd)
        {
            return RollOperationResult.Refused(RollOperationSupport.PastSongEnd(model, pastedEnd));
        }

        int shift = pitchShift ?? 0;
        var outsideRange = clipboardNotes.FirstOrDefault(note => note.Pitch + shift is < 0 or > HighestPitch);
        if (outsideRange is not null)
        {
            return RollOperationResult.Refused($"The pasted notes would go outside the pitch range 0 to {HighestPitch}. Paste them lower or higher.");
        }

        var pasted = clipboardNotes.Select(note => PastedNote(note, tick, shift)).ToList();
        var nothingChosen = new ChosenNotes([], new SkipReport(), "");
        return RollOperationSupport.Make(model, nothingChosen, [], pasted, "Paste notes", stepTicks, tripletGrid);
    }

    private static RollNoteChange PastedNote(RollClipboardNote note, long tick, int shift) =>
        new(tick + note.Offset, note.WrittenTicks, note.SoundTicks, note.Pitch + shift, Template: note.Template, TemplatePitch: note.Pitch, WrittenStart: tick + note.Offset - note.TimingOffset);
}
