namespace GuitarProWizard.Core.Audio;

public enum AudioStepState { Waiting, Working, Done }

/// <summary>One line of screen 09: the step, its state, its time ("working" while it runs) and its result.</summary>
public sealed record StepRow(string Name, AudioStepState State, string TimeText, string Result)
{
    /// <summary>The line as a screen reader says it (also the automation name of the list item).</summary>
    public override string ToString() => Spoken;

    /// <summary>What a screen reader says for the line.</summary>
    public string Spoken => State switch
    {
        AudioStepState.Done => $"{Name}, done, {TimeText}, {Result}",
        AudioStepState.Working => $"{Name}, working",
        _ => $"{Name}, waiting",
    };
}

/// <summary>
/// The state of screen 09: the steps of the job (each waiting, working or done), the percent and the time left. The add-on reports
/// the time left only when a step starts or ends, so between reports it counts down from the last report. Times are
/// seconds since the job started, given by the caller (so a test needs no clock).
/// </summary>
public sealed class AudioProgress
{
    private const int ShortWaitSeconds = 5;
    private const int FullPercent = 100;

    private readonly List<StepRow> rows;
    private TimeSpan? reportedLeft;
    private TimeSpan reportedAt;

    public AudioProgress(AudioKind kind)
    {
        rows = StepNamesFor(kind).Select(name => new StepRow(name, AudioStepState.Waiting, "", "")).ToList();
    }

    public IReadOnlyList<StepRow> Rows => rows;

    /// <summary>The steps the job runs for the kind, in order (the names the add-on reports).</summary>
    public static IReadOnlyList<string> StepNamesFor(AudioKind kind) => kind == AudioKind.Drums
        ? [AudioStepNames.Reading, AudioStepNames.Beats, AudioStepNames.DrumHits]
        : [AudioStepNames.Reading, AudioStepNames.Beats, AudioStepNames.Notes, AudioStepNames.CrossCheck];

    /// <summary>Takes one report of the add-on: the line of that step changes, and the time left restarts from the report.</summary>
    public void Apply(AudioStep step, TimeSpan now)
    {
        int index = rows.FindIndex(row => row.Name == step.Name);
        if (index >= 0)
        {
            rows[index] = step.Done
                ? new StepRow(step.Name, AudioStepState.Done, ElapsedText(step.Elapsed), step.Result)
                : new StepRow(step.Name, AudioStepState.Working, "working", step.Result);
        }

        reportedLeft = step.TimeLeft;
        reportedAt = now;
    }

    public bool IsFinished => rows.All(row => row.State == AudioStepState.Done);

    /// <summary>The time left now, or null while the add-on has not given an estimate.</summary>
    public TimeSpan? TimeLeft(TimeSpan now)
    {
        if (IsFinished)
        {
            return TimeSpan.Zero;
        }

        if (reportedLeft is not TimeSpan left)
        {
            return null;
        }

        TimeSpan remaining = left - (now - reportedAt);
        return remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
    }

    /// <summary>The percent done, 0 to 100: the time gone against the time gone plus the time left. Never 100 until every step is done.</summary>
    public int Percent(TimeSpan now)
    {
        if (IsFinished)
        {
            return FullPercent;
        }

        if (TimeLeft(now) is not TimeSpan left || now <= TimeSpan.Zero)
        {
            return 0;
        }

        return Math.Min(FullPercent - 1, (int)(FullPercent * now.TotalSeconds / (now + left).TotalSeconds));
    }

    /// <summary>"About 12 seconds left", "About 2 minutes left", "A few seconds left", or "" while unknown.</summary>
    public string TimeLeftText(TimeSpan now)
    {
        if (TimeLeft(now) is not TimeSpan left)
        {
            return "";
        }

        if (left.TotalSeconds < ShortWaitSeconds)
        {
            return "A few seconds left";
        }

        return left.TotalSeconds < 60
            ? $"About {Math.Round(left.TotalSeconds, MidpointRounding.AwayFromZero)} seconds left"
            : $"About {Math.Round(left.TotalMinutes, MidpointRounding.AwayFromZero)} minutes left";
    }

    private static string ElapsedText(TimeSpan elapsed) =>
        elapsed.TotalSeconds < 1 ? "under 1 s" : $"{Math.Round(elapsed.TotalSeconds)} s";
}
