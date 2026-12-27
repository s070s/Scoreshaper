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
}
