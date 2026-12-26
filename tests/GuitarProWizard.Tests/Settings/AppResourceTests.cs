using System.Text.RegularExpressions;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>App.xaml holds only what the windows use, so changing an entry there changes something.</summary>
public sealed class AppResourceTests
{
    [Fact]
    public void EveryKeyOfAppXaml_IsUsed()
    {
        string folder = RepositoryFile.Path("src", "GuitarProWizard.App");
        string[] skipped = [Path.Combine(folder, "bin"), Path.Combine(folder, "obj")];
        string sources = string.Join('\n', Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".xaml", StringComparison.Ordinal) || path.EndsWith(".cs", StringComparison.Ordinal))
            .Where(path => !skipped.Any(skip => path.StartsWith(skip, StringComparison.OrdinalIgnoreCase)))
            .Select(path => Regex.Replace(File.ReadAllText(path), "<!--.*?-->", "", RegexOptions.Singleline)));
        string app = Regex.Replace(File.ReadAllText(Path.Combine(folder, "App.xaml")), "<!--.*?-->", "", RegexOptions.Singleline);
        var keys = Regex.Matches(app, "x:Key=\"([A-Za-z0-9_]+)\"").Select(match => match.Groups[1].Value).ToList();

        var unused = keys.Where(key => !IsUsed(key, sources)).ToList();

        Assert.NotEmpty(keys);
        Assert.Empty(unused);
    }

    /// <summary>Named by a XAML reference or in a C# text; AppLook puts the name of a light or dark score brush together from its ending.</summary>
    private static bool IsUsed(string key, string sources)
    {
        string composed = Regex.Replace(key, "(Light|Dark)Brush$", "{suffix}Brush");
        return Regex.IsMatch(sources, $@"(StaticResource|DynamicResource)\s+(ResourceKey=)?{key}\b")
            || Regex.IsMatch(sources, $"(?<!x:Key=)\"{key}\"")
            || (composed != key && sources.Contains($"\"{composed}\"", StringComparison.Ordinal));
    }
}
