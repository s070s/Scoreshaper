using System.Runtime.CompilerServices;
using AlphaTab.Midi;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// A Guitar Pro 8 song can tie its recording to the score with marks such as "bar 5, second time round". alphaTab cannot write a mark for a round that is
/// no longer played, so a bar holds only the marks of the rounds that are. The full list of each bar is kept here: an Undo brings its marks back.
/// </summary>
public static class SyncPointRule
{
    public const string LeftOutSentence = "Marks that tie the recording to a repeat that is no longer played were left out.";

    private static readonly ConditionalWeakTable<MasterBar, List<Automation>> FullLists = new();

    /// <summary>Every mark of the bar, also those of rounds that are not played now. A bar seen for the first time gives its list.</summary>
    public static IReadOnlyList<Automation> FullListOf(MasterBar masterBar)
    {
        if (FullLists.TryGetValue(masterBar, out var kept))
        {
            return kept;
        }

        if (masterBar.SyncPoints is not { Count: > 0 } marks)
        {
            return [];
        }

        List<Automation> full = [.. marks];
        FullLists.Add(masterBar, full);
        return full;
    }

    /// <summary>A command that moves marks changes this list (and gives the old one back on Undo), never the bar's own.</summary>
    public static void SetFullList(MasterBar masterBar, IEnumerable<Automation> marks) => FullLists.AddOrUpdate(masterBar, [.. marks]);

    /// <summary>Gives each bar the marks of the rounds that are played. Call it after every change of the song, on the thread that changes it.</summary>
    public static void Apply(Score score)
    {
        if (!score.MasterBars.Any(masterBar => FullListOf(masterBar).Count > 0))
        {
            return;
        }

        // alphaTab's writer works out the played rounds itself, only for marks a bar holds: so every mark is put in first.
        foreach (var masterBar in score.MasterBars)
        {
            Hold(masterBar, [.. FullListOf(masterBar)]);
        }

        var played = MidiFileGenerator.GenerateSyncPoints(score, false)
            .Select(point => ((int)point.MasterBarIndex, (int)point.MasterBarOccurence))
            .ToHashSet();
        foreach (var masterBar in score.MasterBars)
        {
            int bar = (int)masterBar.Index;
            Hold(masterBar, [.. FullListOf(masterBar).Where(mark => played.Contains((bar, (int)mark.SyncPointValue!.BarOccurence)))]);
        }
    }

    /// <summary>True when a bar of the song holds fewer marks than its full list.</summary>
    public static bool HasLeftOut(Score score) => score.MasterBars.Any(masterBar => FullListOf(masterBar).Count > (masterBar.SyncPoints?.Count ?? 0));

    private static void Hold(MasterBar masterBar, List<Automation> marks) => masterBar.SyncPoints = marks.Count == 0 ? null : marks;
}
