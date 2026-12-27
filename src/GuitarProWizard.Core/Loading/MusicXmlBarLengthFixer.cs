using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// In MusicXML a bar lasts as long as its content, but alphaTab gives it the length of the time signature: a bar split at a repeat played with silence
/// inside, and a long bar sounded into the next one. alphaTab also reads only the first pair of a time signature such as 2/4 + 3/8.
/// </summary>
internal static class MusicXmlBarLengthFixer
{
    // Ticks: less than this is what divisions that do not fit leave over.
    private const double SmallestDifference = 2;

    private static readonly ConditionalWeakTable<Score, List<string>> AddedUp = new();

    public static void Fix(Score score, MusicXmlContent content)
    {
        // The app's own bars mean their time signature: files of earlier versions and bars with notes past the end can have another length.
        if (IsWrittenByApp(content.Document))
        {
            return;
        }

        GiveAddedUpSignatures(score, content.Parts);
        GiveRealLengths(score, content.Parts);
        // alphaTab counts where a bar starts when the bar is added, so the starts are counted again.
        BarLayout.SetStarts(score);
    }

    /// <summary>The sentences about time signatures that are shown as one.</summary>
    public static IReadOnlyList<string> WarningsFor(Score score) => AddedUp.TryGetValue(score, out var warnings) ? warnings : [];

    private static void GiveAddedUpSignatures(Score score, List<MusicXmlSourcePart> parts)
    {
        // It holds up to the next time element.
        (int Numerator, int Denominator)? held = null;
        for (int bar = 0; bar < score.MasterBars.Count; bar++)
        {
            var times = TimesOf(parts, bar);
            if (times.Count > 0)
            {
                held = AddUp(score, times[^1]);
            }

            if (held is { } signature)
            {
                LaterPickupFixer.SetSignature(score.MasterBars[bar], signature);
            }
        }
    }

    private static List<XElement> TimesOf(List<MusicXmlSourcePart> parts, int bar) =>
        parts.Where(part => bar < part.Measures.Count)
            .SelectMany(part => Named(part.Measures[bar].Elements(), "attributes"))
            .SelectMany(attributes => Named(attributes.Elements(), "time"))
            .ToList();

    /// <summary>The pairs added up over their largest beat type; null for a time element of one pair, which alphaTab reads.</summary>
    private static (int Numerator, int Denominator)? AddUp(Score score, XElement time)
    {
        var beats = Named(time.Elements(), "beats").Select(element => element.Value.Trim()).ToList();
        var types = Named(time.Elements(), "beat-type").Select(element => NumberOf(element.Value)).ToList();
        if (beats.Count < 2 || beats.Count != types.Count)
        {
            return null;
        }

        int denominator = types.Max();
        if (types.Exists(type => type <= 0 || denominator % type != 0))
        {
            return null;
        }

        // One "beats" element can be a sum of its own, as in 3+2.
        int numerator = beats.Zip(types, (count, type) => count.Split('+').Sum(NumberOf) * (denominator / type)).Sum();
        if (numerator <= 0)
        {
            return null;
        }

        string written = string.Join(" + ", beats.Zip(types, (count, type) => $"{count}/{type}"));
        string warning = $"The time signature {written} is shown as {numerator}/{denominator}.";
        var warnings = AddedUp.GetOrCreateValue(score);
        if (!warnings.Contains(warning))
        {
            warnings.Add(warning);
        }

        return (numerator, denominator);
    }

    private static int NumberOf(string text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : 0;

    private static void GiveRealLengths(Score score, List<MusicXmlSourcePart> parts)
    {
        var lengths = parts.Select(part => BarLengths(part.Measures)).ToList();
        foreach (var masterBar in score.MasterBars)
        {
            int bar = (int)masterBar.Index;
            double longest = lengths.Select(part => bar < part.Count ? part[bar] : 0).DefaultIfEmpty().Max();
            GiveRealLength(masterBar, (int)Math.Round(longest), isLast: bar == score.MasterBars.Count - 1);
        }
    }

    private static void GiveRealLength(MasterBar masterBar, int length, bool isLast)
    {
        double full = masterBar.CalculateDuration(respectAnacrusis: false);
        // An empty bar stays full, and a bar the file marks as a pickup has its length already.
        if (masterBar.IsAnacrusis || length == 0 || Math.Abs(length - full) < SmallestDifference)
        {
            return;
        }

        bool isShort = length < full;
        if (isShort && masterBar.Index == 0)
        {
            masterBar.IsAnacrusis = true;
            return;
        }

        bool hasRepeatSign = masterBar.IsRepeatStart || masterBar.IsRepeatEnd;
        if (isShort && isLast && !hasRepeatSign)
        {
            return;
        }

        if (BeatChunker.TimeSignatureFor(length, (int)masterBar.TimeSignatureDenominator) is { } signature)
        {
            LaterPickupFixer.SetSignature(masterBar, signature);
        }
    }
}
