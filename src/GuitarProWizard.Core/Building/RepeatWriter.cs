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
    /// Play order of the bars with repeats and alternate endings followed, as the player plays them (see
    /// <see cref="RepeatPlayOrder"/> for the one case that differs). D.C., D.S. and Coda jumps are not followed.
    /// </summary>
    public static List<int> ExpandOrder(IReadOnlyList<BarInfo> bars)
    {
        int limit = Math.Max(1, bars.Count) * MaximumGrowthFactor;
        return new RepeatPlayOrder(bars).Read(limit);
    }
}
