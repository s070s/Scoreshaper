using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Duplicates;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Splitting;
using GuitarProWizard.Core.Tracks;
using static GuitarProWizard.Tests.Duplicates.DuplicateTestHelpers;

namespace GuitarProWizard.Tests.Duplicates;

/// <summary>A verse with the same notes and other words is not a repeat on printed sheets (SS-QB5-C03-C02).</summary>
[Collection("Duplicates")]
public class PrintedWordsTests
{
    private static Score Verses(params string[] words)
    {
        var score = TestSongs.FromBarFrets([.. words.Select(_ => 3)]);
        for (int bar = 0; bar < words.Length; bar++)
        {
            if (words[bar].Length > 0)
            {
                score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Lyrics = [words[bar]];
            }
        }

        return score;
    }

    private static WizardSettings Sheets(bool makeSheets, bool keepsLyrics)
    {
        var settings = new WizardSettings();
        settings.Sheets.MakeSheets = makeSheets;
        settings.Keep.Lyrics = keepsLyrics;
        return settings;
    }

    [Theory]
    [InlineData("one", "two", true, true, KeepWhichCopies.First, "|")]
    [InlineData("one", "one", true, true, KeepWhichCopies.First, "|Part 1")]
    [InlineData("one", "", true, true, KeepWhichCopies.First, "|Part 1")]
    [InlineData("one", "", true, true, KeepWhichCopies.Last, "|")]
    [InlineData("", "two", true, true, KeepWhichCopies.Last, "Part 2|")]
    [InlineData("one", "two", true, false, KeepWhichCopies.First, "|Part 1")]
    [InlineData("one", "two", false, true, KeepWhichCopies.First, "|Part 1")]
    public void APartIsLeftOut_OnlyWhenNoWordIsLost(string first, string second, bool makeSheets, bool keepsLyrics, KeepWhichCopies keep, string sameAs)
    {
        var score = Verses(first, second);
        var match = Settings(1, 4);
        var analysis = Analysis(score, match);
        PrintedWords.CountWhenPrinted(analysis, score, [0], Sheets(makeSheets, keepsLyrics));
        List<PartPlan> parts = [new() { PartNumber = 1, Bars = [0] }, new() { PartNumber = 2, Bars = [1] }];

        DuplicateRemover.RemoveAfterSplitting(parts, analysis, match, new DuplicateSettings { Keep = keep }, insideParts: false);

        Assert.Equal(sameAs, string.Join("|", parts.Select(part => part.SameAs)));
    }

    [Theory]
    [InlineData("two", true, 0)]
    [InlineData("one", true, 1)]
    [InlineData("two", false, 1)]
    public void ThePlanOfASong_KeepsAVerseWithOtherWordsWhenSheetsAreMade(string second, bool makeSheets, int leftOut)
    {
        var score = Verses("one", second);
        var settings = Sheets(makeSheets, keepsLyrics: true);
        settings.Duplicates.Mode = DuplicateRemovalMode.InWholeSong;
        settings.Match.MinimumPatternBars = 1;
        var pool = new BarPool(ScoreSource.SnapshotOf(score), score);

        var job = SongPlanner.Plan(score, pool, new TrackGroup("", [0]), settings);

        Assert.Equal(leftOut, job.WholeSongRemoved.Count);
    }
}
