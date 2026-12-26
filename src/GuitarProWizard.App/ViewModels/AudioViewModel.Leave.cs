using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Closing the app while the notes are being found, or with a found song that is not saved yet (the rule is AudioLeaveGuard).</summary>
public sealed partial class AudioViewModel
{
    private readonly AudioLeaveGuard leaveGuard = new();

    /// <summary>Asked before the app closes: false keeps it open.</summary>
    public bool ConfirmLeave(bool isWaitingForRun)
    {
        if (WouldBeLost(isWaitingForRun) == AudioLeaveQuestion.StopSearch)
        {
            if (!Dialogs.Ask(AudioLeaveGuard.StopQuestion, "Stop and close"))
            {
                return false;
            }

            Stop();
        }

        // A search that ended while its question was open left a result, which is asked about next.
        return WouldBeLost(isWaitingForRun) != AudioLeaveQuestion.SaveResult || AskToSaveResult();
    }

    private AudioLeaveQuestion WouldBeLost(bool isWaitingForRun)
    {
        bool isSearching = Page == AudioPage.Working && cancellation is { IsCancellationRequested: false };
        return leaveGuard.Question(isSearching, Page == AudioPage.Finished ? Result : null, isWaitingForRun);
    }

    private bool AskToSaveResult()
    {
        AudioResultScreen asked = Result!;
        ThreeWayChoice choice = Dialogs.AskThreeWay(AudioLeaveGuard.SaveQuestion(FileName), "Save", "Don't save");
        if (choice == ThreeWayChoice.Second)
        {
            leaveGuard.Decline(asked);
            return true;
        }

        return choice == ThreeWayChoice.First && SaveBeforeLeaving();
    }

    /// <summary>The same write as Later; false, with the reason on the result screen, when the song was not written.</summary>
    private bool SaveBeforeLeaving()
    {
        if (TempoBusy)
        {
            SaveProblem = AudioLeaveGuard.StillBuildingProblem;
            return false;
        }

        return Leave() is not null;
    }
}
