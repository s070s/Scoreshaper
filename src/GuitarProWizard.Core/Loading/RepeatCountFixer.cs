using System.Globalization;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>A file may say that a repeat plays billions of times, and everything that plays the song would then count until the memory is full.</summary>
internal static class RepeatCountFixer
{
    private const int MostPlays = 99;

    /// <summary>Lowers every repeat count above 99 to 99; <paramref name="warnings"/>, when given, gets one sentence that names the bars.</summary>
    public static void Fix(Score score, List<string>? warnings)
    {
        var tooOften = score.MasterBars.Where(bar => bar.RepeatCount > MostPlays).ToList();
        if (tooOften.Count == 0)
        {
            return;
        }

        foreach (var masterBar in tooOften)
        {
            masterBar.RepeatCount = MostPlays;
        }

        warnings?.Add(SentenceFor(tooOften.Select(bar => (bar.Index + 1).ToString(CultureInfo.InvariantCulture)).ToList()));
    }

    private static string SentenceFor(List<string> barNumbers) => barNumbers.Count == 1
        ? $"Bar {barNumbers[0]}: the repeat sign said to play more than 99 times, so it plays 99 times."
        : $"Bars {string.Join(", ", barNumbers)}: the repeat signs said to play more than 99 times, so each plays 99 times.";
}
