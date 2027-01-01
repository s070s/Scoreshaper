using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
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
    public static WrittenOutSong WriteOut(BarPool pool)
    {
        var order = ExpandOrder(pool.BarInfos);
        var allTracks = Enumerable.Range(0, pool.Template.Tracks.Count).ToList();
        var keepEverything = new KeepSettings();
        bool playsBarsAgain = order.Distinct().Count() < order.Count;
        if (playsBarsAgain)
        {
            pool.PrepareMoreCopies();
        }

        var built = ScoreBuilder.Build(pool, order, allTracks, keepEverything, removeRepeatSigns: true);
        // Saving and loading the whole written-out song again took most of the time; the built song is used directly.
        var song = new WrittenOutSong { Score = built.Score, Source = ScoreSource.SnapshotOf(built.Score), OriginalBars = order };
        if (pool.HasJumps)
        {
            song.Warnings.Add(WrittenOutJumps.Warning(pool.Template, order));
        }

        return song;
    }

    /// <summary>
    /// Play order of the bars with repeats and alternate endings followed, as the player plays them (see
    /// <see cref="RepeatPlayOrder"/> for the one case that differs). D.C., D.S. and Coda jumps are not followed.
    /// </summary>
    public static List<int> ExpandOrder(IReadOnlyList<BarInfo> bars) =>
        new RepeatPlayOrder(bars).Read(BarLayout.MostBars)
        ?? throw new InvalidDataException(
            $"With its repeats written out this song would be longer than {BarLayout.MostBars:N0} bars. Lower the repeat counts, or turn off Write out repeats, then try again.");
}
