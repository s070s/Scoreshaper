using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// alphaTab draws every tempo mark of a bar at its share of the bar's width and never looks at the one before, so the steps of a slow-down
/// lie on top of each other. For a drawing only, the marks without room are hidden; playback and saving keep every one, and the caller shows them again.
/// </summary>
public static class TempoMarkRoom
{
    /// <summary>The share of a bar a mark needs beside its neighbour.</summary>
    private const double ShareOfABarPerMark = 0.25;

    /// <summary>Hides the marks that have no room in their bar; returns them for <see cref="Restore"/>.</summary>
    public static List<Automation> HideCrowded(IEnumerable<MasterBar> bars)
    {
        var hidden = new List<Automation>();
        foreach (var masterBar in bars)
        {
            HideCrowded(masterBar, hidden);
        }

        return hidden;
    }

    /// <summary>
    /// For a printed sheet: first hides each mark without words that only repeats the tempo already in force, then those without room.
    /// The sheet's first mark stays, and so does the first one at or after a place the player jumps to.
    /// </summary>
    /// <param name="hidesCrowded">False for a file that another program lays out: only the repeated marks are hidden.</param>
    public static List<Automation> HideForSheet(Score score, bool hidesCrowded = true)
    {
        var hidden = new List<Automation>();
        double tempoInForce = score.Tempo;
        bool keepsNextMark = true;
        foreach (var masterBar in score.MasterBars)
        {
            keepsNextMark |= IsJumpedTo(masterBar);
            foreach (var mark in masterBar.TempoAutomations.OrderBy(mark => mark.RatioPosition))
            {
                bool onlyRepeats = mark.Value == tempoInForce && string.IsNullOrEmpty(mark.Text);
                tempoInForce = mark.Value;
                if (!mark.IsVisible)
                {
                    continue;
                }

                if (onlyRepeats && !keepsNextMark)
                {
                    Hide(mark, hidden);
                }

                keepsNextMark = false;
            }
        }

        hidden.AddRange(hidesCrowded ? HideCrowded(score.MasterBars) : []);
        return hidden;
    }

    public static void Restore(List<Automation> hidden) => hidden.ForEach(mark => mark.IsVisible = true);

    private static bool IsJumpedTo(MasterBar masterBar) => masterBar.IsRepeatStart || masterBar.AlternateEndings != 0
        || new[] { Direction.TargetSegno, Direction.TargetSegnoSegno, Direction.TargetCoda, Direction.TargetDoubleCoda }
            .Any(sign => masterBar.Directions?.Has(sign) == true);

    /// <summary>Keeps the first and the last mark, and each one between that stands a quarter of the bar from the kept one before it and from the last.</summary>
    private static void HideCrowded(MasterBar masterBar, List<Automation> hidden)
    {
        var shown = masterBar.TempoAutomations.Where(mark => mark.IsVisible).OrderBy(mark => mark.RatioPosition).ToList();
        if (shown.Count < 2)
        {
            return;
        }

        var last = shown[^1];
        var kept = shown[0];
        if (last.RatioPosition - kept.RatioPosition < ShareOfABarPerMark)
        {
            // Only one has room: the last, which is the tempo the music goes on with.
            shown.Take(shown.Count - 1).ToList().ForEach(mark => Hide(mark, hidden));
            return;
        }

        foreach (var mark in shown.Skip(1).Take(shown.Count - 2))
        {
            bool hasRoom = mark.RatioPosition - kept.RatioPosition >= ShareOfABarPerMark && last.RatioPosition - mark.RatioPosition >= ShareOfABarPerMark;
            if (hasRoom)
            {
                kept = mark;
                continue;
            }

            Hide(mark, hidden);
        }
    }

    private static void Hide(Automation mark, List<Automation> hidden)
    {
        mark.IsVisible = false;
        hidden.Add(mark);
    }
}
