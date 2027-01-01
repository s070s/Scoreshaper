using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Settings;

/// <summary>What is said about the jumps of a song whose repeats were written out: the signs stay, and a jump can play written-out bars again.</summary>
public static class WrittenOutJumps
{
    public const string NotWrittenOut = "D.C./D.S./Coda jumps are not written out.";

    public const string RepeatsPlayedAgain = "After such a jump the written-out repeats are played again.";

    /// <param name="song">The song as it was before its repeats were written out.</param>
    /// <param name="playedOrder">The bars of the written-out song, as indexes of the song's bars.</param>
    public static string Warning(Score song, IReadOnlyList<int> playedOrder)
    {
        var writtenOutBars = playedOrder.GroupBy(bar => bar).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        var bars = song.MasterBars;
        bool playsRepeatsAgain = Enumerable.Range(0, bars.Count).Any(index => JumpsBackOver(bars, index, writtenOutBars));
        return playsRepeatsAgain ? $"{NotWrittenOut} {RepeatsPlayedAgain}" : NotWrittenOut;
    }

    // A written-out repeat between the place the jump goes back to and the jump is played as plain bars both times.
    private static bool JumpsBackOver(IList<MasterBar> bars, int index, List<int> writtenOutBars) =>
        JumpEndings.JumpsBack
            .Where(jump => bars[index].Directions?.Has(jump) == true)
            .Any(jump => JumpCheck.PlacesOf(bars, index, jump) is { } places && writtenOutBars.Any(bar => bar >= places.First && bar <= index));
}
