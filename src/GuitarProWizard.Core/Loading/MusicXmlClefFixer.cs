using System.Xml.Linq;
using AlphaTab.Model;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader carries clef and key from bar to bar while it makes the bars: a clef without an octave mark keeps the one before, "two octaves up"
/// becomes "two octaves down", a change behind the first note of a bar is lost, and a staff without notes where the key changes keeps the old key. So the clef and
/// the key of every bar are set anew from the file; each holds to the next one the file names for the staff. A clef with no note of its staff before it in the bar
/// is the clef of that bar (as behind a backup, before the left hand), else of the bars behind it. A key behind the first note counts from the next bar on.
/// </summary>
internal static class MusicXmlClefFixer
{
    private sealed record FileClef(Clef Clef, Ottavia Octave);

    private sealed record FileKey(KeySignature Signature, KeySignatureType Type);

    /// <summary>What a bar names for a staff: for itself, and from the next bar on.</summary>
    private sealed record BarSigns(FileClef? Clef, FileClef? NextClef, FileKey? Key, FileKey? NextKey);

    public static void Fix(Score score, MusicXmlContent content)
    {
        foreach (var (track, part) in score.Tracks.Zip(content.Parts))
        {
            for (int staffNumber = 1; staffNumber <= track.Staves.Count; staffNumber++)
            {
                Apply(track.Staves[staffNumber - 1], part.Measures, staffNumber);
            }
        }
    }

    private static void Apply(Staff staff, List<XElement> measures, int staffNumber)
    {
        // No clef until the file names one: the bars before it are as alphaTab made them.
        FileClef? clef = null;
        var key = new FileKey(KeySignature.C, KeySignatureType.Major);
        for (int barIndex = 0; barIndex < staff.Bars.Count && barIndex < measures.Count; barIndex++)
        {
            var named = SignsIn(measures[barIndex], staffNumber);
            clef = named.Clef ?? clef;
            key = named.Key ?? key;
            var bar = staff.Bars[barIndex];
            if (clef is not null)
            {
                bar.Clef = clef.Clef;
                bar.ClefOttava = clef.Octave;
            }

            bar.KeySignature = key.Signature;
            bar.KeySignatureType = key.Type;
            clef = named.NextClef ?? clef;
            key = named.NextKey ?? key;
        }
    }

    private static BarSigns SignsIn(XElement measure, int staffNumber)
    {
        var named = new BarSigns(null, null, null, null);
        bool hasNote = false;
        bool hasNoteOfStaff = false;
        foreach (var element in measure.Elements())
        {
            if (element.Name.LocalName == "note")
            {
                hasNote = true;
                hasNoteOfStaff |= NumberOr(Child(element, "staff")?.Value) == staffNumber;
                continue;
            }

            if (element.Name.LocalName != "attributes")
            {
                continue;
            }

            foreach (var clef in element.Elements().Where(found => found.Name.LocalName == "clef" && NumberOr(found.Attribute("number")?.Value) == staffNumber))
            {
                named = hasNoteOfStaff ? named with { NextClef = ClefFrom(clef) } : named with { Clef = ClefFrom(clef) };
            }

            // A key without a staff number is for every staff of the part.
            foreach (var key in element.Elements().Where(found => found.Name.LocalName == "key"
                && (found.Attribute("number") is null || NumberOr(found.Attribute("number")!.Value) == staffNumber)))
            {
                named = hasNote ? named with { NextKey = KeyFrom(key) } : named with { Key = KeyFrom(key) };
            }
        }

        return named;
    }

    // The staff of a note or a clef; the first when the file names none.
    private static int NumberOr(string? text) => int.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out int number) ? number : 1;

    // As alphaTab reads a key.
    private static FileKey KeyFrom(XElement key)
    {
        int fifths = (int)Value(key, "fifths");
        var signature = fifths is >= (int)KeySignature.Cb and <= (int)KeySignature.CSharp ? (KeySignature)fifths : KeySignature.C;
        var type = Child(key, "mode")?.Value == "minor" ? KeySignatureType.Minor : KeySignatureType.Major;
        return new FileKey(signature, type);
    }

    // As alphaTab reads a clef, but two octaves up is up.
    private static FileClef ClefFrom(XElement clef)
    {
        string sign = Child(clef, "sign")?.Value.Trim().ToUpperInvariant() ?? "";
        var shape = sign switch
        {
            "F" => Clef.F4,
            "C" => Value(clef, "line") == 4 ? Clef.C4 : Clef.C3,
            "PERCUSSION" => Clef.Neutral,
            _ => Clef.G2,
        };
        var octave = (int)Value(clef, "clef-octave-change") switch
        {
            <= -2 => Ottavia._15mb,
            -1 => Ottavia._8vb,
            1 => Ottavia._8va,
            >= 2 => Ottavia._15ma,
            _ => Ottavia.Regular,
        };
        return new FileClef(shape, octave);
    }
}
