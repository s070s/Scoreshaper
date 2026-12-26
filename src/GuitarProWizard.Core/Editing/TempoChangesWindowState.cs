using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>One line of the Tempo changes window: the bar (counted from 1) and the tempo it starts with.</summary>
public sealed record TempoChangeRow(int Bar, double BeatsPerMinute)
{
    public string TempoText => BeatsPerMinute.ToString(EditorSidePanel.TempoFormat, CultureInfo.InvariantCulture);

    /// <summary>What a screen reader reads for the row.</summary>
    public override string ToString() => $"Bar {Bar}, tempo {TempoText}";
}

/// <summary>
/// The logic of the Tempo changes window (Tools menu): the first bar and every bar that starts with a tempo of its own, as rows of bar and tempo, at most
/// <see cref="MostRows"/> of them. Changing or removing a row runs <see cref="TempoCommand"/> on the song, one undo step each, and reads the rows again.
/// A tempo in the middle of a bar is not listed: the Tempo command does not touch it.
/// </summary>
public sealed class TempoChangesWindowState
{
    /// <summary>The id of the tool that opens the window (the runner shows the window for it).</summary>
    public const string ToolId = "tempo-changes";

    public const int MostRows = 400;

    private readonly EditorScreen screen;

    public TempoChangesWindowState(EditorScreen screen)
    {
        this.screen = screen;
        Refresh();
    }

    /// <summary>The first <see cref="MostRows"/> tempo changes, in song order.</summary>
    public IReadOnlyList<TempoChangeRow> Rows { get; private set; } = [];

    /// <summary>How many tempo changes the song has, also those that are not listed.</summary>
    public int Total { get; private set; }

    /// <summary>The sentence above the list: how many changes there are, and that only the first ones are shown when there are more than the window lists.</summary>
    public string Heading => Total > MostRows
        ? $"The song has {Total} tempo changes; showing the first {MostRows}."
        : $"The song has {Total} {(Total == 1 ? "tempo" : "tempo changes")}.";

    /// <summary>Gives the bar (counted from 1) the typed tempo (a comma or a point for decimals); refused with the command's sentence.</summary>
    public EditResult Edit(int bar, string text)
    {
        if (!EditorSidePanel.TryReadTempo(text, out double tempo))
        {
            return EditResult.Refused(EditorSidePanel.NoTempo);
        }

        return Run(new TempoCommand(bar - 1, tempo));
    }

    /// <summary>Takes the tempo off the bar (counted from 1), so it plays the tempo of the bar before; the first bar cannot be taken off.</summary>
    public EditResult Remove(int bar) => Run(TempoCommand.Remove(bar - 1));

    private EditResult Run(TempoCommand command)
    {
        var result = screen.Apply(command);
        if (result.Success)
        {
            Refresh();
        }

        return result;
    }

    private void Refresh()
    {
        var all = ReadRows(screen.Score);
        Total = all.Count;
        Rows = [.. all.Take(MostRows)];
    }

    private static List<TempoChangeRow> ReadRows(Score score)
    {
        var rows = new List<TempoChangeRow>();
        for (int bar = 0; bar < score.MasterBars.Count; bar++)
        {
            var startMark = score.MasterBars[bar].TempoAutomations.LastOrDefault(mark => mark.RatioPosition <= 0 && mark.Value > 0);
            if (startMark is not null || bar == 0)
            {
                rows.Add(new TempoChangeRow(bar + 1, startMark?.Value ?? RollPlayLine.TempoAtStartOf(score, bar)));
            }
        }

        return rows;
    }
}
