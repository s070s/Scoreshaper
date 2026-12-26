using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Record and keyboard entry, seen from both views; the view models cannot be made here, so their source text is checked for the calls.</summary>
public sealed class TakeRulesTests
{
    [Theory]
    // A take of the score with the roll shown, and of the roll with the score shown, is ended: no second take starts.
    [InlineData(true, false, true, RecordStep.EndScoreTake)]
    [InlineData(true, false, false, RecordStep.EndScoreTake)]
    [InlineData(false, true, false, RecordStep.EndRollTake)]
    [InlineData(false, true, true, RecordStep.EndRollTake)]
    [InlineData(false, false, false, RecordStep.StartInScore)]
    [InlineData(false, false, true, RecordStep.StartInRoll)]
    public void Record_EndsTheRunningTake_ElseStartsInTheShownView(bool scoreTake, bool rollTake, bool isRollShown, RecordStep expected)
    {
        Assert.Equal(expected, TakeRules.OnRecord(scoreTake, rollTake, isRollShown));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void EitherTake_CountsAsRunning_AndPausesEntry(bool scoreTake, bool rollTake)
    {
        bool isRunning = TakeRules.IsRunning(scoreTake, rollTake);

        Assert.True(isRunning);
        Assert.False(TakeRules.EntersPlayedKeys(isPageShown: true, isWindowInFront: true, isRunning));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public void PlayedKeys_EnterNotes_OnlyWithTheShownPageInFront(bool isPageShown, bool isWindowInFront, bool enters)
    {
        Assert.Equal(enters, TakeRules.EntersPlayedKeys(isPageShown, isWindowInFront, isTakeRunning: false));
    }

    [Theory]
    [InlineData("EditorViewModel.MidiKeyboard.cs", "TakeRules.EntersPlayedKeys(pageIsShown, !Dialogs.IsModalWindowOpen, IsTakeRunning)")]
    [InlineData("EditorViewModel.MidiKeyboard.cs", "TakeRules.OnRecord(")]
    [InlineData("PianoRollViewModel.MidiInput.cs", "TakeRules.EntersPlayedKeys(host.IsPageShown, host.IsWindowInFront, IsTakeRunning)")]
    [InlineData("PianoRollViewModel.Recording.cs", "TakeRules.OnRecord(")]
    public void TheViewModels_AskTheRules(string file, string call)
    {
        Assert.Contains(call, ViewModelText(file), StringComparison.Ordinal);
    }

    private static string ViewModelText(string file)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine(folder.FullName, "src", "GuitarProWizard.App", "ViewModels", file));
    }
}
