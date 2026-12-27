using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>The one plain sentence for a songs folder that holds no song the run can read, built from the File types setting.</summary>
public static class NoSongsNotice
{
    private static readonly string OtherFormatsText =
        $"Other formats ({string.Join(", ", SkippedFiles.UnreadableMusicTypes)}) cannot be read: export them as MusicXML or MIDI first.";

    /// <summary>The kind of music file each ending belongs to; the order is the order the notice names them.</summary>
    private static readonly (string Kind, string[] Endings)[] Kinds =
    [
        ("Guitar Pro", [InputFileTypes.GuitarPro7, InputFileTypes.GuitarPro6, InputFileTypes.GuitarPro5, InputFileTypes.GuitarPro4, InputFileTypes.GuitarPro3]),
        ("MIDI", [InputFileTypes.Midi, InputFileTypes.MidiLong, InputFileTypes.MidiRiff, InputFileTypes.MidiKaraoke]),
        ("MusicXML", [InputFileTypes.MusicXml, InputFileTypes.MusicXmlCompressed, InputFileTypes.MusicXmlPlain]),
        ("alphaTex", [InputFileTypes.AlphaTex, InputFileTypes.AlphaTexLong]),
    ];

    /// <summary>Said instead of "No songs found" when the songs folder itself cannot be read.</summary>
    public const string FolderNotOpened = "This folder could not be opened";

    /// <summary>The count of songs, followed by how many folders could not be opened and so were not looked in.</summary>
    public static string WithUnopenedFolders(string countText, int unopenedFolders)
    {
        if (unopenedFolders == 0)
        {
            return countText;
        }

        string folders = unopenedFolders == 1 ? "1 folder" : $"{unopenedFolders} folders";
        return $"{countText.TrimEnd('.')}; {folders} could not be opened";
    }

    private const string NoTypeText = "Choose at least one file type under File types.";

    /// <summary>The notice of a run, which names the files it did not read in a line of their own.</summary>
    /// <param name="skipped">What the scan left out; the note about other formats is useful only when it met files of other types.</param>
    public static string For(InputSettings input, SkippedFiles skipped) => Build(input, skipped, "");

    /// <summary>The notice of the Start page, which also names the tick boxes that would read the songs met.</summary>
    public static string ForStartPage(InputSettings input, SkippedFiles skipped) => Build(input, skipped, skipped.UntickedText);

    private static string Build(InputSettings input, SkippedFiles skipped, string untickedText)
    {
        var (kindNames, endings) = ChosenKinds(input);
        if (kindNames.Count == 0)
        {
            return NoTypeText;
        }

        string sentence = $"No songs found in this folder. ScoreShaper reads {Counts.Listed(kindNames)} files ({string.Join(", ", endings)}).";
        string otherFormats = skipped.MetOtherTypes ? OtherFormatsText : "";
        return string.Join(" ", new[] { sentence, untickedText, otherFormats }.Where(text => text.Length > 0));
    }

    /// <summary>The kinds of file the File types setting reads, for example "Guitar Pro, MIDI and MusicXML"; "" when none is chosen.</summary>
    public static string KindsText(InputSettings input) => Counts.Listed(ChosenKinds(input).KindNames);

    private static (List<string> KindNames, List<string> Endings) ChosenKinds(InputSettings input)
    {
        var chosen = new HashSet<string>(input.FileTypes, StringComparer.OrdinalIgnoreCase);
        // A MIDI file in a RIFF wrapper (.rmi) and a karaoke file (.kar) are read whenever .mid is chosen, so they count as read too.
        if (chosen.Contains(InputFileTypes.Midi))
        {
            chosen.Add(InputFileTypes.MidiRiff);
            chosen.Add(InputFileTypes.MidiKaraoke);
        }

        var kindNames = new List<string>();
        var endings = new List<string>();
        foreach (var (kind, kindEndings) in Kinds)
        {
            var readEndings = kindEndings.Where(chosen.Contains).ToList();
            if (readEndings.Count > 0)
            {
                kindNames.Add(kind);
                endings.AddRange(readEndings);
            }
        }

        return (kindNames, endings);
    }
}
