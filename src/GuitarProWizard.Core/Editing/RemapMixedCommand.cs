using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Remap pitches on a selection of pitched notes and drum hits together, as one undo step: the pitched notes change as
/// <see cref="RemapPitchesCommand"/> does and the drum hits as <see cref="RemapDrumsCommand"/> does. One message names what either part skipped.
/// </summary>
public sealed class RemapMixedCommand(IReadOnlyList<SelectedItem> items, PitchRemap table) : IEditCommand
{
    private const string NoNoteChanges = "No selected note changes with this table.";
    private const string NoDrumChanges = "No selected drum hit changes with this table.";
    private const string NothingChanges = "No selected note or drum hit changes with this table.";
    private const string NothingFoundStart = "No selected ";

    private readonly List<IEditCommand> applied = [];

    public string Description => "Remap pitches";

    public EditResult Apply(Score score)
    {
        applied.Clear();
        IEditCommand[] parts = [new RemapPitchesCommand(PitchedItems(score, items), table), new RemapDrumsCommand(items, table)];
        var results = new List<EditResult>();
        foreach (var part in parts)
        {
            var result = part.Apply(score);
            results.Add(result);
            if (result.Success)
            {
                applied.Add(part);
            }
        }

        if (applied.Count == 0)
        {
            bool isNothing = results[0].Message == NoNoteChanges && results[1].Message == NoDrumChanges;
            return EditResult.Refused(isNothing ? NothingChanges : string.Join(" ", results.Select(result => result.Message).Distinct()));
        }

        // A part that only found nothing to change says so with "No selected ..."; a part that skipped notes keeps its sentence.
        var sentences = results.Select(result => result.Message).Where(sentence => sentence.Length > 0 && !sentence.StartsWith(NothingFoundStart, StringComparison.Ordinal));
        var bars = results.SelectMany(result => result.ChangedBars).Distinct().Order().ToList();
        return EditResult.Done(bars) with { Message = string.Join(" ", sentences) };
    }

    /// <summary>The selected notes and beats that are no drum hits: the part <see cref="RemapPitchesCommand"/> works on.</summary>
    public static IReadOnlyList<SelectedItem> PitchedItems(Score score, IReadOnlyList<SelectedItem> items) =>
        [.. items.Where(item => Selection.Find(score, item.Position) is { } beat && !beat.Voice.Bar.Staff.IsPercussion)];

    public void Undo(Score score)
    {
        foreach (var part in Enumerable.Reverse(applied))
        {
            part.Undo(score);
        }
    }
}
