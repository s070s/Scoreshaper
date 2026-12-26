using System.Runtime.CompilerServices;
using System.Xml.Linq;
using AlphaTab.Model;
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

    private static readonly ConditionalWeakTable<Score, List<string>> LeftOut = new();

    /// <summary>The file with rests in place of its cue notes and how many notes that left out; the same bytes for a file without cue elements.</summary>
    public static (byte[] Bytes, int CueNotes) Fix(byte[] fileBytes)
    {
        var document = TryRead(fileBytes);
        var cues = document is null ? [] : Named(document.Descendants(), "note").Where(note => Child(note, "cue") is not null).ToList();
        if (cues.Count == 0)
        {
            return (fileBytes, 0);
        }

        int cueNotes = cues.Count(note => Child(note, "rest") is null);
        cues.ForEach(Silence);
        return (ToBytes(document!), cueNotes);
    }

    public static void Warn(Score score, int cueNotes)
    {
        if (cueNotes == 0)
        {
            return;
        }

        string warning = cueNotes == 1
            ? "This song has 1 small cue note, which is not played. It was left out; a rest stands in its place."
            : $"This song has {cueNotes} small cue notes, which are not played. They were left out; rests stand in their place.";
        LeftOut.GetOrCreateValue(score).Add(warning);
    }

    public static IReadOnlyList<string> WarningsFor(Score score) => LeftOut.TryGetValue(score, out var warnings) ? warnings : [];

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
