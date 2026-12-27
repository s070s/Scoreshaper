using System.Xml.Linq;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader skips a cue note together with its time, so the notes after it in the bar move forward. Before it reads the file, each cue note
/// becomes a rest of the same length; a cue note that takes no time of its own (a further note of a chord, a grace note) is taken out.
/// </summary>
internal static class MusicXmlCueFixer
{
    // What a rest keeps of the note it replaces.
    private static readonly HashSet<string> KeptByARest = ["rest", "duration", "voice", "type", "dot", "time-modification", "staff"];

    /// <summary>The file with rests in place of its cue notes; the same bytes for a file without cue elements. <see cref="MusicXmlLostMarks"/> counts them.</summary>
    public static byte[] Fix(byte[] fileBytes)
    {
        var document = TryRead(fileBytes);
        var cues = document is null ? [] : Named(document.Descendants(), "note").Where(note => Child(note, "cue") is not null).ToList();
        if (cues.Count == 0)
        {
            return fileBytes;
        }

        cues.ForEach(Silence);
        return ToBytes(document!);
    }

    private static void Silence(XElement note)
    {
        if (Child(note, "chord") is not null || Child(note, "grace") is not null)
        {
            note.Remove();
            return;
        }

        note.Elements().Where(element => !KeptByARest.Contains(element.Name.LocalName)).ToList().ForEach(element => element.Remove());
        if (Child(note, "rest") is null)
        {
            note.AddFirst(new XElement(note.Name.Namespace + "rest"));
        }
    }
}
