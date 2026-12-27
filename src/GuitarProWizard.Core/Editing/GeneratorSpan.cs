using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The bars a generator fills: the whole bars from the first to the last selected bar of the first selected track (the lowest track, staff and voice of the
/// selection), with the length of each bar. A generator makes its pattern over <see cref="Ticks"/> and writes it at <see cref="Start"/>
/// (<see cref="WritePatternCommand"/>), so the pattern follows the bars' own lengths.
/// <see cref="OtherBeats"/> are the selected beats with notes in the other voices of these bars.
/// </summary>
internal sealed record GeneratorSpan(Staff Staff, BeatPosition Start, IReadOnlyList<int> BarTicks, IReadOnlyList<SelectedItem> OtherBeats)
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
        var otherBeats = sameStaff.Where(position => position.Voice != first.Voice && Selection.Find(score, position) is { Notes.Count: > 0 })
            .Distinct().Select(position => new SelectedItem(position, null)).ToList();
        return new GeneratorSpan(cursor.Voice.Bar.Staff, new BeatPosition(first.Track, first.Staff, firstBar, first.Voice, 0), barTicks, otherBeats);
    }

    /// <summary>The beats of other voices that a pattern replaces: none for a new track, which leaves the bars as they are.</summary>
    public IReadOnlyList<SelectedItem> ReplacedBy(ToolValues values) => IsNewTrack(values) ? [] : OtherBeats;

    /// <summary>What the preview and the message say about selected notes in another voice of these bars; "" when there are none.</summary>
    public static string OtherVoicesSentence(IReadOnlyList<SelectedItem> beats, bool isReplaced)
    {
        var numbers = beats.Select(item => item.Position.Voice + 1).Distinct().Order().ToList();
        if (numbers.Count == 0)
        {
            return "";
        }

        bool isOne = numbers.Count == 1;
        string list = isOne ? $"{numbers[0]}" : $"{string.Join(", ", numbers.SkipLast(1))} and {numbers[^1]}";
        if (isReplaced)
        {
            return $"The notes of {(isOne ? "voice" : "voices")} {list} in these bars go too.";
        }

        return isOne ? $"Voice {list} of these bars stays as it is." : $"Voices {list} of these bars stay as they are.";
    }

    /// <summary>A preview or a message with one more sentence; either may be "".</summary>
    public static string Joined(string text, string sentence) => string.Join(" ", new[] { text, sentence }.Where(part => part.Length > 0));

    /// <summary>The result of a write, with the sentence added when it was done.</summary>
    public static EditResult Say(EditResult result, string sentence) => result.Success ? result with { Message = Joined(result.Message, sentence) } : result;

    /// <summary>Whether the staff has a string and a fret for the pitch (so a generator never chooses a note the track cannot play).</summary>
    public static bool IsPlayable(Staff staff, int pitch) => StaffPitch.ChooseStrings(staff, [pitch], new HashSet<int>(), 0)[0] is not null;

    /// <summary>The chosen write target is a new track.</summary>
    public static bool IsNewTrack(ToolValues values) => values.Text(TargetKey) == NewTrack;
}
