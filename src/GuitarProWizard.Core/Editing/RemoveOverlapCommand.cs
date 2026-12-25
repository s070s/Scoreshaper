using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Remove overlapping Notes: no selected note rings past the start of the next note of its staff (any voice). A longer sound (the note's MIDI sound
/// length above its written length) is cut at the next note's start, never below the written length, and cleared when that leaves the written
/// length; Let ring is switched off on the selected notes, on every part of a held one, and the line goes from the page. Written notation, pitches and rests stay as they are. Choices where the task left room:
/// - Notes of the same pitch in two voices that sound at once cannot be merged into one note without changing the music, so they are left and
///   named in the message ("bar 2, bar 3") instead.
/// - A note tied from another note is left (its origin carries the whole sound).
/// Nothing is written when no selected note changes. Undo puts every note's earlier values and Let ring back.
/// </summary>
public sealed class RemoveOverlapCommand(IReadOnlyList<SelectedItem> items) : IEditCommand, ICarriesMarks
{
    private const int MostNamed = 5;

    private readonly PerformanceChanges changes = new();
    private readonly List<Note> letRingCleared = [];

    public string Description => "Remove overlapping notes";

    public EditResult Apply(Score score)
    {
        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        changes.Clear();
        letRingCleared.Clear();
        var onsets = new NoteOnsets();
        foreach (var note in notes.Where(NoteLength.StartsSound))
        {
            ShortenSound(note, onsets);
        }

        letRingCleared.AddRange(LetRingAndPalmMute.TakeLetRingOff(notes.SelectMany(SkipRules.TieOf)));
        FinishLetRingBars();

        string samePitch = SamePitchSentence(notes);
        var changedBars = changes.Bars.Union(letRingCleared.Select(note => (int)note.Beat.Voice.Bar.Index)).Order().ToList();
        if (changedBars.Count == 0)
        {
            return EditResult.Refused(samePitch.Length > 0 ? samePitch : "No selected note rings past the next note.");
        }

        var result = EditResult.Done(changedBars);
        return samePitch.Length > 0 ? result with { Message = samePitch } : result;
    }

    public void Undo(Score score)
    {
        changes.Undo();
        foreach (var note in letRingCleared)
        {
            note.IsLetRing = true;
        }

        FinishLetRingBars();
    }

    /// <summary>Works the line of the beats and rests out again from the notes.</summary>
    private void FinishLetRingBars()
    {
        var bars = letRingCleared.Select(note => note.Beat.Voice.Bar).Distinct().ToList();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
    }

    /// <summary>Cuts a longer sound at the next note's start, but never below the written length.</summary>
    private void ShortenSound(Note note, NoteOnsets onsets)
    {
        var now = NotePerformances.Get(note);
        int written = NoteLength.WrittenTicks(note);
        if (now?.LengthTicks is not { } length || length <= written)
        {
            return;
        }

        int cut = onsets.TicksToNext(note) is { } room ? Math.Min(length, room) : length;
        changes.Write(note, now with { LengthTicks = NoteLength.StoredTicks(note, Math.Max(cut, written)) });
    }

    /// <summary>"Left as they are (the same pitch in two voices at once): bar 2, bar 3." Or "" when there is none.</summary>
    private static string SamePitchSentence(IReadOnlyList<Note> notes)
    {
        var bars = notes.Where(HasSamePitchInAnotherVoice).Select(note => (int)note.Beat.Voice.Bar.Index + 1).Distinct().Order().ToList();
        if (bars.Count == 0)
        {
            return "";
        }

        string named = string.Join(", ", bars.Take(MostNamed).Select(bar => $"bar {bar}"));
        string more = bars.Count > MostNamed ? $" and {bars.Count - MostNamed} more" : "";
        return $"Left as {(bars.Count == 1 ? "it is" : "they are")} (the same pitch in two voices at once): {named}{more}.";
    }

    private static bool HasSamePitchInAnotherVoice(Note note)
    {
        var beat = note.Beat;
        double start = beat.PlaybackStart;
        double end = start + beat.DisplayDuration;
        return beat.Voice.Bar.Voices.Where(voice => voice != beat.Voice).SelectMany(voice => voice.Beats)
            .Where(other => other.PlaybackStart < end && other.PlaybackStart + other.DisplayDuration > start)
            .SelectMany(other => other.Notes).Any(other => other.RealValue == note.RealValue);
    }
}
