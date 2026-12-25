using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Which part of the music takes the keys after a click somewhere else in the Editor (SS-QB-C14-B06).</summary>
public class MusicFocusTests
{
    [Theory]
    [InlineData(MusicViewKind.Split, MusicPart.Roll, false, MusicPart.Roll)]
    [InlineData(MusicViewKind.Split, MusicPart.Score, false, MusicPart.Score)]
    [InlineData(MusicViewKind.Split, MusicPart.Score, true, MusicPart.Roll)]
    [InlineData(MusicViewKind.Score, MusicPart.Roll, false, MusicPart.Score)]
    [InlineData(MusicViewKind.Roll, MusicPart.Score, false, MusicPart.Roll)]
    public void PartFor_GoesBackToThePartThatHadTheKeys_AndARollClickAlwaysToTheRoll(MusicViewKind view, MusicPart last, bool isFromRoll, MusicPart expected) =>
        Assert.Equal(expected, MusicFocus.PartFor(view, last, isFromRoll));

    private static string AppFile(params string[] names)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine([folder.FullName, "src", "GuitarProWizard.App", .. names])).ReplaceLineEndings("\n");
    }

    [Fact]
    public void TheEditorView_AsksTheRule_AndRemembersBothParts()
    {
        string view = AppFile("EditorView.xaml.cs");

        Assert.Contains("MusicFocus.PartFor(", view);
        Assert.Contains("RollView.GotKeyboardFocus +=", view);
        Assert.Contains("MusicArea.GotKeyboardFocus +=", view);
        Assert.Contains("FocusMusicFrom(source)", view);
    }
}
