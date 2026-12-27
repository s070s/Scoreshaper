using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace GuitarProWizard.Tests.Help;

/// <summary>
/// A control the app draws itself (a class that derives from FrameworkElement) and gives a name for the screen reader (AutomationProperties.Name in XAML,
/// or SetName in its code) needs an automation peer of its own: WPF gives such an element none, so the name, help text and item status never reach a
/// screen reader. The 2.10.0 walk found the Editor's waveform strip missing from UI Automation for this reason.
/// </summary>
public partial class DrawnControlPeerTests
{
    [GeneratedRegex(@"\bclass (\w+)(?:\([^)]*\))? : FrameworkElement\b")]
    private static partial Regex DrawnControlClass();

    [GeneratedRegex(@"\r?\n\}")]
    private static partial Regex ClassEnd();

    [Fact]
    public void EveryNamedDrawnControl_HasAnAutomationPeer()
    {
        string xaml = string.Concat(SourceFiles("*.xaml").Select(File.ReadAllText));
        var named = new List<string>();
        foreach (string file in SourceFiles("*.cs"))
        {
            string code = File.ReadAllText(file);
            foreach (Match match in DrawnControlClass().Matches(code))
            {
                string name = match.Groups[1].Value;
                string body = ClassBody(code, match.Index);
                bool hasName = body.Contains("AutomationProperties.SetName(this", StringComparison.Ordinal) ||
                    Regex.IsMatch(xaml, $@"<\w+:{name}\b[^>]*\sAutomationProperties\.Name=");
                if (!hasName)
                {
                    continue;
                }

                named.Add(name);
                Assert.True(body.Contains("OnCreateAutomationPeer", StringComparison.Ordinal), $"{name} has a screen reader name but no automation peer, so UI Automation never shows it; override OnCreateAutomationPeer (DrawnElementPeer).");
            }
        }

        Assert.Contains("EditorWaveform", named);
        Assert.Contains("FretboardControl", named);
    }

    [Fact]
    public void AnItemStatus_IsOnlyOnAControlTheScreenReaderCanFind()
    {
        string[] unheard = ["ContentControl", "Border", "Grid", "StackPanel", "DockPanel", "WrapPanel", "Canvas", "Rectangle", "Ellipse", "Path"];
        foreach (string file in SourceFiles("*.xaml"))
        {
            foreach (var element in XDocument.Load(file).Descendants().Where(element => element.Attribute("AutomationProperties.ItemStatus") is not null))
            {
                Assert.False(unheard.Contains(element.Name.LocalName), $"{Path.GetFileName(file)}: a plain {element.Name.LocalName} has no automation peer, so its item status is never heard.");
            }
        }
    }

    private static string ClassBody(string code, int start)
    {
        var end = ClassEnd().Match(code, start);
        return end.Success ? code[start..end.Index] : code[start..];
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
}
