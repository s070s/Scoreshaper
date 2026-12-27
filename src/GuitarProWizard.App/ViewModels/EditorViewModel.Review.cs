using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The check bar and the side panel's "heard as" part for a song made from audio (AudioReview has the actions, AudioReviewText the words).</summary>
public sealed partial class EditorViewModel
{
    private const string NotFromAudio = "This song was not made from audio.";

    /// <summary>The song has a list of notes to check: the check bar shows (also when the last note was just checked, until the song is saved).</summary>
    public bool HasReview => screen?.Review is { IsBarShown: true };

    /// <summary>What the check bar says: the count (in bold) and what it means, for example "12 notes to check. Made from audio: ...".</summary>
    public string ReviewLine => AudioReviewText.BarLine(screen?.Review?.Left ?? 0, ProductInfo.IsDemo);

    /// <summary>A note to check is chosen: the side panel shows what the checks heard, with Keep and Delete.</summary>
    public bool HasCurrentUnsure => screen?.Review?.Current is not null;

    public string HeardText => screen?.Review is { Current: { } mark } review ? AudioReviewText.HeardLine(mark, review.IsPianoNote(mark)) : "";

    public static string NextToCheckToolTip => EditorKeys.WithKey("Go to the next unsure note", EditorAction.NextToCheck);

    private void RefreshReview()
    {
        // Every cursor move ends here, so Keep, Delete and the "Unsure" part always mean the note under the cursor.
        screen?.Review?.FollowCursor(screen.Cursor);
        OnPropertyChanged(nameof(HasReview));
        OnPropertyChanged(nameof(ReviewLine));
        OnPropertyChanged(nameof(HasCurrentUnsure));
        OnPropertyChanged(nameof(HeardText));
    }

    /// <summary>When a song with notes to check opens, the cursor is on the first of them and the side panel says what was heard.</summary>
    private void ShowFirstUnsureNote()
    {
        if (screen?.Review is not { Left: > 0 } review)
        {
            return;
        }

        // The first of the list, not the current one: the cursor of a song just opened may be on no unsure note yet.
        MoveToUnsure(review.UnsureNotes[0]);
        screen.ShowCursor();
    }

    private void MoveToCurrentUnsure()
    {
        if (screen?.Review?.Current is { } mark)
        {
            MoveToUnsure(mark);
        }
    }

    private void MoveToUnsure(NoteMark mark)
    {
        if (screen is null)
        {
            return;
        }

        screen.GoToMark(mark);
        IsSidePanelShown = true;
    }

    /// <summary>F8 and the Next unsure note button: the cursor goes to the next unsure note.</summary>
    [RelayCommand]
    private void NextToCheck() => StepToCheck(next: true);

    [RelayCommand]
    private void PreviousToCheck() => StepToCheck(next: false);

    private void StepToCheck(bool next)
    {
        var review = screen?.Review;
        if (review is null)
        {
            Message = screen is null ? "" : NotFromAudio;
            return;
        }

        if (review.Left == 0)
        {
            ShowNotice("No notes are left to check.");
            return;
        }

        Message = "";
        _ = next ? review.Next() : review.Previous();
        MoveToCurrentUnsure();
        ShowCursorMove();
        PlayFromNewPlace();
    }

    /// <summary>The unsure note in the side panel is right: it is sure now and the next one is shown.</summary>
    [RelayCommand]
    private void KeepUnsure() => RunReview(review => review.Current is { } mark ? review.Keep(mark) : NoCurrentUnsure(review));

    /// <summary>The unsure note in the side panel is wrong: it is taken out of the song and the next one is shown.</summary>
    [RelayCommand]
    private void DeleteUnsure() => RunReview(review => review.Current is { } mark ? review.Delete(mark) : NoCurrentUnsure(review));

    private static EditResult NoCurrentUnsure(AudioReview review) =>
        EditResult.Refused(review.Left == 0 ? "No notes are left to check." : EditorMenuBar.NoUnsureNoteReason);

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
        ShowResult(result);
        if (!result.Success)
        {
            UpdateOverlay();
            return;
        }

        MoveToCurrentUnsure();
        if (result.ChangedBars.Count > 0)
        {
            // The next unsure note can be far below: the music goes to it before it is drawn.
            screen.ShowCursor();
            Redraw();
            return;
        }

        ShowCursorMove();
        // Keep note changes no note, so the music goes on, from the next unsure note.
        if (review.Left > 0)
        {
            PlayFromNewPlace();
        }
    }
}
