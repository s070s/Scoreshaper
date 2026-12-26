using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Audio;

/// <summary>
/// The unsure notes that leave the song they are listed in: a Guitar Pro file takes the marks of the notes it holds along;
/// a MIDI or MusicXML file and a paste cannot, so the musician is told.
/// </summary>
public static class UncheckedNotes
{
    /// <summary>How many notes the list still has to check; 0 for a song without a list.</summary>
    public static int CountIn(AudioCheck? check) => check is null || check.Checked ? 0 : check.UnsureNotes.Count;

    /// <summary>The sentence for a new "file" or for the "song" pasted into; "" when every note is checked.</summary>
    public static string Sentence(int count, string holder)
    {
        if (count == 0)
        {
            return "";
        }

        string notes = count == 1 ? "1 note in it is" : $"{count} notes in it are";
        return $"{notes} still unchecked, and this {holder} cannot show that. A run will use it.";
    }

    /// <summary>How many of the marked notes are among the selected ones.</summary>
    public static int CountAmong(Score score, AudioReview? review, IReadOnlyList<SelectedItem> items)
    {
        if (review is null)
        {
            return 0;
        }

        var places = items.ToLookup(item => item.Position);
        return review.UnsureNotes.Count(mark => AudioReview.FindNote(score, mark) is { } note
            && places[BeatPosition.Of(note.Beat)].Any(item => item.IsWholeBeat || item.NoteKey == Selection.NoteKey(note)));
    }

    /// <summary>
    /// The list for a file that holds only some of the song: <paramref name="renumber"/> gives a mark its place in that file (null when
    /// its track or bar is not there), and a mark whose note is not in the file goes.
    /// </summary>
    internal static AudioCheck? Carried(Score file, AudioCheck? check, Func<NoteMark, NoteMark?> renumber)
    {
        if (check is null || check.Checked)
        {
            return check;
        }

        var kept = check.UnsureNotes.Select(renumber).OfType<NoteMark>().Where(mark => AudioReview.FindNote(file, mark) is not null).ToList();
        return new AudioCheck(kept.Count == 0, kept);
    }
}
