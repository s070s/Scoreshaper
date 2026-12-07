using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The check bar and the side panel's "heard as" part for a song made from audio (AudioReview has the actions, AudioReviewText the words).</summary>
public sealed partial class EditorViewModel
{
    /// <summary>The song has a list of notes to check: the check bar shows (also when the last note was just checked, until the song is saved).</summary>
    public bool HasReview => screen?.Review is not null;

    /// <summary>"12 notes to check." in bold; "" when none is left.</summary>
    public string ReviewCountText => AudioReviewText.CountLine(screen?.Review?.Left ?? 0);

    public string ReviewExplanation => screen?.Review?.Left > 0 ? AudioReviewText.BarExplanation : AudioReviewText.AllCheckedLine;

    /// <summary>A note to check is chosen: the side panel shows what the two checks heard, with Keep and Delete.</summary>
    public bool HasCurrentUnsure => screen?.Review?.Current is not null;

    public string HeardText => screen?.Review?.Current is { } mark ? AudioReviewText.HeardLine(mark) : "";

    public static string NextToCheckToolTip => $"Go to the next unsure note ({EditorKeys.ShortcutOf(EditorAction.NextToCheck)}).";

    private void RefreshReview()
    {
        OnPropertyChanged(nameof(HasReview));
        OnPropertyChanged(nameof(ReviewCountText));
        OnPropertyChanged(nameof(ReviewExplanation));
        OnPropertyChanged(nameof(HasCurrentUnsure));
        OnPropertyChanged(nameof(HeardText));
    }

    /// <summary>When a song with notes to check opens, the cursor is on the first of them and the side panel says what was heard.</summary>
    private void ShowFirstUnsureNote()
    {
        if (screen?.Review is null)
        {
            return;
        }

        MoveToCurrentUnsure();
        screen.ShowCursor();
    }

    private void MoveToCurrentUnsure()
    {
        if (screen?.Review?.Current is not { } mark)
        {
            return;
        }

        screen.GoToMark(mark);
        ActiveTrackIndex = screen.Cursor.Track;
        IsSidePanelShown = true;
    }

    /// <summary>F8 and the Next to check button: the cursor goes to the next unsure note.</summary>
    [RelayCommand]
    private void NextToCheck() => StepToCheck(next: true);

    [RelayCommand]
    private void PreviousToCheck() => StepToCheck(next: false);

    private void StepToCheck(bool next)
    {
        var review = screen?.Review;
        if (review is null || review.Left == 0)
        {
            Message = "No notes are left to check.";
            return;
        }

        Message = "";
        _ = next ? review.Next() : review.Previous();
        MoveToCurrentUnsure();
        ShowCursorMove();
        RestartIfPlaying();
    }

    /// <summary>The unsure note in the side panel is right: it is sure now and the next one is shown.</summary>
    [RelayCommand]
    private void KeepUnsure() => RunReview(review => review.Current is { } mark ? review.Keep(mark) : EditResult.Refused("No notes are left to check."));

    /// <summary>The unsure note in the side panel is wrong: it is taken out of the song and the next one is shown.</summary>
    [RelayCommand]
    private void DeleteUnsure() => RunReview(review => review.Current is { } mark ? review.Delete(mark) : EditResult.Refused("No notes are left to check."));

    /// <summary>Accept all unsure notes: the user's own choice; always there.</summary>
    [RelayCommand]
    private void AcceptAllUnsure() => RunReview(review => review.AcceptAll());

    private void RunReview(Func<AudioReview, EditResult> action)
    {
        if (screen?.Review is not { } review)
        {
            return;
        }

        var result = screen.Finish(action(review));
        Message = result.Success ? "" : result.Message;
        if (!result.Success)
        {
            UpdateOverlay();
            return;
        }

        MoveToCurrentUnsure();
        if (result.ChangedBars.Count > 0)
        {
            Redraw();
            return;
        }

        ShowCursorMove();
    }
}
