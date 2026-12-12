using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// One copied note: where it starts after the earliest copied note, its lengths and pitch, and the note it was copied from. On the same song the
/// source tells the paste which note to take its techniques and exact values from (BR-GB29); a note copied into another song has no source there
/// and keeps pitch and timing only (BR-GB50 says exact values travel, which needs the clipboard to carry the notes themselves).
/// </summary>
public sealed record RollClipboardNote(long Offset, int WrittenTicks, int SoundTicks, int Pitch, SelectedItem? Source);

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
        return [.. notes.Select(note => new RollClipboardNote(note.Start - earliest, note.WrittenTicks, note.SoundTicks, note.Pitch, note.Item))];
    }

    /// <summary>
    /// Paste (FR-E11): the copied notes placed by time from the tick on, every pitch moved by <paramref name="pitchShift"/> (null = none). A note over a
    /// bar line becomes tied notes (GL42, <see cref="VoiceLayout"/>), so a paste from a 4/4 bar into a 3/4 bar keeps every note's time. Refused when the
    /// notes would run past the end of the song, with the number of bars that are needed (GL17). On another song (<paramref name="isSameSong"/> false)
    /// the notes are new notes with the copied pitch and timing.
    /// </summary>
    public static RollOperationResult PasteAt(
        RollModel model, IReadOnlyList<RollClipboardNote> clipboardNotes, long tick, int? pitchShift = null, bool isSameSong = true, int stepTicks = 0, bool tripletGrid = false)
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

        var pasted = clipboardNotes.Select(note => PastedNote(model, note, tick, shift, isSameSong)).ToList();
        var nothingChosen = new ChosenNotes([], new SkipReport(), "");
        return RollOperationSupport.Make(model, nothingChosen, [], pasted, "Paste notes", stepTicks, tripletGrid);
    }

    private static RollNoteChange PastedNote(RollModel model, RollClipboardNote note, long tick, int shift, bool isSameSong)
    {
        var source = isSameSong && note.Source is not null ? SourceOf(model, note) : null;
        return new RollNoteChange(tick + note.Offset, note.WrittenTicks, note.SoundTicks, note.Pitch + shift, source);
    }

    /// <summary>The copied note's source when that note is still there in the edited voice and still the same note (pitch and lengths); else null (a cut note is gone).</summary>
    private static SelectedItem? SourceOf(RollModel model, RollClipboardNote note)
    {
        var source = model.Find(note.Source!);
        bool isSame = source is not null && !source.IsFaint && source.Voice == model.EditedVoice
            && source.Pitch == note.Pitch && source.WrittenTicks == note.WrittenTicks && source.SoundTicks == note.SoundTicks;
        return isSame ? source!.Item : null;
    }
}
