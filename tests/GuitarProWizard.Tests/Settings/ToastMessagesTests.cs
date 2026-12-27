using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The message at the bottom: a later note does not take the Undo offer away.</summary>
public class ToastMessagesTests
{
    private const string Deleted = "1 file moved to the Recycle Bin.";
    private const string Loading = "Loading the sounds.";

    private static ToastMessages WithOfferThenNote()
    {
        var messages = new ToastMessages();
        messages.Show(Deleted, canUndo: true);
        messages.Show(Loading, canUndo: false);
        return messages;
    }

    [Fact]
    public void ClosingTheNote_BringsTheUndoOfferBack_AndClosingTheOfferEndsIt()
    {
        var messages = WithOfferThenNote();
        Assert.Equal(Loading, messages.Sentence);
        Assert.False(messages.CanUndo);

        messages.Close();

        Assert.Equal(Deleted, messages.Sentence);
        Assert.True(messages.CanUndo);
        messages.Close();
        Assert.False(messages.IsShowing);
    }

    [Fact]
    public void WhenTheNoteIsOver_TheOfferComesBack_AndAnOfferOnItsOwnStays()
    {
        var messages = WithOfferThenNote();

        messages.EndNote();
        messages.EndNote();

        Assert.Equal(Deleted, messages.Sentence);
        Assert.True(messages.CanUndo);
    }

    [Fact]
    public void ANoteAlone_GoesWhenClosed_AndClearForgetsTheOffer()
    {
        var alone = new ToastMessages();
        alone.Show(Loading, canUndo: false);
        alone.Close();
        Assert.False(alone.IsShowing);

        var cleared = WithOfferThenNote();
        cleared.Clear();
        cleared.Show(Loading, canUndo: false);
        cleared.EndNote();
        Assert.False(cleared.IsShowing);
    }

    [Fact]
    public void TheWindow_OnlyEndsTheNote_WhenTheSoundsAreLoaded()
    {
        Assert.Contains("viewModel.ToastDismissRequested += ResultsToast.EndNote;", AppSource.File("MainWindow.xaml.cs"));
        Assert.Contains("messages.Close();", AppSource.File("Toast.xaml.cs"));
    }
}
