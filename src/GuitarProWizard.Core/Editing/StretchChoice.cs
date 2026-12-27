using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A command that writes one value from a place on, up to the next other value: time signature, key, clef, loudness. The song keeps no sign where
/// such a stretch began, only the value of each bar or beat.
/// </summary>
internal interface IStretchCommand : IEditCommand
{
    /// <summary>The first bar the command writes.</summary>
    int FirstBar { get; }

    /// <summary>True after Apply was refused only because the song has the chosen value at this place already (or no sign of its own to take off).</summary>
    bool IsThereAlready { get; }

    /// <summary>True when the other command is the same kind of choice at the same place.</summary>
    bool IsSamePlace(IEditCommand other);

    /// <summary>What was chosen, to compare with another choice at the same place.</summary>
    object Chosen { get; }
}

/// <summary>
/// A choice that is tried and then changed at the same place starts from the song as it was before the first try, else it would take along the later
/// stretch that had the tried value already. The step before is taken back and the new choice made in one undo step (<see cref="ReplaceLastStepCommand"/>).
/// </summary>
internal static class StretchChoice
{
    /// <summary>The command as it goes to the history: itself, or with the choice before it taken back.</summary>
    public static IEditCommand Ready(EditHistory history, IEditCommand command)
    {
        if (command is not IStretchCommand choice)
        {
            return command;
        }

        var (before, own) = LastChoice(history.LastCommand);
        if (before is null || own is null || !choice.IsSamePlace(own))
        {
            return command;
        }

        // The same value once more: the plain command refuses it, as it is there already.
        if (own is IStretchCommand last && last.Chosen.Equals(choice.Chosen))
        {
            return command;
        }

        // The slur step goes inside, so the next choice can take back the new one with its slurs.
        return new ReplaceLastStepCommand(before, new SlurStepCommand(command));
    }

    /// <summary>
    /// For a first choice whose stretch now runs into a later one that had the same value: "Bars 36 to 64 are all in 3/4 now, because 3/4 stood at bar
    /// 49 already." <paramref name="lastBar"/> counts from 1, <paramref name="barIndex"/> from 0.
    /// </summary>
    public static string RunsOnSentence(int barIndex, int lastBar, string value, string reason) =>
        $"Bars {barIndex + 1} to {lastBar} are all in {value} now, because {reason} already.";

    /// <summary>What takes the last choice back (<c>Before</c>), and the plain command that made it (<c>Own</c>).</summary>
    private static (IEditCommand? Before, IEditCommand? Own) LastChoice(IEditCommand? last)
    {
        var inner = last is SlurStepCommand step ? step.Inner : last;
        return inner is ReplaceLastStepCommand replaced ? (replaced.NowStep, replaced.Now) : (last, inner);
    }
}
