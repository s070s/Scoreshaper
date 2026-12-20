using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Audio;

/// <summary>The plain words of the check bar, the side panel and the files panel for songs made from audio (screen 06).</summary>
public static class AudioReviewText
{
    /// <summary>What the bar says after the count: whose choice the song is, and what unchecked notes mean for runs.</summary>
    public const string BarExplanation = "Made from audio: strings, frets and playing marks are ScoreShaper's choice, and chords and tempo come from the models. Until all are checked the song stays out of runs.";

    public const string AllCheckedLine = "All notes are checked. Save the song and runs can use it.";

    public const string BarsRefusal = "Bars cannot be added or deleted while notes are still to check. Check them or accept them first.";

    /// <summary>"12 notes to check." (the bold start of the bar), or "" when none is left.</summary>
    public static string CountLine(int left)
    {
        if (left == 0)
        {
            return "";
        }

        return $"{Counts.Of(left, "note")} to check.";
    }

    /// <summary>The whole text of the check bar: the count ("12 notes to check.") and what it means; once none is left, that all are checked.</summary>
    public static string BarLine(int left) => left == 0 ? AllCheckedLine : $"{CountLine(left)} {BarExplanation}";

    /// <summary>The small label of a song in the files panel: "12 to check"; "" when none is left.</summary>
    public static string FilesLabel(int left) => left == 0 ? "" : $"{left} to check";

    /// <summary>
    /// What the two checks heard at a note. The mark's pitch is what the first check heard (and the song has); the second check's pitch
    /// is <see cref="NoteMark.HeardAsPitch"/>. A drum sound has no note name, so the words are general.
    /// A note without a string is a drum sound or a piano note (which has a note name): <paramref name="isPianoNote"/> says it is a piano note.
    /// </summary>
    public static string HeardLine(NoteMark mark, bool isPianoNote = false)
    {
        bool isDrum = mark.String == 0 && !isPianoNote;
        string heard = isDrum ? "one drum sound" : NoteNames.ToName(mark.Pitch);
        if (mark.HeardAsPitch != mark.Pitch)
        {
            string second = isDrum ? "another" : NoteNames.ToName(mark.HeardAsPitch);
            return $"Heard as {heard}, but the second check heard {second}. Keep it, change it or delete it.";
        }

        if (mark.AfterBend)
        {
            return $"Heard as {heard} after a bend or slide, so it is not sure. Keep it, change it or delete it.";
        }

        return $"Heard as {heard}, but the second check did not hear it. Keep it, change it or delete it.";
    }
}
