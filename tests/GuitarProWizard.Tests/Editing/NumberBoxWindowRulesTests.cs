namespace GuitarProWizard.Tests.Editing;

/// <summary>The wiring the tests cannot run, read from its source: OK and Save stop at a number that was refused (SS-QB-C14-B05).</summary>
public class NumberBoxWindowRulesTests
{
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
    public void ChordBoxOk_StopsWhenTheTypedFirstFretWasRefused()
    {
        string text = AppFile("ChordBoxWindow.xaml.cs");

        Assert.Contains("state.SetFirstFretText(FirstFretBox.Text)", text);
        Assert.Contains("if (!CommitFirstFret())\n        {\n            return;", text);
    }

    [Fact]
    public void KitMapOkAndSave_StopWhenACellCannotBeTaken_AndDoNotEmptyTheSentence()
    {
        string text = AppFile("KitMapWindow.xaml.cs");

        Assert.Equal(2, text.Split("if (!CommitTable())").Length - 1);
        Assert.Contains("waitingShow?.Abort();", text);
        Assert.Contains("KitMapWindowState.NumberNeeded(", text);
    }
}
