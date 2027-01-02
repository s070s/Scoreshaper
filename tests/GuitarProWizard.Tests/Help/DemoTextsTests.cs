using System.Text.RegularExpressions;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Help;

/// <summary>Every text a visitor can read names the limits of the Demo as <see cref="DemoLimits"/> has them (owner, 2027-01-01).</summary>
public sealed class DemoTextsTests
{
    private static readonly string[] Shipped =
    [
        "README.md", "docs/manual/guide.md", "release/QUICK-START.txt", "release/QUICK-START-Demo.txt", "release/itch-description.html",
        "release/itch-install.txt", "release/STORE-LISTING.md", "release/SITE-MEDIA.md", "release/make-release.ps1", "Directory.Build.props",
    ];

    private static IEnumerable<string> Website =>
        Directory.GetFiles(RepositoryFile.Path("site"), "*.html").Select(path => $"site/{Path.GetFileName(path)}");

    /// <summary>The text on one line, without the "&gt; " of a quoted block.</summary>
    private static string Text(string file)
    {
        string text = File.ReadAllText(RepositoryFile.Path(file.Split('/'))).ReplaceLineEndings("\n").Replace("\n> ", " ", StringComparison.Ordinal);
        return Regex.Replace(text, @"\s+", " ");
    }

    [Fact]
    public void ATextThatNamesANumberOfTheDemo_NamesTheRightOne()
    {
        int found = 0;
        foreach (string file in Shipped.Concat(Website))
        {
            string text = Text(file);
            var saved = Regex.Matches(text, @"(\d+) songs in total|of (?:its|the Demo's) (\d+) songs|\d of (\d+) songs used");
            var previewed = Regex.Matches(text, @"first (\d+) songs", RegexOptions.IgnoreCase);

            Assert.All(saved, match => Assert.Equal((file, DemoLimits.SongsInTotal), (file, NumberOf(match))));
            Assert.All(previewed, match => Assert.Equal((file, DemoLimits.SongsInPreview), (file, NumberOf(match))));
            found += saved.Count + previewed.Count;
        }

        Assert.InRange(found, 40, 500);
    }

    private static int NumberOf(Match match) =>
        int.Parse(match.Groups.Values.Skip(1).First(group => group.Success).Value, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void NoText_PromisesWhatTheOldDemoHad()
    {
        string[] old =
        [
            "songs per run", "songs per Process run", "unlimited Preview", "Preview is unlimited", "demo has every setting", "demo** has every setting", "has every setting of the full version",
            "every preset and setting", "at a time, without a limit", "finished songs out of the songs folder", "DemoSongsPerRun",
        ];

        foreach (string file in Shipped.Concat(Website))
        {
            string text = Text(file);
            Assert.All(old, words => Assert.False(text.Contains(words, StringComparison.OrdinalIgnoreCase), $"{file}: {words}"));
        }
    }

    [Fact]
    public void EveryTextAboutTheDemo_NamesAllItsLimits()
    {
        string[] full = ["README.md", "docs/manual/guide.md", "release/QUICK-START-Demo.txt", "release/itch-description.html", "release/STORE-LISTING.md", .. Website];
        string[] limits =
        [
            $"{DemoLimits.SongsInTotal} songs in total", $"first {DemoLimits.SongsInPreview} songs", "(PDF sheet|sheets carry|PDF sheets)", "catalog", "riff (once in all songs|library)",
            "watch(es)? (a )?folder", "not save, export or print|Save, export or print from the Editor|Editor does not save",
        ];

        Assert.InRange(full.Length, 12, 50);
        foreach (string file in full)
        {
            string text = Text(file);
            Assert.All(limits, limit => Assert.True(Regex.IsMatch(text, limit, RegexOptions.IgnoreCase), $"{file}: {limit}"));
        }
    }

    [Fact]
    public void TheChangelog_SaysThatTheDemoIsSmaller()
    {
        string news = Text("release/CHANGELOG.txt");

        Assert.Contains($"The free Demo is smaller than before. It saves {DemoLimits.SongsInTotal} songs in total", news, StringComparison.Ordinal);
        Assert.Contains($"covers the first {DemoLimits.SongsInPreview} songs of a folder instead of every song", news, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNumberOfPresetsTheDemoRuns_IsRight()
    {
        int all = BuiltInPresets.Names.Count;
        int inTheDemo = BuiltInPresets.Names.Count(name => DemoFeatures.NeededByPreset(name) is null);

        Assert.Contains($"{inTheDemo} of the {all} presets", Text("release/itch-description.html"), StringComparison.Ordinal);
        Assert.Contains($"All {all} presets | No: {inTheDemo} of {all} | Yes", Text("release/QUICK-START-Demo.txt"), StringComparison.Ordinal);
        Assert.Equal(2, all - inTheDemo);
    }
}
