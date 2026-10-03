using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Building;

public sealed class WrittenOutSong
{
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
        // The same safe writer as the outputs: a clear reason for notes it cannot save, and the time limit.
        var source = new ScoreSource(Export.GuitarProWriter.ToBytes(built.Score));
        var song = new WrittenOutSong { Source = source, OriginalBars = order };
        if (pool.HasJumps)
        {
            song.Warnings.Add("D.C./D.S./Coda jumps are not written out.");
        }

        return song;
    }

    /// <summary>Play order of the bars with repeats and alternate endings followed.</summary>
    public static List<int> ExpandOrder(IReadOnlyList<BarInfo> bars)
    {
        var order = new List<int>();
        int limit = Math.Max(1, bars.Count) * MaximumGrowthFactor;
        int pass = 0;
        int repeatStart = 0;
        bool repeatFinished = false;
        int index = 0;
        while (index < bars.Count && order.Count < limit)
        {
            var bar = bars[index];
            if (repeatFinished && bar.AlternateEndings == 0)
            {
                // Past the last ending: the next repeat without a start sign starts here.
                pass = 0;
                repeatStart = index;
                repeatFinished = false;
            }

            if (bar.IsRepeatStart && index != repeatStart)
            {
                pass = 0;
                repeatStart = index;
                repeatFinished = false;
            }

            bool playedThisPass = bar.AlternateEndings == 0 || (bar.AlternateEndings & (1 << pass)) != 0;
            if (playedThisPass)
            {
                order.Add(index);
            }

            if (bar.IsRepeatEnd && playedThisPass && pass < bar.RepeatCount - 1)
            {
                pass++;
                index = repeatStart;
                continue;
            }

            if (bar.IsRepeatEnd)
            {
                repeatFinished = true;
            }

            index++;
        }

        return order;
    }
}
