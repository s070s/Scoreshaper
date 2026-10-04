using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Export;

public class FileNamerTests
{
    [Fact]
    public void Render_FillsAndPadsVariables()
    {
        var values = new FileNameValues { Song = "Song", Part = 3, Section = "Verse", Start = 9, End = 16 };

        string name = FileNamer.Render("{song} - {part:00} - {section} ({start}-{end})", values);

        Assert.Equal("Song - 03 - Verse (9-16)", name);
    }

    [Fact]
    public void Render_RemovesEmptyVariablesAndLeftoverSeparators()
    {
        var values = new FileNameValues { Song = "Song", Part = 1 };

        string name = FileNamer.Render("{song} - {part:00} - {section} - {track}", values);

        Assert.Equal("Song - 01", name);
    }

    [Theory]
    [InlineData("..", "_")]
    [InlineData("Wait For It...", "Wait For It")]
    [InlineData("NUL", "_NUL")]
    [InlineData("com1.backup", "_com1.backup")]
    [InlineData("AC/DC", "AC_DC")]
    [InlineData("Lead Guitar", "Lead Guitar")]
    public void SafeName_GivesNamesWindowsKeepsAsTheyAre(string name, string expected)
    {
        Assert.Equal(expected, FileNamer.SafeName(name));
    }

    [Fact]
    public void Shorten_CutsWithoutDanglingSeparators()
    {
        Assert.Equal("Short", FileNamer.Shorten("Short", 10));
        Assert.Equal("Joe Satriani", FileNamer.Shorten("Joe Satriani - Mind Storm", 14));
    }

    [Fact]
    public void FitFileName_KeepsFullPathWithinTheLimit()
    {
        string folder = Path.Combine(Path.GetTempPath(), new string('f', 120));
        string longName = new('n', 200);

        string fitted = FileNamer.FitFileName(folder, longName, ".mid");

        Assert.True(Path.Combine(Path.GetFullPath(folder), fitted + ".mid").Length <= FileNamer.MaxPathLength);
        Assert.Equal("short", FileNamer.FitFileName(folder, "short", ".mid"));
    }

    [Fact]
    public void Render_ReplacesInvalidCharacters()
    {
        var values = new FileNameValues { Song = "AC/DC: Live?", Part = 1 };

        Assert.Equal("AC_DC_ Live_", FileNamer.Render("{song}", values));
    }

    [Fact]
    public void ResolveConflict_FollowsMode()
    {
        string folder = Path.Combine(Path.GetTempPath(), "gpw-names-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "a.gp");
        File.WriteAllText(path, "x");

        Assert.Null(FileNamer.ResolveConflict(path, ExistingFileMode.Skip, new HashSet<string>()));
        Assert.Equal(path, FileNamer.ResolveConflict(path, ExistingFileMode.Overwrite, new HashSet<string>()));
        Assert.Equal(Path.Combine(folder, "a (2).gp"), FileNamer.ResolveConflict(path, ExistingFileMode.AddNumber, new HashSet<string>()));
        Directory.Delete(folder, true);
    }

    [Fact]
    public void ResolveConflict_SameRunNeverOverwritesItself()
    {
        string path = Path.Combine(Path.GetTempPath(), "gpw-none-" + Guid.NewGuid().ToString("N"), "a.gp");
        var used = new HashSet<string>();

        string? first = FileNamer.ResolveConflict(path, ExistingFileMode.Overwrite, used);
        string? second = FileNamer.ResolveConflict(path, ExistingFileMode.Overwrite, used);

        Assert.Equal(path, first);
        Assert.EndsWith("a (2).gp", second);
    }
}
