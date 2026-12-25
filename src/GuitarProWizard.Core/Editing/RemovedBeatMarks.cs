using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The text, chord name, lyrics and sound changes of a beat that Join takes out: they stand at a place in the bar, not on its notes, so the
/// beat that stays gets each one it does not have itself.
/// </summary>
internal static class RemovedBeatMarks
{
    /// <summary>Hands the marks over and returns one sentence for each that has no place.</summary>
    public static List<string> HandOver(Beat gone, Beat kept)
    {
        var lost = new List<string>();
        GiveText(gone, kept, lost);
        GiveChord(gone, kept, lost);
        GiveLyrics(gone, kept, lost);
        GiveSounds(gone, kept, lost);
        return lost;
    }

    private static void GiveText(Beat gone, Beat kept, List<string> lost)
    {
        if (string.IsNullOrEmpty(gone.Text) || gone.Text == kept.Text)
        {
            return;
        }

        if (string.IsNullOrEmpty(kept.Text))
        {
            kept.Text = gone.Text;
            return;
        }

        lost.Add($"The text \"{gone.Text}\" was removed with the joined note.");
    }

    private static void GiveChord(Beat gone, Beat kept, List<string> lost)
    {
        if (string.IsNullOrEmpty(gone.ChordId) || gone.ChordId == kept.ChordId)
        {
            return;
        }

        if (string.IsNullOrEmpty(kept.ChordId))
        {
            kept.ChordId = gone.ChordId;
            return;
        }

        lost.Add($"The chord name \"{gone.Chord?.Name}\" was removed with the joined note.");
    }

    private static void GiveLyrics(Beat gone, Beat kept, List<string> lost)
    {
        string words = WordsOf(gone);
        if (words.Length == 0 || words == WordsOf(kept))
        {
            return;
        }

        if (WordsOf(kept).Length == 0)
        {
            kept.Lyrics = [.. gone.Lyrics!];
            return;
        }

        lost.Add($"The lyrics \"{words}\" were removed with the joined note.");
    }

    private static string WordsOf(Beat beat) => string.Join(" ", (beat.Lyrics ?? []).Where(line => line.Length > 0));

    private static void GiveSounds(Beat gone, Beat kept, List<string> lost)
    {
        foreach (var change in gone.Automations)
        {
            var same = kept.Automations.FirstOrDefault(other => other.Type == change.Type);
            if (same is null)
            {
                kept.Automations.Add(change);
            }
            else if (same.Value != change.Value)
            {
                lost.Add(change.Type == AutomationType.Tempo
                    ? "A tempo change was removed with the joined note."
                    : "A sound change was removed with the joined note.");
            }
        }
    }
}
