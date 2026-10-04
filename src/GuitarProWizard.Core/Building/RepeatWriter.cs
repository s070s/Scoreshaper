using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Building;

public sealed class WrittenOutSong
{
    /// <summary>The written-out song, ready to use (no save and reload needed).</summary>
    public required AlphaTab.Model.Score Score { get; init; }

    /// <summary>Its Guitar Pro snapshot, made only when a copy is needed.</summary>
    public required ScoreSource Source { get; init; }

    /// <summary>OriginalBars[newIndex] = source bar index the written-out bar came from.</summary>
    public required IReadOnlyList<int> OriginalBars { get; init; }

    public List<string> Warnings { get; } = [];
}

/// <summary>"Write out repeats": repeat signs and alternate endings become plain bars (spec 5.2).</summary>
public static class RepeatWriter
{
    /// <summary>Safety limit so a broken repeat structure can never loop forever.</summary>
    private const int MaximumGrowthFactor = 16;

    public static WrittenOutSong WriteOut(BarPool pool)
    {
        var order = ExpandOrder(pool.BarInfos);
        var allTracks = Enumerable.Range(0, pool.Template.Tracks.Count).ToList();
        var keepEverything = new KeepSettings();
        var built = ScoreBuilder.Build(pool, order, allTracks, keepEverything, removeRepeatSigns: true);
        // Saving and loading the whole written-out song again took most of the time; the built song is used directly.
        var song = new WrittenOutSong { Score = built.Score, Source = ScoreSource.SnapshotOf(built.Score), OriginalBars = order };
        if (pool.HasJumps)
        {
            song.Warnings.Add("D.C./D.S./Coda jumps are not written out.");
        }

        return song;
    }

    /// <summary>
    /// Play order of the bars with repeats and alternate endings followed, read the way written music is read:
    /// - A repeat without endings plays as often as its repeat sign says.
    /// - With endings, the endings decide: the block goes back at the end of each ending while an ending for a later
    ///   pass follows, so "1.", "2.", "3." always play in turn, whatever count the repeat signs carry.
    /// - An ending lasts from the bar that names it until its repeat sign or the next ending (files mark only its
    ///   first bar). A repeat start inside an ending starts a new repeat once that ending is played.
    /// - After the last pass, a repeat without a start sign starts again after the repeated block.
    /// </summary>
    public static List<int> ExpandOrder(IReadOnlyList<BarInfo> bars)
    {
        var order = new List<int>();
        int limit = Math.Max(1, bars.Count) * MaximumGrowthFactor;
        int pass = 0;
        int repeatStart = 0;
        int activeEnding = 0;
        int index = 0;
        while (index < bars.Count && order.Count < limit)
        {
            var bar = bars[index];
            // The bar a repeat starts on belongs to every pass, even when it also names an ending.
            if (bar.AlternateEndings != 0 && index != repeatStart)
            {
                activeEnding = bar.AlternateEndings;
            }

            bool played = activeEnding == 0 || (activeEnding & PassBit(pass)) != 0;
            if (played && bar.IsRepeatStart && index != repeatStart)
            {
                (repeatStart, pass, activeEnding) = (index, 0, 0);
            }

            if (played)
            {
                order.Add(index);
            }

            bool inEnding = activeEnding != 0;
            bool endingEndsHere = bar.IsRepeatEnd || NextBarNamesAnEnding(bars, index);
            bool laterPassFollows = inEnding && HasEndingForPass(bars, index, activeEnding, pass + 1);
            bool goesBack = inEnding
                ? endingEndsHere && laterPassFollows
                : bar.IsRepeatEnd && pass < bar.RepeatCount - 1;
            if (played && goesBack)
            {
                (index, pass, activeEnding) = (repeatStart, pass + 1, 0);
                continue;
            }

            bool repeatDone = played && (inEnding ? !laterPassFollows : bar.IsRepeatEnd);
            if (repeatDone)
            {
                (repeatStart, pass, activeEnding) = (index + 1, 0, 0);
            }
            else if (bar.IsRepeatEnd)
            {
                // A skipped ending's repeat sign closes that ending.
                activeEnding = 0;
            }

            index++;
        }

        return order;
    }

    private static int PassBit(int pass) => pass < 31 ? 1 << pass : 0;

    private static bool NextBarNamesAnEnding(IReadOnlyList<BarInfo> bars, int index) =>
        index + 1 < bars.Count && bars[index + 1].AlternateEndings != 0;

    /// <summary>True when the current ending, or one of the endings after it, is played on the given pass.</summary>
    private static bool HasEndingForPass(IReadOnlyList<BarInfo> bars, int index, int currentEnding, int pass)
    {
        int bit = PassBit(pass);
        if ((currentEnding & bit) != 0)
        {
            return true;
        }

        for (int later = index + 1; later < bars.Count; later++)
        {
            if (bars[later].AlternateEndings != 0)
            {
                if ((bars[later].AlternateEndings & bit) != 0)
                {
                    return true;
                }

                continue;
            }

            // An unmarked bar still belongs to the ending before it, unless that ending was closed by a repeat sign.
            if (bars[later - 1].IsRepeatEnd)
            {
                return false;
            }
        }

        return false;
    }
}
