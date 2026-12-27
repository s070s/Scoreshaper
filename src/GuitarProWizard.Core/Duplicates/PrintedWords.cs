using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Duplicates;

/// <summary>
/// The words of bars, asked when a repeat would be left out of printed sheets: a verse with the same notes and other words is not a repeat there. Runs
/// without sheets, or without lyrics, compare the notes only: there each riff is practised once.
/// </summary>
public static class PrintedWords
{
    // Kept beside the analysis of the song, which holds its music only.
    private static readonly ConditionalWeakTable<SongAnalysis, Func<IReadOnlyList<int>, string>> Readers = new();

    /// <summary>Makes the words of the saved tracks count for this song when they are printed: PDF sheets are made and lyrics are kept.</summary>
    public static void CountWhenPrinted(SongAnalysis analysis, Score score, IReadOnlyList<int> tracks, WizardSettings settings)
    {
        bool arePrinted = SettingRules.UsesSheets(settings.Sheets.MakeSheets, settings.Output.Format) && settings.Keep.Lyrics;
        if (arePrinted)
        {
            Readers.AddOrUpdate(analysis, bars => Of(score, tracks, bars));
        }
    }

    /// <summary>True when the bars may be left out for the bars that stay: they have no words, or the same ones.</summary>
    internal static bool MayStandFor(SongAnalysis analysis, IReadOnlyList<int> leftOut, IReadOnlyList<int> stays)
    {
        if (!Readers.TryGetValue(analysis, out var wordsOf))
        {
            return true;
        }

        string words = wordsOf(leftOut);
        return words.Length == 0 || words == wordsOf(stays);
    }

    /// <summary>All words of the bars on these tracks as one text, verse by verse; "" when there are none.</summary>
    private static string Of(Score score, IReadOnlyList<int> tracks, IReadOnlyList<int> bars)
    {
        var beats = tracks
            .SelectMany(track => score.Tracks[track].Staves)
            .SelectMany(staff => bars.SelectMany(bar => staff.Bars[bar].Voices))
            .SelectMany(voice => voice.Beats)
            .Where(beat => beat.Lyrics is not null)
            .ToList();
        int verseCount = beats.Count == 0 ? 0 : beats.Max(beat => beat.Lyrics!.Count);
        var verses = Enumerable.Range(0, verseCount).Select(verse => VerseOf(beats, verse));
        return string.Join("\n", verses).TrimEnd('\n');
    }

    private static string VerseOf(List<Beat> beats, int verse)
    {
        var words = beats.Where(beat => verse < beat.Lyrics!.Count).Select(beat => beat.Lyrics![verse].Trim());
        return string.Join(" ", words.Where(word => word.Length > 0));
    }
}
