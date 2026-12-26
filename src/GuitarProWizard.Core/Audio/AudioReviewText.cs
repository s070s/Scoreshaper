using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Audio;

/// <summary>The plain words of the check bar, the side panel and the files panel for songs made from audio (screen 06).</summary>
public static class AudioReviewText
{
    private const string WhoseChoice = "Made from audio: strings, frets and playing marks are ScoreShaper's choice, and chords and tempo come from the models.";

    /// <summary>What the bar says after the count: whose choice the song is, and what unchecked notes mean for runs.</summary>
    public const string BarExplanation = $"{WhoseChoice} Until all are checked the song stays out of runs.";

    public const string AllCheckedLine = "All notes are checked. Save the song and runs can use it.";

    // The Demo cannot save, so the checks never reach a run there.
    private const string DemoBarExplanation = $"{WhoseChoice} Saving your checks needs the full version.";

    private const string DemoAllCheckedLine = "All notes are checked. Saving them needs the full version.";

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
    public static string BarLine(int left, bool isDemo)
    {
        if (left == 0)
        {
            return isDemo ? DemoAllCheckedLine : AllCheckedLine;
        }

        string explanation = isDemo ? DemoBarExplanation : BarExplanation;
        return $"{CountLine(left)} {explanation}";
    }

    /// <summary>The small label of a song in the files panel: "12 to check"; "" when none is left.</summary>
    public static string FilesLabel(int left) => left == 0 ? "" : $"{left} to check";

    /// <summary>
    /// What was heard at a note to check. The mark's pitch is what the song has; a different pitch that another check heard is
    /// <see cref="NoteMark.HeardAsPitch"/> (the same pitch: not all checks heard it at this moment). A drum sound has no note name, so the words are general.
    /// A note without a string is a drum sound or a piano note (which has a note name): <paramref name="isPianoNote"/> says it is a piano note.
    /// </summary>
    public static string HeardLine(NoteMark mark, bool isPianoNote = false)
    {
        bool isDrum = mark.String == 0 && !isPianoNote;
        string heard = isDrum ? "one drum sound" : NoteNames.ToName(mark.Pitch);
        if (mark.HeardAsPitch != mark.Pitch)
        {
            string other = isDrum ? "a different one" : NoteNames.ToName(mark.HeardAsPitch);
            return $"Heard as {heard}, but another check heard {other}. Keep it, change it or delete it.";
        }

        if (mark.AfterBend)
        {
            return $"Heard as {heard} after a bend or slide, so it is not sure. Keep it, change it or delete it.";
        }

        return $"Heard as {heard}, but not all checks heard it at this moment. Keep it, change it or delete it.";
    }
}
