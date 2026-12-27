using System.Text.RegularExpressions;

namespace GuitarProWizard.Tests.Help;

/// <summary>QA-X17-017: a name from the user's songs (a track "a_b", a filter value) must not be a button's or tick box's Content string, because WPF reads its first "_" as an access key and hides it.</summary>
public partial class UserTextInControlsTests
{
    [GeneratedRegex("""<(Button|CheckBox|ToggleButton|RadioButton)\b[^>]*\sContent="\{Binding (Name|Text)\}""")]
    private static partial Regex UserTextAsContent();

    [Fact]
    public void Xaml_ShowsTrackNamesAndFilterValuesThroughATextBlock()
    {
        foreach (string file in SourceFiles("*.xaml"))
        {
            Assert.False(UserTextAsContent().IsMatch(File.ReadAllText(file)), $"{Path.GetFileName(file)} binds a name to a Button or CheckBox Content; put a TextBlock inside, so a name like a_b keeps its underscore.");
        }
    }

    [Fact]
    public void TheTextBlockRule_FindsTheOldPattern()
    {
        Assert.Matches(UserTextAsContent(), """<CheckBox Content="{Binding Name}" IsChecked="{Binding IsShown}" />""");
        Assert.DoesNotMatch(UserTextAsContent(), """<CheckBox IsChecked="{Binding IsShown}"><TextBlock Text="{Binding Name}" /></CheckBox>""");
    }

    private static IEnumerable<string> SourceFiles(string pattern)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        string source = Path.Combine(folder.FullName, "src", "GuitarProWizard.App");
        return Directory.EnumerateFiles(source, pattern, SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));
    }

    [GeneratedRegex("""new (CheckBox|MenuItem) \{[^}]*\b(Content = (track\.Name|part\.Name|choice)\b|Header = name\b(?![^\n]*\n[^\n]*\n\s*line\.SetResourceReference))""")]
    private static partial Regex NameAsPlainStringInCode();

    [Fact]
    public void Code_GivesNoCheckBoxOrMenuLineASongNameAsAPlainString()
    {
        foreach (string file in SourceFiles("*.cs"))
        {
            Assert.False(NameAsPlainStringInCode().IsMatch(File.ReadAllText(file)), $"{Path.GetFileName(file)} puts a name of the song into Content or Header as it is, so an underscore is lost.");
        }
    }

}
