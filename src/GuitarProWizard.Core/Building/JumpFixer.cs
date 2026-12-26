using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// A D.C. goes back to bar 1 of the file it stands in, and a D.S. or To Coda needs its signs there. So a part keeps a jump only when it holds the bars the jump
/// plays between, as they are in the song; else the jump and the signs no other jump needs are taken out, with one note. A speed-up file keeps none.
/// </summary>
internal static class JumpFixer
{
    /// <summary>A jump and the 0-based bar it stands in.</summary>
    internal sealed record Found(int Position, Direction Jump);

    public static IReadOnlyDictionary<(int Bar, Direction Jump), (int First, int Last)?> ReadPlaces(IList<MasterBar> bars)
    {
        var places = new Dictionary<(int Bar, Direction Jump), (int First, int Last)?>();
        for (int index = 0; index < bars.Count; index++)
        {
            foreach (var jump in JumpCheck.Instructions.Where(jump => bars[index].Directions?.Has(jump) == true))
            {
                places[(index, jump)] = JumpCheck.PlacesOf(bars, index, jump);
            }
        }

        return places;
    }

    public static void Apply(
        Score part, IReadOnlyList<int> sourceBars, BarPool pool, bool repeatsWrittenOut, bool isSpeedUp, IReadOnlyList<int>? songBars,
        List<string> warnings)
    {
        bool isWholeSong = sourceBars.SequenceEqual(Enumerable.Range(0, pool.BarCount));
        // The whole song with its repeats written out keeps its jumps too: its bars are all there, some of them again.
        bool isWrittenOutSong = repeatsWrittenOut && sourceBars.Distinct().Count() == pool.BarCount;
        if (!isSpeedUp && (isWholeSong || isWrittenOutSong))
        {
            return;
        }

        var leftOut = TakeOutJumps(part, (position, jump) => !isSpeedUp && IsInPart(new Found(position, jump), sourceBars, pool));
        if (leftOut.Count == 0)
        {
            return;
        }

        // One note; it names the jump back rather than the To Coda that goes with it.
        var named = Named(leftOut);
        int barNumber = songBars?[named.Position] ?? sourceBars[named.Position] + 1;
        string ending = isSpeedUp ? InformationNote.JumpNotInSpeedUp : InformationNote.JumpLeftOut;
        warnings.Add($"{JumpCheck.Words(named.Jump)} at bar {barNumber} {ending}");
    }

    /// <summary>
    /// Takes out of the song every jump that <paramref name="keepsItsWay"/> says no for, every To Coda no kept jump leads to, and the signs that then have
    /// no jump. Returns the jumps taken out, in song order.
    /// </summary>
    internal static List<Found> TakeOutJumps(Score part, Func<int, Direction, bool> keepsItsWay)
    {
        var all = FindJumps(part);
        var kept = all.Where(found => keepsItsWay(found.Position, found.Jump)).ToList();
        // A To Coda is only left through the jump that goes "al Coda".
        kept = kept.Where(found => !IsToCoda(found.Jump) || kept.Any(other => !IsToCoda(other.Jump) && LeadsTo(other.Jump, found.Jump))).ToList();
        var leftOut = all.Except(kept).ToList();
        foreach (var (position, jump) in leftOut)
        {
            part.MasterBars[position].Directions!.Delete(jump);
        }

        RemoveSignsNoJumpNeeds(part, kept);
        return leftOut;
    }

    /// <summary>The jump a note about several names: a jump back rather than a To Coda.</summary>
    internal static Found Named(IReadOnlyList<Found> leftOut) => leftOut.FirstOrDefault(found => !IsToCoda(found.Jump)) ?? leftOut[0];

    private static List<Found> FindJumps(Score part) =>
        [.. part.MasterBars.SelectMany((masterBar, position) =>
            JumpCheck.Instructions.Where(jump => masterBar.Directions?.Has(jump) == true).Select(jump => new Found(position, jump)))];

    private static bool IsToCoda(Direction jump) => jump is Direction.JumpDaCoda or Direction.JumpDaDoubleCoda;

    private static bool LeadsTo(Direction jumpBack, Direction toCoda) => JumpCheck.SignsOf(jumpBack).Intersect(JumpCheck.SignsOf(toCoda)).Any();

    /// <summary>True when the unbroken run of bars around the jump holds every bar it plays between.</summary>
    private static bool IsInPart(Found found, IReadOnlyList<int> sourceBars, BarPool pool)
    {
        if (pool.JumpPlaces.GetValueOrDefault((sourceBars[found.Position], found.Jump)) is not { } places)
        {
            return false;
        }

        int runStart = found.Position;
        while (!PartFixer.StartsAfterGap(sourceBars, runStart))
        {
            runStart--;
        }

        int runEnd = found.Position;
        while (runEnd + 1 < sourceBars.Count && !PartFixer.StartsAfterGap(sourceBars, runEnd + 1))
        {
            runEnd++;
        }

        // A D.C. goes to the file's first bar, so the run has to be the part's first one.
        bool reachesItsStart = !JumpCheck.GoesToStart(found.Jump) || runStart == 0;
        return reachesItsStart && places.First >= sourceBars[runStart] && places.Last <= sourceBars[runEnd];
    }

    private static void RemoveSignsNoJumpNeeds(Score part, IReadOnlyList<Found> kept)
    {
        var needed = kept.SelectMany(found => JumpCheck.SignsOf(found.Jump)).ToHashSet();
        var unneeded = JumpCheck.Targets.Where(sign => !needed.Contains(sign)).ToList();
        foreach (var masterBar in part.MasterBars)
        {
            foreach (var sign in unneeded.Where(sign => masterBar.Directions?.Has(sign) == true))
            {
                masterBar.Directions!.Delete(sign);
            }
        }
    }
}
