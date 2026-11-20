using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>The one plain sentence for a songs folder that holds no song the run can read, built from the File types setting.</summary>
public static class NoSongsNotice
{
    private const string OtherFormatsText = "Other formats (.cap, .ptb, .tg, .mscz) cannot be read: export them as MusicXML or MIDI first.";

    /// <summary>The kind of music file each ending belongs to; the order is the order the notice names them.</summary>
    private static readonly (string Kind, string[] Endings)[] Kinds =
    [
        ("Guitar Pro", [InputFileTypes.GuitarPro7, InputFileTypes.GuitarPro6, InputFileTypes.GuitarPro5, InputFileTypes.GuitarPro4, InputFileTypes.GuitarPro3]),
        ("MIDI", [InputFileTypes.Midi, InputFileTypes.MidiLong, InputFileTypes.MidiRiff]),
        ("MusicXML", [InputFileTypes.MusicXml, InputFileTypes.MusicXmlCompressed, InputFileTypes.MusicXmlPlain]),
        ("Capella", [InputFileTypes.Capella]),
        ("alphaTex", [InputFileTypes.AlphaTex, InputFileTypes.AlphaTexLong]),
    ];

    public static string For(InputSettings input)
    {
        var chosen = new HashSet<string>(input.FileTypes, StringComparer.OrdinalIgnoreCase);
        // A MIDI file in a RIFF wrapper (.rmi) is read whenever .mid is chosen, so it counts as read too.
        if (chosen.Contains(InputFileTypes.Midi))
        {
            chosen.Add(InputFileTypes.MidiRiff);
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

        return $"No songs found in this folder. ScoreShaper reads {JoinWithAnd(kindNames)} files ({string.Join(", ", endings)}). {OtherFormatsText}";
    }

    private static string JoinWithAnd(List<string> names) => names.Count <= 1
        ? string.Join("", names)
        : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
}
