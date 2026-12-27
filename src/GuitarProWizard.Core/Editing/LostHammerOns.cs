using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The hammer-ons and pull-offs of notes that stay and lead to a note a delete takes out. They are found before the delete and their mark goes after
/// it, so finishing the bars cannot join them to a later note on the string. Undo needs no step of its own: the delete's snapshot holds the marks of
/// the bars around it, as they were before.
/// </summary>
internal sealed class LostHammerOns
{
    private readonly List<Note> origins;

    private LostHammerOns(List<Note> origins) => this.origins = origins;

    /// <summary>Looks before the change; a mark whose first note is deleted too is not counted.</summary>
    public static LostHammerOns Of(IEnumerable<Note> deleted)
    {
        var taken = deleted.ToHashSet();
        var origins = taken
            .Where(note => note.HammerPullOrigin is { IsHammerPullOrigin: true } origin && origin.HammerPullDestination == note && !taken.Contains(origin))
            .Select(note => note.HammerPullOrigin!)
            .ToList();
        return new LostHammerOns(origins);
    }

    /// <summary>Takes the marks off after a delete that worked and names them in its result; a delete without such a mark keeps its result as it is.</summary>
    public EditResult DropAndSay(EditResult result)
    {
        if (origins.Count == 0)
        {
            return result;
        }

        origins.ForEach(note => note.IsHammerPullOrigin = false);
        var bars = origins.Select(note => note.Beat.Voice.Bar).Distinct().ToList();
        var retied = BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);

        string sentence = LooseJoins.Sentence(origins.Count);
        string message = result.Message.Length > 0 ? $"{result.Message} {sentence}" : sentence;
        var changed = result.ChangedBars.Concat(bars.Concat(retied).Select(bar => (int)bar.Index)).Distinct().Order().ToList();
        return result with { Message = message, ChangedBars = changed };
    }
}
