using System.Globalization;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The percent signs of a MusicXML song. The file says where a row of repeated bars starts and stops; alphaTab's reader puts the sign on the first bar (or
/// pair) only and keeps what the file holds in the marked bars. Every bar of the row gets its sign and is emptied; a sign of four bars, which Guitar Pro
/// does not have, is written out.
/// </summary>
internal static class MusicXmlRepeatSignFixer
{
    private const int OneBar = 1;
    private const int TwoBars = 2;
    private const int FourBars = 4;

    /// <summary>How many bars the sign of a bar repeats, and how far the bar is from the start of its row.</summary>
    private readonly record struct SignedBar(int Length, int Offset);

    public static void Fix(Score score, MusicXmlContent content)
    {
        bool isChanged = false;
        foreach (var (track, part) in score.Tracks.Zip(content.Parts))
        {
            for (int staffNumber = 1; staffNumber <= track.Staves.Count; staffNumber++)
            {
                isChanged |= RepeatStaff(score, track.Staves[staffNumber - 1], SignsOf(part, staffNumber));
            }
        }

        if (isChanged)
        {
            score.Finish(ScoreReader.CreateAlphaTabSettings());
        }
    }

    /// <summary>The sign of each bar of one staff; a length of 0 for a bar without one. The bar of the stop is a normal bar again.</summary>
    private static List<SignedBar> SignsOf(MusicXmlSourcePart part, int staffNumber)
    {
        var changes = new Dictionary<int, int>();
        foreach (var item in part.Items.Where(item => item.Element.Name.LocalName == "attributes"))
        {
            foreach (var style in Named(item.Element.Elements(), "measure-style").Where(style => IsForStaff(style, staffNumber)))
            {
                if (Child(style, "measure-repeat") is { } repeat)
                {
                    changes[item.Bar] = BarsRepeatedFrom(repeat);
                }
            }
        }

        var signs = new List<SignedBar>();
        var current = new SignedBar(0, 0);
        for (int bar = 0; bar < part.Measures.Count; bar++)
        {
            current = changes.TryGetValue(bar, out int length) ? new SignedBar(length, 0) : current with { Offset = current.Offset + 1 };
            signs.Add(current);
        }

        return signs;
    }

    // How many bars is the text of the element; the attribute "slashes" only says how the sign is drawn.
    private static int BarsRepeatedFrom(XElement repeat) =>
        repeat.Attribute("type")?.Value == "start" && int.TryParse(repeat.Value.Trim(), CultureInfo.InvariantCulture, out int length) ? length : 0;

    private static bool IsForStaff(XElement style, int staffNumber) =>
        style.Attribute("number") is not { } number || number.Value == staffNumber.ToString(CultureInfo.InvariantCulture);

    private static bool RepeatStaff(Score score, Staff staff, List<SignedBar> signs)
    {
        if (signs.TrueForAll(sign => sign.Length == 0))
        {
            return false;
        }

        foreach (var bar in staff.Bars)
        {
            bar.SimileMark = SimileMark.None;
        }

        var ids = new IdSource(score).ScanNow();
        for (int index = 0; index < staff.Bars.Count && index < signs.Count; index++)
        {
            RepeatBar(staff.Bars[index], signs, index, ids);
        }

        return true;
    }

    // A bar with too few bars before it to repeat keeps what the file holds, and so does a pair without its second bar.
    private static void RepeatBar(Bar bar, List<SignedBar> signs, int index, IdSource ids)
    {
        var sign = signs[index];
        if (sign.Length == OneBar && index >= OneBar)
        {
            Mark(bar, SimileMark.Simple);
        }
        else if (sign.Length == TwoBars)
        {
            bool isFirst = sign.Offset % TwoBars == 0;
            int first = isFirst ? index : index - 1;
            bool hasPair = first >= TwoBars && first + 1 < signs.Count && signs[first + 1] == signs[first] with { Offset = signs[first].Offset + 1 };
            if (hasPair)
            {
                Mark(bar, isFirst ? SimileMark.FirstOfDouble : SimileMark.SecondOfDouble);
            }
        }
        else if (sign.Length == FourBars && index >= FourBars)
        {
            WriteOut(bar.Staff.Bars[index - FourBars], bar, sign.Offset % FourBars == 0, ids);
        }
    }

    private static void Mark(Bar bar, SimileMark mark)
    {
        bar.SimileMark = mark;
        foreach (var voice in bar.Voices)
        {
            Unlink(voice);
            voice.Beats.Clear();
            voice.AddBeat(new Beat { IsEmpty = true });
        }
    }

    /// <summary>Takes off the ties that lead into or out of notes that are about to go.</summary>
    private static void Unlink(Voice voice)
    {
        foreach (var note in voice.Beats.SelectMany(beat => beat.Notes))
        {
            if (note.TieDestination is { } next)
            {
                next.IsTieDestination = false;
                next.TieOrigin = null;
            }

            if (note.TieOrigin is { } before)
            {
                before.TieDestination = null;
            }
        }
    }

    private static void WriteOut(Bar from, Bar to, bool isFirstOfFour, IdSource ids)
    {
        foreach (var voice in to.Voices)
        {
            Unlink(voice);
        }

        // A bar with a percent sign was emptied: the music is that of the bar it plays.
        var played = SimileWriter.PlayedBar(from);
        SimileWriter.CopyVoices(played, to, ids);
        if (isFirstOfFour || played != from)
        {
            // A tie into the copied bar came from the bar before it, which is not what stands before this one.
            PartFixer.ClearTieDestinations(to);
        }
    }
}
