using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The rules of the Ending window, for the bars from <c>firstBar</c> to <c>lastBar</c> (0-based, ends included): the ticks it opens with
/// (one bit per pass, as <see cref="EndingCommand"/> takes them) and what OK does.
/// </summary>
public sealed class EndingWindowState
{
    /// <summary>The window has the ticks 1. to 8.</summary>
    public const int HighestPass = 8;

    private const string NothingChanged = "The ending was not changed.";

    private readonly EditorScreen screen;
    private readonly int firstBar;
    private readonly int lastBar;

    /// <summary>True when the ticks are a proposal for bars without an ending, so that OK alone writes them.</summary>
    private readonly bool isProposal;

    public EndingWindowState(EditorScreen screen, int firstBar, int lastBar)
    {
        this.screen = screen;
        this.firstBar = firstBar;
        this.lastBar = lastBar;
        int marked = MarkedBars().Select(masterBar => (int)masterBar.AlternateEndings).FirstOrDefault(mask => mask != 0);
        isProposal = marked == 0 && FollowsARepeatEnd();
        Ticks = isProposal ? NextFreePass() : marked;
    }

    /// <summary>The ticks the window opens with.</summary>
    public int Ticks { get; }

    public string Heading => firstBar == lastBar ? $"Ending of bar {firstBar + 1}" : $"Ending of bars {firstBar + 1} to {lastBar + 1}";

    /// <summary>OK with these ticks; no tick takes the ending off.</summary>
    public EditResult Apply(int ticks)
    {
        // Ticks left as they were read from the song change nothing, also when only some of the bars have them.
        bool isLeftAsShown = !isProposal && ticks == Ticks;
        if (isLeftAsShown || MarkedBars().All(masterBar => (int)masterBar.AlternateEndings == ticks))
        {
            return EditResult.Refused(NothingChanged);
        }

        return screen.Apply(new EndingCommand(firstBar, lastBar, ticks));
    }

    private IEnumerable<MasterBar> MarkedBars() => screen.Score.MasterBars.Skip(firstBar).Take(lastBar - firstBar + 1);

    private bool FollowsARepeatEnd() =>
        firstBar > 0 && screen.Score.MasterBars[firstBar - 1].IsRepeatEnd && !screen.Score.MasterBars[firstBar].IsRepeatStart;

    /// <summary>The tick of the first time after the first that no ending of the repeat before names; 0 when all are taken.</summary>
    private int NextFreePass()
    {
        int taken = 0;
        for (int index = firstBar - 1; index >= 0; index--)
        {
            var masterBar = screen.Score.MasterBars[index];
            int mask = (int)masterBar.AlternateEndings;
            taken |= mask;
            // The repeat begins here, or its first ending does: nothing before belongs to it.
            if (masterBar.IsRepeatStart || (mask & 1) != 0)
            {
                break;
            }
        }

        for (int pass = 2; pass <= HighestPass; pass++)
        {
            int tick = 1 << (pass - 1);
            if ((taken & tick) == 0)
            {
                return tick;
            }
        }

        return 0;
    }
}
