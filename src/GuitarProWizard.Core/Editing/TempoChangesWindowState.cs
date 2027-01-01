using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One line of the Tempo changes window: the bar (counted from 1), a tempo of that bar, the beat it stands on (1 is the start of the bar) and the
/// place of its mark in the bar as the song keeps it (0 to 1), by which the mark is found again.
/// </summary>
public sealed record TempoChangeRow(int Bar, double BeatsPerMinute, double Beat = 1, double RatioPosition = 0)
{
    /// <summary>A mark this close to a beat stands on it.</summary>
    private const double OnTheBeat = 0.01;

    public string TempoText => BeatsPerMinute.ToString(EditorSidePanel.TempoFormat, CultureInfo.InvariantCulture);

    /// <summary>"3" on a beat, "after 3" between two beats.</summary>
    public string BeatText => IsOnBeat ? BeatNumber : $"after {BeatNumber}";

    /// <summary>What a screen reader reads for the row.</summary>
    public override string ToString() => RatioPosition <= 0 ? $"Bar {Bar}, tempo {TempoText}" : $"Bar {Bar}, {BeatWords}, tempo {TempoText}";

    private string BeatWords => IsOnBeat ? $"beat {BeatNumber}" : $"after beat {BeatNumber}";

    private bool IsOnBeat => Math.Abs(Beat - Math.Round(Beat)) < OnTheBeat;

    private string BeatNumber => (IsOnBeat ? Math.Round(Beat) : Math.Floor(Beat)).ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// The logic of the Tempo changes window (Tools menu): the first bar and every tempo mark, as rows of bar, beat and tempo, at most
/// <see cref="MostRows"/> of them. Changing or removing a row runs <see cref="TempoCommand"/> on the song, one undo step each, and reads the rows again.
/// A tempo in the middle of a bar is listed with its beat and is changed or removed the same way.
/// </summary>
public sealed class TempoChangesWindowState
{
    /// <summary>The id of the tool that opens the window (the runner shows the window for it).</summary>
    public const string ToolId = "tempo-changes";

    public const int MostRows = 400;

    private readonly EditorScreen screen;
    private readonly (int Bar, double RatioPosition)? wantedMark;

    public TempoChangesWindowState(EditorScreen screen)
    {
        this.screen = screen;
        wantedMark = screen.TempoMarkToShow;
        screen.TempoMarkToShow = null;
        Refresh();
    }

    /// <summary>The first <see cref="MostRows"/> tempo marks, in song order.</summary>
    public IReadOnlyList<TempoChangeRow> Rows { get; private set; } = [];

    /// <summary>How many tempo marks the song has, also those that are not listed.</summary>
    public int Total { get; private set; }

    /// <summary>
    /// The row the window opens on: the last listed one whose bar is not after the cursor's bar, the tempo in force there. A typed
    /// tempo then changes the place the user is at, not the start of the song.
    /// </summary>
    public TempoChangeRow? StartRow => WantedRow() ?? Rows.LastOrDefault(row => row.Bar <= TempoTool.BarOf(screen) + 1);

    /// <summary>The row of the mark that was clicked in the music, when the window was opened that way.</summary>
    private TempoChangeRow? WantedRow() =>
        wantedMark is { } mark ? Rows.FirstOrDefault(row => row.Bar == mark.Bar + 1 && row.RatioPosition == mark.RatioPosition) : null;

    /// <summary>The sentence above the list: how many marks there are, and that only the first ones are shown when there are more than the window lists.</summary>
    public string Heading => Total > MostRows
        ? $"The song has {Total} tempo marks; showing the first {MostRows}."
        : $"The song has {Total} tempo {(Total == 1 ? "mark" : "marks")}.";

    /// <summary>
    /// Gives the bar (counted from 1), or the mark at <paramref name="ratioPosition"/> inside it, the typed tempo (a comma or a point for decimals);
    /// refused with the command's sentence.
    /// </summary>
    public EditResult Edit(int bar, string text, double ratioPosition = 0)
    {
        if (!EditorSidePanel.TryReadTempo(text, out double tempo))
        {
            return EditResult.Refused(EditorSidePanel.NoTempo);
        }

        if (TempoAlready.IsThere(screen.Score, bar - 1, tempo, ratioPosition))
        {
            return TempoAlready.Refusal(bar - 1);
        }

        string tempoText = tempo.ToString(EditorSidePanel.TempoFormat, CultureInfo.InvariantCulture);
        return Run(new TempoCommand(bar - 1, tempo, ratioPosition), $"Bar {bar} now has tempo {tempoText}.");
    }

    /// <summary>Takes the tempo off the bar (counted from 1), so it plays the tempo of the bar before; the first bar cannot be taken off.</summary>
    public EditResult Remove(int bar, double ratioPosition = 0) => Run(TempoCommand.Remove(bar - 1, ratioPosition), $"Took the tempo off bar {bar}.");

    /// <summary>
    /// The row to choose once the list is read again: the one of the same mark, else the next one after it (after a Remove), else the last one;
    /// the first one when none was chosen. Null when there is no row.
    /// </summary>
    public TempoChangeRow? RowToPick(TempoChangeRow? wasPicked)
    {
        if (wasPicked is null)
        {
            return Rows.Count > 0 ? Rows[0] : null;
        }

        // The rows are in song order, so the first one at or behind the mark is the mark itself or the one that took its place.
        var atOrBehind = Rows.FirstOrDefault(row => (row.Bar, row.RatioPosition).CompareTo((wasPicked.Bar, wasPicked.RatioPosition)) >= 0);
        return atOrBehind ?? (Rows.Count > 0 ? Rows[^1] : null);
    }

    /// <summary>Runs the change; when it worked, the message starts with what was done, so the window can say it.</summary>
    private EditResult Run(TempoCommand command, string done)
    {
        var result = screen.Apply(command);
        if (!result.Success)
        {
            return result;
        }

        Refresh();
        return result with { Message = $"{done} {result.Message}".TrimEnd() };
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

            rows.AddRange(InsideRows(score.MasterBars[bar]));
        }

        return rows;
    }

    private static IEnumerable<TempoChangeRow> InsideRows(MasterBar masterBar)
    {
        double beatTicks = 4.0 * MeterGrid.QuarterTicks / masterBar.TimeSignatureDenominator;
        double barBeats = masterBar.CalculateDuration() / beatTicks;
        return masterBar.TempoAutomations
            .Where(mark => mark.RatioPosition > 0 && mark.Value > 0)
            .OrderBy(mark => mark.RatioPosition)
            .Select(mark => new TempoChangeRow((int)masterBar.Index + 1, mark.Value, 1 + (mark.RatioPosition * barBeats), mark.RatioPosition));
    }
}
