using System.Xml.Linq;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's reader places a note as soon as it meets its notations or a lyric. TuxGuitar 1.x writes them before the length and the chord sign, so every
/// note became a sixteenth. In such a note they are moved to the end before the file is read.
/// </summary>
internal static class MusicXmlNoteOrderFixer
{
    // What the format puts before notations and lyrics, and the reader needs when it places the note.
    private static readonly HashSet<string> StandsBefore =
        ["chord", "duration", "instrument", "voice", "type", "dot", "accidental", "time-modification", "stem", "notehead", "staff", "beam"];

    private static readonly HashSet<string> PlacesTheNote = ["notations", "lyric"];

    /// <summary>The file with those notes in order; the same bytes when there is none.</summary>
    public static byte[] Fix(byte[] fileBytes)
    {
        var document = TryRead(fileBytes);
        var notes = document is null ? [] : Named(document.Descendants(), "note").Where(IsOutOfOrder).ToList();
        if (notes.Count == 0)
        {
            return fileBytes;
        }

        notes.ForEach(MoveToTheEnd);
        return ToBytes(document!);
    }

    private static bool IsOutOfOrder(XElement note) =>
        note.Elements().SkipWhile(element => !PlacesTheNote.Contains(element.Name.LocalName))
            .Any(element => StandsBefore.Contains(element.Name.LocalName));

    private static void MoveToTheEnd(XElement note)
    {
        var moved = note.Elements().Where(element => PlacesTheNote.Contains(element.Name.LocalName)).ToList();
        moved.ForEach(element => element.Remove());
        note.Add(moved);
    }
}
