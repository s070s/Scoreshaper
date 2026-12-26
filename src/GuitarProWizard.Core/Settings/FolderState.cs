namespace GuitarProWizard.Core.Settings;

/// <summary>What the disk said about the songs folder, the save folder and the drive of the save folder.</summary>
public sealed record FolderAnswer(bool SongsFolderExists, bool SaveFolderExists, bool SaveDriveExists, IReadOnlyList<SettingsProblem> Problems)
{
    public bool SaysTheSameAs(FolderAnswer? other) =>
        other is not null
        && (SongsFolderExists, SaveFolderExists, SaveDriveExists) == (other.SongsFolderExists, other.SaveFolderExists, other.SaveDriveExists)
        && Problems.SequenceEqual(other.Problems);
}

/// <summary>
/// What the window last saw of the songs folder and the save folder, asked in the background: a network drive that is away
/// takes seconds to answer. Only one question runs at a time; wishes that come meanwhile lead to one more question.
/// All calls come from one thread (the window's).
/// </summary>
public sealed class FolderState(Func<WizardSettings, FolderAnswer>? look = null, Func<Task>? pause = null, TimeProvider? clock = null)
{
    public const string LookingText = "Looking for the folder…";

    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan ShortestTimeBetweenCounts = TimeSpan.FromSeconds(5);

    private readonly Func<WizardSettings, FolderAnswer> lookAt = look ?? Look;
    private readonly Func<Task> waitWhileTyping = pause ?? (() => Task.Delay(TypingPause));
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private (WizardSettings Settings, string Key, Action Answered) wanted;
    private bool isWanted;
    private bool isStopped;
    private Task asking = Task.CompletedTask;
    private string? answeredKey;
    private FolderAnswer? lastAnswer;
    private DateTimeOffset? countedAt;

    /// <summary>Asks the disk itself; this can take seconds. An empty box is not asked about.</summary>
    public static FolderAnswer Look(WizardSettings settings)
    {
        string songs = FolderPaths.Clean(settings.Input.InputFolder);
        string save = FolderPaths.Clean(settings.Output.OutputFolder);
        return new FolderAnswer(
            songs.Length > 0 && Directory.Exists(songs),
            save.Length > 0 && Directory.Exists(save),
            save.Length > 0 && Directory.Exists(Path.GetPathRoot(save)),
            SettingsValidator.FolderProblems(settings));
    }

    /// <summary>The answer for the folders of these settings, or null while it is not there.</summary>
    public FolderAnswer? AnswerFor(WizardSettings settings)
    {
        // Two empty boxes need no question.
        if (AreBothEmpty(settings))
        {
            return new FolderAnswer(false, false, false, SettingsValidator.FolderProblems(settings));
        }

        return KeyOf(settings) == answeredKey ? lastAnswer : null;
    }

    /// <summary>Asks unless these folders were asked about last; "answered" is called when the answer says something new.</summary>
    public Task AskAsync(WizardSettings settings, Action answered) =>
        KeyOf(settings) == wanted.Key ? asking : AskAgainAsync(settings, answered);

    /// <summary>The disk may say another thing now (a drive came back, a run made the folder). The old answer stays until the new one is in.</summary>
    public Task AskAgainAsync(WizardSettings settings, Action answered)
    {
        wanted = (settings, KeyOf(settings), answered);
        isWanted = !AreBothEmpty(settings);
        if (isWanted && asking.IsCompleted)
        {
            asking = AskWhileWantedAsync();
        }

        return asking;
    }

    /// <summary>The window saw by itself that the save folder is gone.</summary>
    public void SaveFolderIsGone()
    {
        if (lastAnswer is not null)
        {
            lastAnswer = lastAnswer with { SaveFolderExists = false };
        }
    }

    /// <summary>Songs can be copied into a folder without any other change, so they are counted again, but not more often than every 5 seconds.</summary>
    public bool MayCountAgain()
    {
        DateTimeOffset now = time.GetUtcNow();
        if (countedAt is { } last && now - last < ShortestTimeBetweenCounts)
        {
            return false;
        }

        countedAt = now;
        return true;
    }

    /// <summary>The window closes: an answer that is still on its way is not told any more.</summary>
    public void Stop() => isStopped = true;

    private async Task AskWhileWantedAsync()
    {
        while (isWanted && !isStopped)
        {
            // Typing goes on: wait until a pause passes without a new wish.
            do
            {
                isWanted = false;
                await waitWhileTyping();
            }
            while (isWanted);

            var (settings, key, answered) = wanted;
            FolderAnswer answer = await Task.Run(() => LookSafely(settings));
            // A slow answer for an older path is thrown away.
            bool isForOlderPath = key != wanted.Key;
            if (isForOlderPath || isStopped)
            {
                continue;
            }

            bool isNews = key != answeredKey || !answer.SaysTheSameAs(lastAnswer);
            answeredKey = key;
            lastAnswer = answer;
            if (isNews)
            {
                answered();
            }
        }
    }

    /// <summary>A look that fails still answers, so the page does not stay on "Looking for the folder…".</summary>
    private FolderAnswer LookSafely(WizardSettings settings)
    {
        try
        {
            return lookAt(settings);
        }
        catch (Exception error)
        {
            var problem = new SettingsProblem("Input.InputFolder", $"The folders could not be checked: {error.Message}");
            return new FolderAnswer(false, false, false, [problem]);
        }
    }

    private static bool AreBothEmpty(WizardSettings settings) =>
        FolderPaths.Clean(settings.Input.InputFolder).Length == 0 && FolderPaths.Clean(settings.Output.OutputFolder).Length == 0;

    private static string KeyOf(WizardSettings settings) =>
        $"{FolderPaths.Clean(settings.Input.InputFolder)}|{FolderPaths.Clean(settings.Output.OutputFolder)}|{settings.Input.FileTypes.Count == 0}";
}
