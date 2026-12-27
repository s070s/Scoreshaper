using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>The six things the "Get started" list in the empty results area ticks off, in the order it shows them.</summary>
public enum GetStartedStep
{
    ChooseFolder,
    Preview,
    Process,
    PlayPart,
    DragPart,
    OpenInEditor,
}

/// <summary>
/// The "Get started" list and the one-time notice after the first finished run. A step is ticked when the real action happens,
/// the cross closes the list, and Help brings it back. All of it is kept in the settings (SeenTips), so an old settings file
/// (no such names) loads as "nothing done, list open, notice not seen".
/// </summary>
public static class GetStartedList
{
    /// <summary>Recorded by the cross on the list; Help removes it again.</summary>
    public const string ClosedName = "get-started-closed";

    /// <summary>Recorded when the green notice "Your first files are ready." was shown.</summary>
    public const string FirstRunNoticeName = "first-run-notice";

    public const string FirstRunNoticeText = "Your first files are ready.";

    private const string StepNamePrefix = "get-started-";

    public static IReadOnlyList<GetStartedStep> Steps { get; } = Enum.GetValues<GetStartedStep>();

    public static string LabelOf(GetStartedStep step) => step switch
    {
        GetStartedStep.ChooseFolder => "Choose your songs folder",
        GetStartedStep.Preview => "Preview",
        GetStartedStep.Process => "Process",
        GetStartedStep.PlayPart => "Play a part",
        GetStartedStep.DragPart => "Drag a part into your music program",
        _ => "Open a part in the Editor",
    };

    private static string NameOf(GetStartedStep step) => StepNamePrefix + step.ToString().ToLowerInvariant();

    public static bool IsDone(WizardSettings settings, GetStartedStep step) => settings.HasSeenTip(NameOf(step));

    /// <summary>Ticks a step. Returns true when it was not ticked before (so the settings need saving).</summary>
    public static bool MarkDone(WizardSettings settings, GetStartedStep step)
    {
        if (IsDone(settings, step))
        {
            return false;
        }

        settings.MarkTipSeen(NameOf(step));
        return true;
    }

    public static int DoneCount(WizardSettings settings) => Steps.Count(step => IsDone(settings, step));

    /// <summary>"2 of 6 done".</summary>
    public static string CountText(WizardSettings settings) => $"{DoneCount(settings)} of {Steps.Count} done";

    public static bool IsClosed(WizardSettings settings) => settings.HasSeenTip(ClosedName);

    /// <summary>The list stands in the empty results table, unless a run or watching goes on or the cross closed it.</summary>
    public static bool ShowsInTable(WizardSettings settings, bool isTableEmpty, bool isBusy) => isTableEmpty && !isBusy && !IsClosed(settings);

    public static void Close(WizardSettings settings) => settings.MarkTipSeen(ClosedName);

    /// <summary>Help: the list shows again, with the steps already ticked.</summary>
    public static void Reopen(WizardSettings settings) => settings.SeenTips.Remove(ClosedName);

    /// <summary>
    /// The green notice shows once, after the first finished Process run that made parts. A Preview writes nothing, a stopped run is
    /// not finished, and a run that made no part has nothing to open.
    /// </summary>
    public static bool ShouldShowFirstRunNotice(WizardSettings settings, bool isPreview, bool wasStopped, int partsMade) =>
        !isPreview && !wasStopped && partsMade > 0 && !settings.HasSeenTip(FirstRunNoticeName);

    public static void MarkFirstRunNoticeSeen(WizardSettings settings) => settings.MarkTipSeen(FirstRunNoticeName);
}
