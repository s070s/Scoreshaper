using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A muted string is written in MusicXML as a note with an x head, and alphaTab takes the head for a matter of drawing only. On a string the note is made
/// a muted one, which draws its own x. Without strings (spoken words, drums) the head stays as it is.
/// </summary>
internal static class MusicXmlMutedFixer
{
    private static readonly HashSet<MusicFontSymbol> CrossHeads =
    [
        MusicFontSymbol.NoteheadXDoubleWhole, MusicFontSymbol.NoteheadXWhole, MusicFontSymbol.NoteheadXHalf, MusicFontSymbol.NoteheadXBlack,
    ];

    /// <summary>Run it after the note repair, which links the ties.</summary>
    public static void Fix(Score score)
    {
        var onStrings = ScoreFacts.AllNotes(score)
            .Where(note => note.Beat.Voice.Bar.Staff.IsStringed && !note.Beat.Voice.Bar.Staff.IsPercussion && note.IsStringed)
            .OrderBy(note => note.Beat.Voice.Bar.Index).ThenBy(note => note.Beat.DisplayStart)
            .ToList();
        foreach (var note in onStrings)
        {
            // A held note follows its start, which stands before it in this order.
            bool isMuted = note.TieOrigin?.IsDead ?? HasCrossHead(note);
            if (!isMuted)
            {
                continue;
            }

            note.IsDead = true;
            if (HasCrossHead(note))
            {
                note.Style!.NoteHead = null;
            }
        }
    }

    private static bool HasCrossHead(Note note) => note.Style?.NoteHead is { } head && CrossHeads.Contains(head);
}
