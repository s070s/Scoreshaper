using System.Globalization;
using System.Xml;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// A chord of the song as MusicXML: its root, the kind that says it best, its bass and, as the text of the kind, everything the name says after the root
/// ("7add9"). The text is what ScoreShaper reads back; other programs go by it or by the kind.
/// </summary>
internal static class MusicXmlHarmony
{
    private const string OtherKind = "other";
    private const char Sharp = '#';
    private const char Flat = 'b';
    private const int LongestRoot = 2;
    private const int OctaveForParsing = 4;

    /// <param name="writtenShift">How many semitones the staff is written above its sound: its chords are written there too.</param>
    /// <param name="staffNumber">The staff from 1; 0 for a part with one staff.</param>
    public static void Write(XmlWriter writer, ChordSpec chord, string name, int writtenShift, bool usesFlats, int staffNumber)
    {
        bool isMoved = writtenShift % MusicLimits.SemitonesPerOctave != 0;
        string written = isMoved ? ChordLabel.Name(Moved(chord, writtenShift), usesFlats) : SpelledOut(chord, name, usesFlats);
        int slash = chord.Bass is null ? -1 : written.LastIndexOf('/');
        string upper = slash < 0 ? written : written[..slash];
        int rootLength = RootLength(upper, KeyNames.Modulo(chord.Root + writtenShift, MusicLimits.SemitonesPerOctave));
        writer.WriteStartElement("harmony");
        WriteNote(writer, "root", upper[..rootLength]);
        writer.WriteStartElement("kind");
        writer.WriteAttributeString("text", upper[rootLength..]);
        writer.WriteString(MusicXmlHarmonyFixer.KindOf(chord.Quality.Suffix) ?? OtherKind);
        writer.WriteEndElement();
        if (slash >= 0)
        {
            WriteNote(writer, "bass", written[(slash + 1)..]);
        }

        if (staffNumber > 0)
        {
            writer.WriteElementString("staff", staffNumber.ToString(CultureInfo.InvariantCulture));
        }

        writer.WriteEndElement();
    }

    /// <summary>The chord so many semitones higher.</summary>
    public static ChordSpec Moved(ChordSpec chord, int semitones) => chord with
    {
        Root = KeyNames.Modulo(chord.Root + semitones, MusicLimits.SemitonesPerOctave),
        Bass = chord.Bass is { } bass ? KeyNames.Modulo(bass + semitones, MusicLimits.SemitonesPerOctave) : null,
    };

    /// <summary>The name as it is printed; a Roman numeral, which has no root of its own, as a chord name.</summary>
    private static string SpelledOut(ChordSpec chord, string name, bool usesFlats) => name.Length > 0 && name[0] is >= 'A' and <= 'G' ? name : ChordLabel.Name(chord, usesFlats);

    /// <summary>How many letters name the root: "Abb5" is an A flat with a flat fifth.</summary>
    private static int RootLength(string name, int root) =>
        Enumerable.Range(1, Math.Min(name.Length, LongestRoot)).FirstOrDefault(length => PitchClassOf(name[..length]) == root, 1);

    private static int? PitchClassOf(string note) =>
        NoteNames.TryParse(note + OctaveForParsing, out int pitch) ? KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave) : null;

    private static void WriteNote(XmlWriter writer, string element, string note)
    {
        writer.WriteStartElement(element);
        writer.WriteElementString($"{element}-step", note[..1]);
        int alter = note.Count(sign => sign == Sharp) - note.Skip(1).Count(sign => sign == Flat);
        if (alter != 0)
        {
            writer.WriteElementString($"{element}-alter", alter.ToString(CultureInfo.InvariantCulture));
        }

        writer.WriteEndElement();
    }
}
