namespace GuitarProWizard.Tests.Editing;

/// <summary>A list that can be typed in never completes the typed name to a saved one (R15-S02-001): every one is made by TypedList.</summary>
public class TypedListTests
{
    private const string Shared = "TypedList.cs";

    private static string[] AppFiles(string pattern)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return Directory.GetFiles(Path.Combine(folder.FullName, "src", "GuitarProWizard.App"), pattern);
    }

    [Fact]
    public void NoWindowMakesATypedListOfItsOwn()
    {
        var files = AppFiles("*.cs").Concat(AppFiles("*.xaml")).Where(path => Path.GetFileName(path) != Shared);

        var own = files.Where(path => File.ReadAllText(path).Contains("IsEditable", StringComparison.Ordinal)).Select(Path.GetFileName);

        Assert.Empty(own);
    }

    [Theory]
    [InlineData("ToolDialog.Saved.cs", "TypedList.Apply(savedNames);")]
    [InlineData("ToolDialog.xaml.cs", "TypedList.Apply(box);")]
    [InlineData("PianoRollView.xaml", "local:TypedList.KeepsTypedText=\"True\"")]
    public void TheTypedLists_UseTheSharedOne(string file, string uses) => Assert.Contains(uses, AppSource.File(file));

    [Fact]
    public void TheSharedOne_TurnsTheCompletionOff_AndForgetsAChoiceTheTextNoLongerSays()
    {
        string source = AppSource.File(Shared);

        Assert.Contains("box.IsTextSearchEnabled = false;", source);
        Assert.Contains("box.DropDownOpened += (_, _) => ForgetOtherChoice(box);", source);
    }
}
