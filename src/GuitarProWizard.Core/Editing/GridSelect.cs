using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>The distance between the grid points: the beat of the bar's time signature, or a fixed subdivision.</summary>
public enum GridUnit
{
    Beat,
    Eighth,
    Sixteenth,
    EighthTriplet,
    SixteenthTriplet,
}

/// <summary>Which of the grid points count: the first, third ... (as people count) or the second, fourth ...</summary>
public enum GridParity
{
    Odd,
    Even,
}

/// <summary>
/// Select on Odd/Even Beats: picks the notes (or rests) that sit on the odd or the even points of a grid, counted from the start of each bar
/// (so the first point of every bar is odd, whatever the bar before it did). It uses the grid rule of <see cref="NoteFilter"/>. Choices where the task left room:
/// - Beat is the note value of the time signature's lower number (4/4 = a quarter, 6/8 = an eighth, 3840 divided by it in ticks); each bar uses its own.
/// - A beat counts when it starts on a grid point; a beat between two points is never picked, odd or even.
/// - Range: the selected notes and beats (a selected note is that note only); with nothing selected, the active track.
/// </summary>
public static class GridSelect
{
    private const int WholeNoteTicks = 3840;
    private const int EighthTicks = 480;
    private const int SixteenthTicks = 240;
    private const int EighthTripletTicks = 320;
    private const int SixteenthTripletTicks = 160;

    /// <summary>The distance between grid points in ticks for a bar in the given time signature (the lower number, 1 or more).</summary>
    public static int TicksOf(GridUnit unit, int timeSignatureDenominator) => unit switch
    {
        GridUnit.Eighth => EighthTicks,
        GridUnit.Sixteenth => SixteenthTicks,
        GridUnit.EighthTriplet => EighthTripletTicks,
        GridUnit.SixteenthTriplet => SixteenthTripletTicks,
        _ => WholeNoteTicks / Math.Max(1, timeSignatureDenominator),
    };

    /// <summary>The notes or rests on the odd (or even) grid points, in song order.</summary>
    public static IReadOnlyList<SelectedItem> Find(Score score, Selection selection, int activeTrack, GridUnit unit, GridParity parity, NoteFilterTarget target)
    {
        bool isSelectionRange = !selection.IsEmpty;
        var found = new List<SelectedItem>();

        // Bars with another time signature have another beat, so the beat grid runs once per beat length and keeps the bars that have it.
        var bars = score.MasterBars.Select(bar => (int)bar.TimeSignatureDenominator).Distinct().ToList();
        foreach (int denominator in unit == GridUnit.Beat ? bars : [bars.FirstOrDefault(4)])
        {
            int gridTicks = TicksOf(unit, denominator);
            var filter = new NoteFilter { Target = target, GridTicks = gridTicks, GridStep = 2, GridOffset = parity == GridParity.Odd ? 0 : 1 };
            found.AddRange(filter.Find(score, isSelectionRange ? selection : null).Where(item =>
                (isSelectionRange || item.Position.Track == activeTrack)
                && (unit != GridUnit.Beat || TicksOf(unit, (int)score.MasterBars[item.Position.Bar].TimeSignatureDenominator) == gridTicks)));
        }

        return found
            .OrderBy(item => item.Position.Track).ThenBy(item => item.Position.Staff).ThenBy(item => item.Position.Bar)
            .ThenBy(item => item.Position.Voice).ThenBy(item => item.Position.Beat).ToList();
    }

    /// <summary>Selects the odd (or even) points in the mode of the switch. "" when the selection changed, else the sentence that says why not.</summary>
    public static string Run(Score score, Selection selection, int activeTrack, GridUnit unit, GridParity parity, NoteFilterTarget target) =>
        selection.CombineByMode(score, Find(score, selection, activeTrack, unit, parity, target));
}
