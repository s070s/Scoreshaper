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

    [Fact]
    public void Render_KeepsTheSongsOwnName()
    {
        var values = new FileNameValues { Song = "Metallica_-_One", Part = 1 };

        Assert.Equal("Metallica_-_One - 1", FileNamer.Render("{song} - {section} - {part}", values));
        Assert.Equal("my__song_01", FileNamer.Render("{song}_{part:00}", new FileNameValues { Song = "my__song", Part = 1 }));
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
        using var temp = new TempFolder("names");
        string folder = temp.Path;
        string path = Path.Combine(folder, "a.gp");
        File.WriteAllText(path, "x");

        Assert.Null(FileNamer.ResolveConflict(path, ExistingFileMode.Skip, new HashSet<string>()));
        Assert.Equal(path, FileNamer.ResolveConflict(path, ExistingFileMode.Overwrite, new HashSet<string>()));
        Assert.Equal(Path.Combine(folder, "a (2).gp"), FileNamer.ResolveConflict(path, ExistingFileMode.AddNumber, new HashSet<string>()));
    }

    [Fact]
    public void ResolveConflicts_GivesAPartsFilesTheSameNumber()
    {
        using var temp = new TempFolder("names");
        string folder = temp.Path;
        File.WriteAllText(Path.Combine(folder, "x - 1.gp"), "old");
        string[] paths = [Path.Combine(folder, "x - 1.gp"), Path.Combine(folder, "x - 1.mid")];

        var finalPaths = FileNamer.ResolveConflicts(paths, ExistingFileMode.AddNumber, new HashSet<string>());

        Assert.Equal(["x - 1 (2).gp", "x - 1 (2).mid"], finalPaths.Select(Path.GetFileName));
    }

    [Fact]
    public void UnknownNames_FindsMisspelledVariablesAndSuggestsTheClosest()
    {
        Assert.Equal(["sng", "sectoin"], FileNamer.UnknownNames("{sng} - {part:00} {sectoin} {SONG} {track}"));
        Assert.Empty(FileNamer.UnknownNames("{song} - {part:00} - {section}"));
        Assert.Equal("song", FileNamer.SuggestName("sng"));
        Assert.Equal("section", FileNamer.SuggestName("sectoin"));
        Assert.Null(FileNamer.SuggestName("zzzzzzzz"));
    }

    [Fact]
    public void Example_FillsTheTemplateWithTheFirstSongsName()
    {
        Assert.Equal("Demo Song - 01 - Intro", FileNamer.Example("{song} - {part:00} - {section}", "Demo Song"));
        Assert.Equal("Demo Song - Guitar", FileNamer.Example("{song} - {track}", "Demo Song"));
    }

    [Fact]
    public void TemplateWithTrack_AddsTheTrackOnlyWhenTheTemplateHasNone()
    {
        Assert.Equal("{song} - {part:00} - {track}", FileNamer.TemplateWithTrack("{song} - {part:00}"));
        Assert.Equal("{song} - {Track} - {part}", FileNamer.TemplateWithTrack("{song} - {Track} - {part}"));
        Assert.Equal("Song - 01 - Bass", FileNamer.Render(FileNamer.TemplateWithTrack("{song} - {part:00}"),
            new FileNameValues { Song = "Song", Part = 1, Track = "Bass" }));
    }

    [Fact]
    public void HasVariable_IgnoresLetterCaseAndPadding()
    {
        Assert.True(FileNamer.HasVariable("{Song} - {part:00}", "song"));
        Assert.True(FileNamer.HasVariable("{Song} - {part:00}", "part"));
        Assert.False(FileNamer.HasVariable("{part:00} - {section}", "song"));
    }

    [Fact]
    public void NeedsShortening_IsTrueForANameLongerThanTheLimit()
    {
        Assert.True(FileNamer.NeedsShortening(new string('a', 177)));
        Assert.True(FileNamer.NeedsShortening(new string('a', FileNamer.MaxSongNameLength + 1)));
        Assert.False(FileNamer.NeedsShortening(new string('a', FileNamer.MaxSongNameLength)));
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
