using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Playback;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Closing the app window asks about the Editor's changes on every close (R1-C18-002).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class EditorCloseGuardTests
{
    private readonly EditHistory history = new(TestSongs.FromAlphaTex(":4 0.6 0.6 0.6 0.6 |"));
    private int questions;
    private bool answer = true;
    private bool isStillTyped;

    private EditorCloseGuard Guard() => new(TakeTypedValue, () =>
    {
        questions++;
        return answer;
    });

    private void TakeTypedValue()
    {
        if (isStillTyped)
        {
            history.Do(new SmallChange());
            isStillTyped = false;
        }
    }

    private sealed class SmallChange : IEditCommand
    {
        public string Description => "Small change";

        public EditResult Apply(Score score) => EditResult.Done([]);

        public void Undo(Score score)
        {
        }
    }

    [Fact]
    public void AfterDontSave_TheCloseThatWaitedForTheRun_DoesNotAskAgain()
    {
        var guard = Guard();

        Assert.True(guard.ConfirmClose(isWaitingForRun: false, isRecording: false));
        Assert.True(guard.ConfirmClose(isWaitingForRun: true, isRecording: false));

        Assert.Equal(1, questions);
    }

    [Fact]
    public void AfterANewEdit_TheCloseThatWaited_AsksAgain_AndCancelSaysNo()
    {
        var guard = Guard();
        guard.ConfirmClose(isWaitingForRun: false, isRecording: false);
        history.Do(new SmallChange());
        answer = false;

        Assert.False(guard.ConfirmClose(isWaitingForRun: true, isRecording: false));
        Assert.Equal(2, questions);
    }

    [Fact]
    public void AValueStillTypedWhenTheWaitingCloseComes_IsTakenInAndAskedAbout()
    {
        var guard = Guard();
        guard.ConfirmClose(isWaitingForRun: false, isRecording: false);
        isStillTyped = true;

        guard.ConfirmClose(isWaitingForRun: true, isRecording: false);

        Assert.Equal(2, questions);
    }

    [Fact]
    public void ASongMarkedUnsavedWhileWaiting_IsAskedAbout()
    {
        var guard = Guard();
        guard.ConfirmClose(isWaitingForRun: false, isRecording: false);
        history.MarkUnsaved();

        guard.ConfirmClose(isWaitingForRun: true, isRecording: false);

        Assert.Equal(2, questions);
    }

    [Fact]
    public void ARunningTake_AndANewClosing_AskAgain()
    {
        var guard = Guard();
        guard.ConfirmClose(isWaitingForRun: false, isRecording: false);

        guard.ConfirmClose(isWaitingForRun: true, isRecording: true);
        guard.ConfirmClose(isWaitingForRun: false, isRecording: false);

        Assert.Equal(3, questions);
    }

    [Fact]
    public void TheWindow_AsksThroughTheGuardOnEveryClose_AndCancelEndsTheWaiting()
    {
        string window = File.ReadAllText(RepositoryFile.Path("src", "GuitarProWizard.App", "MainWindow.xaml.cs")).ReplaceLineEndings("\n");
        string closing = window[window.IndexOf("private void OnClosing(", StringComparison.Ordinal)..];

        Assert.DoesNotContain("!closeWhenStopped && !viewModel.Editor.ConfirmLeave()", closing, StringComparison.Ordinal);
        Assert.Matches(@"!closeGuard\.ConfirmClose\(closeWhenStopped, isRecording\)\)\n\s*\{\n\s*closeWhenStopped = false;", closing);
    }
}
