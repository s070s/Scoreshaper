using System.Text.RegularExpressions;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>What the shipped texts say about the PC it needs, the Demo, the support address, the keys and the preset names.</summary>
public class ShippedTextsTests
{
    private const string Address = "scoreshaper@gmail.com";

    private static string Text(params string[] parts) => File.ReadAllText(RepositoryFile.Path(parts)).ReplaceLineEndings("\n");

    private static string OneLine(string text) => Regex.Replace(text, @"\s+", " ");

    [Theory]
    [InlineData("docs/manual/guide.md")]
    [InlineData("release/QUICK-START.txt")]
    [InlineData("release/QUICK-START-Demo.txt")]
    [InlineData("release/itch-description.html")]
    [InlineData("release/itch-install.txt")]
    [InlineData("release/STORE-LISTING.md")]
    public void ATextThatNamesTheWindowsItNeeds_SaysThatArmIsNotTried(string file)
    {
        string text = OneLine(Text(file));

        Assert.Contains("Windows 10 or 11", text, StringComparison.Ordinal);
        Assert.Contains("ARM", text, StringComparison.Ordinal);
        Assert.Contains("Intel or AMD", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSupportDetails_NameTheKindOfProcessor()
    {
        string help = AppSource.File("HelpTexts.cs");

        Assert.Contains("RuntimeInformation.OSArchitecture", help);
        Assert.DoesNotContain("\"64-bit\"", help);
    }

    [Fact]
    public void TheDemoLines_SayThatTheEditorDoesNotExportOrPrintEither()
    {
        foreach (string line in new[] { ProductInfo.DemoLimitsLine, EditorSaving.DemoLine, EditorMenuBar.DemoDoesNotSaveReason })
        {
            Assert.Contains("not save, export or print", line, StringComparison.Ordinal);
        }

        Assert.Contains("does not save, export or print", OneLine(Text("release", "QUICK-START-Demo.txt")), StringComparison.Ordinal);
        Assert.Contains("Editor: export or print", Text("release", "QUICK-START-Demo.txt"), StringComparison.Ordinal);
        Assert.Contains("does not save, export or print", OneLine(Text("docs", "manual", "guide.md")), StringComparison.Ordinal);
        Assert.Contains("<li>Save, export or print from the Editor.</li>", Text("release", "itch-description.html"), StringComparison.Ordinal);
        string notes = Text("release", "STORE-LISTING.md");
        Assert.Contains("does not save, export or print", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("Editor never saves", notes, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("docs/manual/guide.md")]
    [InlineData("release/QUICK-START.txt")]
    [InlineData("release/QUICK-START-Demo.txt")]
    [InlineData("release/itch-description.html")]
    [InlineData("release/STORE-LISTING.md")]
    [InlineData("src/GuitarProWizard.App/SupportPage.cs")]
    public void Support_IsReachedByEmailAndByComments(string file)
    {
        string text = Text(file);

        Assert.Contains(Address, text, StringComparison.Ordinal);
        Assert.DoesNotContain("Write to support", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReadme_NamesEveryReadyPresetInFull()
    {
        string readme = Text("README.md");

        Assert.All(BuiltInPresets.Names, name => Assert.Contains(name, readme, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Time signature", EditorAction.TimeSignature)]
    [InlineData("Tempo", EditorAction.Tempo)]
    [InlineData("sharp", EditorAction.SpellSharp)]
    [InlineData("flat", EditorAction.SpellFlat)]
    [InlineData("natural", EditorAction.SpellNatural)]
    [InlineData("Fretboard", EditorAction.ToggleFretboard)]
    [InlineData("New track", EditorAction.NewTrack)]
    [InlineData("New part (now Selection to new song)", EditorAction.NewPart)]
    [InlineData("Double dot", EditorAction.DoubleDot)]
    [InlineData("Loop", EditorAction.ToggleLoop)]
    [InlineData("Keep note", EditorAction.KeepUnsure)]
    public void WhatIsNew_NamesEveryMovedKeyWithTheKeyTheProgramHas(string name, EditorAction action)
    {
        string changes = Text("release", "CHANGELOG.txt");
        int block = changes.IndexOf("\n2.9.0 (", StringComparison.Ordinal);
        string version = changes[block..changes.IndexOf("\n2.8.0 (", block, StringComparison.Ordinal)];
        string moved = version.Split('\n').Single(line => line.StartsWith("- Moved keys:", StringComparison.Ordinal));

        Assert.Contains($"{name} {EditorKeys.ShortcutOf(action)} (was ", moved, StringComparison.Ordinal);
    }

    [Fact]
    public void AMovedKey_IsNotAlsoListedAsNew()
    {
        string added = Text("release", "CHANGELOG.txt").Split('\n').Single(line => line.StartsWith("- New keys: F4 Check bar lengths", StringComparison.Ordinal));

        foreach (string moved in new[] { "Keep note", "Loop", "Tempo" })
        {
            Assert.DoesNotContain(moved, added, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheReleaseList_ComparesTheKeysWithTheLastTag()
    {
        Assert.Contains("Default keys compared with those of the last tag", Text("release", "STORE-LISTING.md"), StringComparison.Ordinal);
    }
}
