using System.Xml.Linq;
using AlphaTab.Model;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader reads a clef only before the first note of a measure, so a change behind it was lost. A clef with no note of
/// its staff before it in the bar is the clef of that bar (as behind a backup, before the left hand); else it is the clef from the next bar
/// on. It holds until the file names another clef for the staff. A song with clefs at the start of its bars only stays as it was read.
/// </summary>
internal static class MusicXmlClefFixer
{
    private sealed record FileClef(Clef Clef, Ottavia Octave);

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
        // The clef of a change inside a bar, which alphaTab did not read; null while its own clefs are right.
        FileClef? changed = null;
        for (int barIndex = 0; barIndex < staff.Bars.Count && barIndex < measures.Count; barIndex++)
        {
            var (atStart, inThisBar, fromNextBar) = ClefsOf(measures[barIndex], staffNumber);
            changed = inThisBar ?? (atStart ? null : changed);
            if (changed is not null)
            {
                staff.Bars[barIndex].Clef = changed.Clef;
                staff.Bars[barIndex].ClefOttava = changed.Octave;
            }

            changed = fromNextBar ?? changed;
        }
    }

    // Whether the bar starts with a clef alphaTab read, and the changes behind the first note.
    private static (bool AtStart, FileClef? InThisBar, FileClef? FromNextBar) ClefsOf(XElement measure, int staffNumber)
    {
        bool atStart = false;
        bool hasNote = false;
        bool hasNoteOfStaff = false;
        FileClef? inThisBar = null;
        FileClef? fromNextBar = null;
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

            var clefs = Named(element.Elements(), "clef").Where(clef => NumberOr(clef.Attribute("number")?.Value) == staffNumber);
            foreach (var clef in clefs)
            {
                if (!hasNote)
                {
                    atStart = true;
                }
                else if (hasNoteOfStaff)
                {
                    fromNextBar = ClefFrom(clef);
                }
                else
                {
                    inThisBar = ClefFrom(clef);
                }
            }
        }

        return (atStart, inThisBar, fromNextBar);
    }

    // The staff of a note or a clef; the first when the file names none.
    private static int NumberOr(string? text) => int.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out int number) ? number : 1;

    // As alphaTab reads a clef at the start of a bar.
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
