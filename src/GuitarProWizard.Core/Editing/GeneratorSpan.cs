using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The bars a generator fills: the whole bars from the first to the last selected bar of the first selected track (the lowest track, staff and voice of the
/// selection), with the length of each bar. A generator makes its pattern over <see cref="Ticks"/> and writes it at <see cref="Start"/>
/// (<see cref="WritePatternCommand"/>), so the pattern follows the bars' own lengths.
/// </summary>
internal sealed record GeneratorSpan(Staff Staff, BeatPosition Start, IReadOnlyList<int> BarTicks)
{
    /// <summary>The "Selected bars" or "New track" choice every generator offers.</summary>
    public const string SelectedBars = "Selected bars (replace)";

    public const string NewTrack = "New track";

    public const string TargetKey = "target";

    public static ToolField TargetField { get; } = ToolField.Choice(TargetKey, "Write into", SelectedBars, SelectedBars, NewTrack).WithKeys("selected-bars", "new-track");

    public int Ticks => BarTicks.Sum();

    /// <summary>The span of the selection, or null with the sentence that says why there is none.</summary>
    public static GeneratorSpan? From(Score score, IReadOnlyList<SelectedItem> items, out string problem)
    {
        var first = items.Select(item => item.Position).OrderBy(position => position.Track).ThenBy(position => position.Staff).ThenBy(position => position.Voice)
            .ThenBy(position => position.Bar).FirstOrDefault();
        if (first is null || Selection.Find(score, first) is not { } cursor)
        {
            problem = "Select the bars the pattern goes into.";
            return null;
        }

        var sameStaffItems = items.Where(item => item.Position.Track == first.Track && item.Position.Staff == first.Staff).ToList();
        problem = BarChoice.GapProblem(sameStaffItems, [cursor.Voice.Bar.Staff]);
        if (problem.Length > 0)
        {
            return null;
        }

        var sameStaff = sameStaffItems.Select(item => item.Position).ToList();
        int firstBar = sameStaff.Min(position => position.Bar);
        int lastBar = sameStaff.Max(position => position.Bar);
        var barTicks = Enumerable.Range(firstBar, lastBar - firstBar + 1).Select(bar => (int)score.MasterBars[bar].CalculateDuration()).ToList();
        problem = "";
        return new GeneratorSpan(cursor.Voice.Bar.Staff, new BeatPosition(first.Track, first.Staff, firstBar, first.Voice, 0), barTicks);
    }

    /// <summary>Whether the staff has a string and a fret for the pitch (so a generator never chooses a note the track cannot play).</summary>
    public static bool IsPlayable(Staff staff, int pitch) => StaffPitch.ChooseStrings(staff, [pitch], new HashSet<int>(), 0)[0] is not null;

    /// <summary>The chosen write target is a new track.</summary>
    public static bool IsNewTrack(ToolValues values) => values.Text(TargetKey) == NewTrack;
}
