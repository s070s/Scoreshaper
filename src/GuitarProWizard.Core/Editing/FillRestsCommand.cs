using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Fill with rests: the empty end of every selected bar that is shorter than its time signature is filled with rests grouped by the time signature
/// (<see cref="RestGrouping"/>), one voice at a time, in every selected track. Each voice is filled by <see cref="FillBarCommand"/>. A bar that is
/// already full, a bar that is too long and a voice with no notes or rests are left. Refused: nothing selected, and a selection with no bar that has room.
/// Undo takes the rests out again, bar by bar.
/// </summary>
public sealed class FillRestsCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private List<FillBarCommand> applied = [];

    public string Description => "Fill with rests";

    public EditResult Apply(Score score)
    {
        applied = [];
        if (items.Count == 0)
        {
            return EditResult.Refused("Select notes or rests first.");
        }

        var selectedVoices = items.Select(item => (item.Position.Track, item.Position.Staff, item.Position.Bar, item.Position.Voice)).ToHashSet();
        var shortBars = BarRules.FindLengthProblems(score)
            .Where(problem => !problem.IsTooLong && selectedVoices.Contains((problem.TrackIndex, problem.StaffIndex, problem.BarIndex, problem.VoiceIndex))).ToList();
        if (shortBars.Count == 0)
        {
            return EditResult.Refused("No selected bar has room for more rests.");
        }

        var changedBars = new SortedSet<int>();
        foreach (var problem in shortBars)
        {
            var command = new FillBarCommand(new BeatPosition(problem.TrackIndex, problem.StaffIndex, problem.BarIndex, problem.VoiceIndex, 0), Duration.Quarter, true);
            var result = command.Apply(score);
            if (!result.Success)
            {
                Undo(score);
                return result;
            }

            applied.Add(command);
            changedBars.UnionWith(result.ChangedBars);
        }

        return EditResult.Done([.. changedBars]) with { Message = HeldNotes.StruckSentence(applied.Sum(command => command.StruckNotes)) };
    }

    public void Undo(Score score)
    {
        foreach (var command in Enumerable.Reverse(applied))
        {
            command.Undo(score);
        }

        applied = [];
    }
}
