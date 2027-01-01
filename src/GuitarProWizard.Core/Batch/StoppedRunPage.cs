using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Core.Batch;

/// <summary>What the Start page shows after a run that could not start, ended with a problem or was stopped before it had a result.</summary>
/// <param name="Notice">The sentence of the red notice; "" for a run that was stopped.</param>
/// <param name="Rows">The results from before the run, to show again.</param>
/// <param name="WaitingKeys">The songs that waited for a key before the run, with the keys already picked.</param>
public sealed record StoppedRun<TRow, TKeyRow>(
    string CardText, string TimeText, string Notice, IReadOnlyList<TRow> Rows, IReadOnlyList<TKeyRow> WaitingKeys);

public static class StoppedRunPage
{
    public const string CouldNotStartText = "The run could not start";
    public const string EndedEarlyText = "The run ended early";
    public const string StoppedText = "Stopped";

    private const string ProblemStart = "The run stopped because of a problem";

    public static StoppedRun<TRow, TKeyRow> For<TRow, TKeyRow>(
        Exception problem, int songsDone, IReadOnlyList<TRow> earlierRows, IReadOnlyList<TKeyRow> earlierKeys)
    {
        bool wasStopped = problem is OperationCanceledException;
        string failedText = songsDone > 0 ? EndedEarlyText : CouldNotStartText;
        string cardText = wasStopped ? StoppedText : failedText;
        string notice = wasStopped ? "" : NoticeFor(problem);
        // No time is left to show for a run that has ended.
        return new StoppedRun<TRow, TKeyRow>(cardText, "", notice, earlierRows, earlierKeys);
    }

    private static string NoticeFor(Exception problem)
    {
        // The run's own check of the settings has its sentences already, such as "The songs folder does not exist".
        if (problem is ArgumentException { ParamName: null })
        {
            return $"{ProblemStart}: {problem.Message}";
        }

        return ErrorText.Describe(problem, ProblemStart, ErrorText.TryAgainOrChooseFolder);
    }
}
