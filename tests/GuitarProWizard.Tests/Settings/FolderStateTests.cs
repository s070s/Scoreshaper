using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The folders are asked about in the background, once, and an old answer never counts for a new path.</summary>
public sealed class FolderStateTests
{
    private static WizardSettings SettingsFor(string input, string output = "")
    {
        var settings = new WizardSettings();
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        return settings;
    }

    private static FolderAnswer Answer(bool exists = true) => new(exists, exists, exists, []);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task TwoQuickChanges_AskTheDiskOnce()
    {
        var asked = new List<string>();
        var typing = new TaskCompletionSource();
        var folders = new FolderState(
            settings =>
            {
                asked.Add(settings.Input.InputFolder);
                return Answer();
            },
            () => typing.Task);
        int answers = 0;

        Task first = folders.AskAsync(SettingsFor(@"Z:\Son"), () => answers++);
        Task second = folders.AskAsync(SettingsFor(@"Z:\Songs"), () => answers++);
        typing.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal([@"Z:\Songs"], asked);
        Assert.Equal(1, answers);
    }

    [Fact]
    public async Task SlowAnswerForAnOlderPath_IsThrownAway()
    {
        using var oldPathAnswers = new ManualResetEventSlim();
        var oldPathIsAsked = new TaskCompletionSource();
        var folders = new FolderState(
            settings =>
            {
                if (settings.Input.InputFolder != @"Z:\Old")
                {
                    return Answer(exists: false);
                }

                oldPathIsAsked.SetResult();
                oldPathAnswers.Wait(TimeSpan.FromSeconds(30));
                return Answer();
            },
            () => Task.CompletedTask);
        int answers = 0;

        Task slow = folders.AskAsync(SettingsFor(@"Z:\Old"), () => answers++);
        await oldPathIsAsked.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Task newest = folders.AskAsync(SettingsFor(@"C:\New"), () => answers++);
        Assert.Null(folders.AnswerFor(SettingsFor(@"C:\New")));
        oldPathAnswers.Set();
        await newest;
        await slow;

        Assert.Equal(1, answers);
        Assert.Null(folders.AnswerFor(SettingsFor(@"Z:\Old")));
        Assert.False(folders.AnswerFor(SettingsFor(@"C:\New"))!.SongsFolderExists);
    }

    [Fact]
    public async Task UntilTheAnswerIsIn_ThereIsNone()
    {
        var typing = new TaskCompletionSource();
        var folders = new FolderState(_ => Answer(), () => typing.Task);

        Task asking = folders.AskAsync(SettingsFor(@"C:\Songs"), () => { });
        Assert.Null(folders.AnswerFor(SettingsFor(@"C:\Songs")));
        typing.SetResult();
        await asking;

        Assert.NotNull(folders.AnswerFor(SettingsFor(@"C:\Songs")));
    }

    [Fact]
    public async Task SameFolders_AreNotAskedAgain_UntilTheCallerSaysSo()
    {
        int looks = 0;
        var folders = new FolderState(
            _ =>
            {
                looks++;
                return Answer();
            },
            () => Task.CompletedTask);

        await folders.AskAsync(SettingsFor(@"C:\Songs"), () => { });
        await folders.AskAsync(SettingsFor(@"C:\Songs"), () => { });
        Assert.Equal(1, looks);

        await folders.AskAgainAsync(SettingsFor(@"C:\Songs"), () => { });
        Assert.Equal(2, looks);
    }

    [Fact]
    public async Task AFolderThatCameLater_IsTold_AndTheSameAnswerTellsNothing()
    {
        bool isThere = false;
        var folders = new FolderState(_ => Answer(isThere), () => Task.CompletedTask);
        WizardSettings settings = SettingsFor(@"C:\Songs", @"C:\Out");
        int answers = 0;
        await folders.AskAsync(settings, () => answers++);

        // A run made the save folder: no setting changed.
        isThere = true;
        await folders.AskAgainAsync(settings, () => answers++);
        await folders.AskAgainAsync(settings, () => answers++);

        Assert.Equal(2, answers);
        Assert.True(folders.AnswerFor(settings)!.SaveFolderExists);
    }

    [Fact]
    public async Task ThreeWishesDuringOneSlowQuestion_AskOnlyOnceMore()
    {
        using var disk = new ManualResetEventSlim();
        var isAsked = new TaskCompletionSource();
        int looks = 0;
        var folders = new FolderState(
            _ =>
            {
                looks++;
                isAsked.TrySetResult();
                disk.Wait(TimeSpan.FromSeconds(30));
                return Answer();
            },
            () => Task.CompletedTask);
        WizardSettings settings = SettingsFor(@"Z:\Songs");

        Task asking = folders.AskAsync(settings, () => { });
        await isAsked.Task.WaitAsync(TimeSpan.FromSeconds(30));
        for (int wish = 0; wish < 3; wish++)
        {
            _ = folders.AskAgainAsync(settings, () => { });
        }

        disk.Set();
        await asking;

        Assert.Equal(2, looks);
    }

    [Fact]
    public async Task TwoEmptyBoxes_AskNothing_AndAreNotLookedFor()
    {
        int looks = 0;
        var folders = new FolderState(
            _ =>
            {
                looks++;
                return Answer();
            },
            () => Task.CompletedTask);

        await folders.AskAsync(SettingsFor(""), () => { });
        await folders.AskAgainAsync(SettingsFor(""), () => { });

        Assert.Equal(0, looks);
        Assert.NotNull(folders.AnswerFor(SettingsFor("")));
    }

    [Fact]
    public async Task AFailingLook_StillAnswers()
    {
        var folders = new FolderState(_ => throw new IOException("The drive is gone."), () => Task.CompletedTask);

        await folders.AskAsync(SettingsFor(@"Z:\Songs"), () => { });

        Assert.NotEmpty(folders.AnswerFor(SettingsFor(@"Z:\Songs"))!.Problems);
    }

    [Fact]
    public async Task ASaveFolderSeenGone_IsToldWhenItIsBack()
    {
        var folders = new FolderState(_ => Answer(), () => Task.CompletedTask);
        WizardSettings settings = SettingsFor(@"C:\Songs", @"C:\Out");
        int answers = 0;
        await folders.AskAsync(settings, () => answers++);

        folders.SaveFolderIsGone();
        Assert.False(folders.AnswerFor(settings)!.SaveFolderExists);
        await folders.AskAgainAsync(settings, () => answers++);

        Assert.Equal(2, answers);
    }

    [Fact]
    public void SongsAreCountedAgain_AtMostEveryFiveSeconds()
    {
        var clock = new Clock();
        var folders = new FolderState(clock: clock);

        Assert.True(folders.MayCountAgain());
        clock.Now = clock.Now.AddSeconds(4);
        Assert.False(folders.MayCountAgain());
        clock.Now = clock.Now.AddSeconds(1);
        Assert.True(folders.MayCountAgain());
    }

    [Theory]
    [InlineData("MainViewModel.FrontPage.cs", "private void LookAtFoldersAgain(", "AskFoldersAgain();")]
    [InlineData("MainViewModel.FrontPage.cs", "public void WindowActivated(", "LookAtFoldersAgain()")]
    [InlineData("MainViewModel.FrontPage.cs", "partial void OnSelectedAreaChanged(", "LookAtFoldersAgain();")]
    [InlineData("MainViewModel.cs", "private void OnOwnPropertyChanged(", "AskFoldersAgain();")]
    [InlineData("MainViewModel.cs", "private async Task AskAndCleanOutputFolderAsync(", "AskFoldersAgain();")]
    [InlineData("MainViewModel.Run.cs", "private async Task UndoDeleteAsync(", "AskFoldersAgain();")]
    [InlineData("MainViewModel.cs", "private void OpenOutputFolder(", "folders.SaveFolderIsGone();")]
    public void TheWindow_AsksAtEveryMoment(string file, string method, string call) =>
        Assert.Contains(call, AppSource.Method(AppSource.File("ViewModels", file), method));

    [Fact]
    public void OneTypedLetter_ChecksTheSettingsOnce()
    {
        string source = AppSource.Method(AppSource.File("ViewModels", "MainViewModel.cs"), "private void OnSettingsChanged(");

        Assert.Contains("if (eventArgs.PropertyName == nameof(SettingsViewModel.FileNameExample))\n        {\n            return;", source);
    }

    [Fact]
    public void TheFileNameExample_DoesNotAskTheDiskOnTheWindowsThread()
    {
        string source = AppSource.Method(AppSource.File("ViewModels", "SettingsViewModel.More.cs"), "private string FirstSongName(");

        Assert.DoesNotContain("Directory.", source);
        Assert.Contains("FindExampleSongAsync(", source);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData(@"C:\No such folder ss", "")]
    [InlineData(@"C:\Windows", @"C:\Windows\Out")]
    [InlineData(@"C:\Windows\System32", @"C:\Windows")]
    public void Validator_GivesTheSameSentences_WithAGivenAnswer(string input, string output)
    {
        WizardSettings settings = SettingsFor(input, output);

        var withAnswer = SettingsValidator.Validate(settings, FolderState.Look(settings).Problems);

        Assert.Equal(SettingsValidator.Validate(settings), withAnswer);
    }

    [Theory]
    [InlineData("MainViewModel.cs", "private void CheckSettings(")]
    [InlineData("MainViewModel.FrontPage.cs", "private void ShowStepStates(")]
    [InlineData("MainViewModel.FrontPage.cs", "private void CountSongs(")]
    [InlineData("MainViewModel.FrontPage.cs", "private void CountSongsAgain(")]
    [InlineData("MainViewModel.cs", "private void OnOwnPropertyChanged(")]
    public void TheWindow_DoesNotAskTheDiskItself(string file, string method)
    {
        string source = AppSource.Method(AppSource.File("ViewModels", file), method);

        Assert.DoesNotContain("Directory.Exists", source);
        Assert.DoesNotContain("SettingsValidator.Validate(current)", source);
    }
}
