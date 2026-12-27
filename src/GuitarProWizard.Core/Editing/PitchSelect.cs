using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which notes Select All Above, Below or Between picks, compared with the reference pitch(es).</summary>
public enum PitchSelectKind
{
    Above,
    Below,
    Between,
}

/// <summary>Where Select All Above, Below or Between looks: the selected music, or the whole active track.</summary>
public enum PitchSelectScope
{
    Selection,
    ActiveTrack,
}

/// <summary>
/// Select All Above, Below or Between a reference pitch (MIDI numbers, the sounding pitch like <see cref="NoteFilter"/>). Choices where the task left room:
/// - Above and Below use <c>first</c>; Between uses <c>first</c> and <c>second</c> in either order (the lower one is the low end).
/// - Inclusive keeps notes that are exactly on a reference pitch; not inclusive leaves them out.
/// - Scope Selection searches the selected notes and beats (a selected note is that note only); with nothing selected it searches the active track.
///   Scope ActiveTrack searches the whole active track, whatever is selected.
/// - The result joins the selection the way the mode switch says (<see cref="Selection.CombineByMode"/>); a result with no notes leaves it as it was.
/// </summary>
public static class PitchSelect
{
    /// <summary>The notes that match, in song order.</summary>
    public static IReadOnlyList<SelectedItem> Find(
        Score score, Selection selection, int activeTrack, PitchSelectKind kind, int first, int second, bool isInclusive, PitchSelectScope scope)
    {
        int margin = isInclusive ? 0 : 1;
        int low = Math.Min(first, second);
        int high = Math.Max(first, second);
        var filter = kind switch
        {
            PitchSelectKind.Above => new NoteFilter { LowestPitch = first + margin },
            PitchSelectKind.Below => new NoteFilter { HighestPitch = first - margin },
            _ => new NoteFilter { LowestPitch = low + margin, HighestPitch = high - margin },
        };

        // A range with no pitch left (Between two equal pitches, not inclusive) matches nothing; the filter would call it a mistake.
        if (filter.Problem().Length > 0)
        {
            return [];
        }

        bool isSelectionScope = scope == PitchSelectScope.Selection && !selection.IsEmpty;
        var found = filter.Find(score, isSelectionScope ? selection : null);
        var searched = found.Where(item => isSelectionScope || item.Position.Track == activeTrack).ToList();
        return selection.Takeable(score, searched, isSelectionScope, activeTrack);
    }

    /// <summary>Selects the matching notes in the mode of the switch. "" when the selection changed, else the sentence that says why not.</summary>
    public static string Run(
        Score score, Selection selection, int activeTrack, PitchSelectKind kind, int first, int second, bool isInclusive, PitchSelectScope scope)
    {
        var request = new Request(kind, first, second, isInclusive, scope, "");
        string voiceProblem = VoiceProblem(score, selection, activeTrack, request);
        if (voiceProblem.Length > 0)
        {
            return voiceProblem;
        }

        var found = Find(score, selection, activeTrack, kind, first, second, isInclusive, scope);
        return selection.CombineByMode(score, found);
    }

    private static string VoiceProblem(Score score, Selection selection, int activeTrack, Request request) =>
        selection.OnlyOtherVoicesMatch(
            range => Find(score, range, activeTrack, request.Kind, request.First, request.Second, request.IsInclusive, request.Scope).Count, "note");

    private const string KindKey = "kind";
    private const string FirstKey = "first";
    private const string SecondKey = "second";
    private const string FromSelectedKey = "fromSelected";
    private const string InclusiveKey = "inclusive";
    private const string ScopeKey = "scope";
    private const string ActiveTrackChoice = "Active track";
    private const string SelectionChoice = "Selection";
    private const string NoSelectedNote = "Select a note first, or type the pitch.";

    /// <summary>The settings of the Select by pitch tool dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(KindKey, "Select notes", nameof(PitchSelectKind.Above), nameof(PitchSelectKind.Above), nameof(PitchSelectKind.Below), nameof(PitchSelectKind.Between)).WithKeys("above", "below", "between"),
        ToolField.Pitch(FirstKey, "Reference pitch", "C4").ShownOnlyWhen(values => !values.Flag(FromSelectedKey)),
        ToolField.Toggle(FromSelectedKey, "Take the reference from the selected note", false),
        ToolField.Pitch(SecondKey, "Second pitch", "C5").ShownOnlyWhen(KindKey, nameof(PitchSelectKind.Between)),
        ToolField.Toggle(InclusiveKey, "Include the reference pitches", true),
        ToolField.Choice(ScopeKey, "Look in", ActiveTrackChoice, ActiveTrackChoice, SelectionChoice).WithKeys("active-track", "selection"),
    ];

    /// <summary>Runs the tool with its dialog settings: "" when the selection changed, else the sentence that says why not.</summary>
    public static string RunTool(EditorScreen screen, ToolValues values)
    {
        var request = ReadRequest(screen, values);
        return request.Problem.Length > 0
            ? request.Problem
            : Run(screen.Score, screen.Selection, screen.ActiveTrack, request.Kind, request.First, request.Second, request.IsInclusive, request.Scope);
    }

    /// <summary>The sentence under the settings: how many notes OK would pick.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var request = ReadRequest(screen, values);
        if (request.Problem.Length > 0)
        {
            return request.Problem;
        }

        string voiceProblem = VoiceProblem(screen.Score, screen.Selection, screen.ActiveTrack, request);
        if (voiceProblem.Length > 0)
        {
            return voiceProblem;
        }

        int count = Find(screen.Score, screen.Selection, screen.ActiveTrack, request.Kind, request.First, request.Second, request.IsInclusive, request.Scope).Count;
        return $"{count} {(count == 1 ? "note matches" : "notes match")}.";
    }

    private sealed record Request(PitchSelectKind Kind, int First, int Second, bool IsInclusive, PitchSelectScope Scope, string Problem);

    private static Request ReadRequest(EditorScreen screen, ToolValues values)
    {
        var kind = Enum.Parse<PitchSelectKind>(values.Text(KindKey));
        var scope = values.Text(ScopeKey) == SelectionChoice ? PitchSelectScope.Selection : PitchSelectScope.ActiveTrack;
        int? selectedPitch = values.Flag(FromSelectedKey) ? SelectedNotePitch(screen.Score, screen.Selection) : null;
        string problem = values.Flag(FromSelectedKey) && selectedPitch is null ? NoSelectedNote : "";
        return new Request(kind, selectedPitch ?? TypedPitch(values.Text(FirstKey)), TypedPitch(values.Text(SecondKey)), values.Flag(InclusiveKey), scope, problem);
    }

    /// <summary>The MIDI number of a typed note name; the dialog has checked the name, so the 0 for a bad one is never used.</summary>
    private static int TypedPitch(string name) => NoteNames.TryParse(name, out int pitch) ? pitch : 0;

    /// <summary>The pitch of the earliest selected note in time, in any track and voice (the highest note of a selected beat that holds a chord); null when the selection holds no note.</summary>
    public static int? SelectedNotePitch(Score score, Selection selection)
    {
        // The beat's start in its bar, not its number: beats of two voices have different lengths. The number keeps grace notes first.
        var inTime = selection.Items.Select(item => (Item: item, Beat: Selection.Find(score, item.Position)))
            .OrderBy(found => found.Item.Position.Bar).ThenBy(found => found.Beat?.DisplayStart ?? 0)
            .ThenBy(found => found.Item.Position.Track).ThenBy(found => found.Item.Position.Staff)
            .ThenBy(found => found.Item.Position.Voice).ThenBy(found => found.Item.Position.Beat);
        foreach (var (item, beat) in inTime)
        {
            var notes = beat?.Notes.Where(note => item.IsWholeBeat || Selection.NoteKey(note) == item.NoteKey).ToList();
            if (notes is { Count: > 0 })
            {
                return notes.Max(note => (int)note.RealValue);
            }
        }

        return null;
    }
}
