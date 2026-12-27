using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class DeleteQuestionsTests
{
    [Fact]
    public void BothQuestions_SayThatTheDeleteCannotBeUndone()
    {
        Assert.Equal("Delete the saved preset Riffs?\n\nThis cannot be undone.", DeleteQuestions.SavedPreset("Riffs"));
        Assert.Equal("Delete the part Brass?\n\nThe tracks stay in the song. This cannot be undone.", DeleteQuestions.Part("Brass"));
    }

    [Theory]
    [InlineData("PresetNameWindow.xaml.cs", "Dialogs.Ask(DeleteQuestions.SavedPreset(name), \"Delete preset\", removesFiles: true)")]
    [InlineData("PartsWindow.xaml.cs", "Dialogs.Ask(DeleteQuestions.Part(part.Name), \"Delete part\", removesFiles: true)")]
    public void TheWindows_AskThemWithTheRedButton(string file, string asks) =>
        Assert.Contains(asks, AppSource.Method(AppSource.File(file), "private void OnDeleteClick("));
    [Fact]
    public void ReplaceQuestions_SayThatTheOldOneIsGone()
    {
        Assert.Equal("A saved scale with this name already exists. Replacing it cannot be undone.", DeleteQuestions.SavedAlready("scale"));
        Assert.Contains("The old file is replaced for good.", EditorAudioExport.TakenQuestion([@"C:\a.wav"]), StringComparison.Ordinal);
        Assert.Contains("The old files are replaced for good.", EditorAudioExport.TakenQuestion([@"C:\a.wav", @"C:\b.wav"]), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ToolDialog.Saved.cs", "DeleteQuestions.SavedAlready(saved.Word)")]
    [InlineData("MyScalesWindow.xaml.cs", "DeleteQuestions.SavedAlready(\"scale\")")]
    [InlineData("KitMapWindow.xaml.cs", "DeleteQuestions.SavedAlready(\"kit\")")]
    [InlineData("TuningWindow.xaml.cs", "DeleteQuestions.SavedAlready(\"tuning\")")]
    public void EveryReplaceWindow_UsesTheSharedSentence(string file, string call) =>
        Assert.Contains(call, AppSource.File(file), StringComparison.Ordinal);

    [Fact]
    public void ThePresetQuestion_UsesTheSharedSentence() =>
        Assert.Contains("DeleteQuestions.SavedAlready(\"preset\")", AppSource.File("ViewModels", "MainViewModel.cs"), StringComparison.Ordinal);

}
