using GuitarProWizard.Core.Audio;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Audio;

public sealed class AudioLeaveTests
{
    [Fact]
    public void ASearchAtWork_AsksToStop_AndAResultNotSaved_AsksToSave()
    {
        var guard = new AudioLeaveGuard();

        Assert.Equal(AudioLeaveQuestion.StopSearch, guard.Question(true, null, false));
        Assert.Equal(AudioLeaveQuestion.SaveResult, guard.Question(false, new object(), false));
        // Saved, checked, started over, or a search stopped by the answer yes: nothing is left to lose.
        Assert.Equal(AudioLeaveQuestion.None, guard.Question(false, null, false));
    }

    [Fact]
    public void ANoToSaving_IsNotAskedAgain_OnlyByTheClosingThatWaitedForARun()
    {
        var guard = new AudioLeaveGuard();
        var result = new object();
        guard.Decline(result);

        Assert.Equal(AudioLeaveQuestion.None, guard.Question(false, result, true));
        Assert.Equal(AudioLeaveQuestion.SaveResult, guard.Question(false, result, false));
        Assert.Equal(AudioLeaveQuestion.SaveResult, guard.Question(false, new object(), true));
    }

    [Fact]
    public void ClosingAndSigningOut_BothAsk()
    {
        string source = AppSource.File("MainWindow.xaml.cs");

        Assert.Contains("viewModel.Audio.ConfirmLeave(closeWhenStopped)", source);
        // The method itself and its two callers.
        Assert.Equal(4, source.Split("ConfirmLeaveAudio()").Length);
    }
}
