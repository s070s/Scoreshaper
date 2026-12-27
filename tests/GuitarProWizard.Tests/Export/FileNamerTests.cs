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

    private const string LongTemplate = "{artist} - {song} - {tuning} - {track} - {part:00}";

    // Room for about 66 letters before ".mid".
    private static readonly string DeepFolder = Path.Combine(Path.GetTempPath(), new string('f', 179 - Path.GetTempPath().Length));

    private static FileNameValues LongValues(string track, int part) => new()
    {
        Artist = new string('a', 30),
        Song = new string('s', 55),
        Tuning = "Standard, Standard, Drop D, Standard",
        Track = track,
        Part = part,
    };

    [Fact]
    public void FitName_ShortensTheLongValuesAndKeepsTrackAndNumber()
    {
        var names = new List<string>();
        foreach (string track in new[] { "Guitar 1", "Guitar 2" })
        {
            foreach (int part in new[] { 1, 2 })
            {
                string name = FileNamer.FitName(DeepFolder, LongTemplate, LongValues(track, part), ".mid");

                Assert.EndsWith($"{track} - {part:00}", name);
                Assert.True(Path.Combine(DeepFolder, name + ".mid").Length <= FileNamer.MaxPathLength, name);
                names.Add(name);
            }
        }

        Assert.Equal(4, names.Distinct().Count());
    }

    [Fact]
    public void FitName_WithAVeryLongTrackName_KeepsThePartNumber()
    {
        string name = FileNamer.FitName(DeepFolder, LongTemplate, LongValues(new string('t', 200), 7), ".mid");

        Assert.EndsWith(" - 07", name);
        Assert.True(Path.Combine(DeepFolder, name + ".mid").Length <= FileNamer.MaxPathLength, name);
    }

    [Fact]
    public void ShortenKeepingEnd_LeavesANameOfSixtyLetters()
    {
        string name = new string('a', 50) + " - bar 012";

        Assert.Equal(name, FileNamer.ShortenKeepingEnd(name, FileNamer.MaxSongNameLength));
    }

    [Theory]
    [InlineData("012")]
    [InlineData("013")]
    public void ShortenKeepingEnd_KeepsTheBarNumberOfARiff(string bar)
    {
        string name = $"Metallica-Battery-06-01-2026 - James Hetfield _ Lead Vocals - bar {bar}";

        string shortened = FileNamer.ShortenKeepingEnd(name, FileNamer.MaxSongNameLength);

        Assert.Equal($"Metallica-Battery-06-01-2026 - Ja … _ Lead Vocals - bar {bar}", shortened);
    }

    [Fact]
    public void ShortenKeepingEnd_ASecondCut_HasOneEllipsisAndTheSameEnd()
    {
        string name = new string('a', 50) + " - " + new string('b', 21);

        string twice = FileNamer.ShortenKeepingEnd(FileNamer.ShortenKeepingEnd(name, 60), 40);

        Assert.Equal(new string('a', 13) + " … " + new string('b', 21), twice);
    }

    [Fact]
    public void ShortenKeepingEnd_NeverStartsTheEndWithHalfAnEmoji()
    {
        string name = new string('a', 50) + "\U0001F3B8" + new string('b', 23);

        string shortened = FileNamer.ShortenKeepingEnd(name, FileNamer.MaxSongNameLength);

        Assert.Equal(new string('a', 33) + " … " + new string('b', 23), shortened);
    }

    [Fact]
    public void FitName_LeavesANameThatFitsAsItIs()
    {
        var values = new FileNameValues { Artist = "Demo Band", Song = "Song", Tuning = "Standard", Track = "Guitar", Part = 1 };

        Assert.Equal("Demo Band - Song - Standard - Guitar - 01", FileNamer.FitName(DeepFolder, LongTemplate, values, ".mid"));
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

    private static List<string?> RunOfTwoPartsWithOneName(string path, ExistingFileMode mode)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return [FileNamer.ResolveConflict(path, mode, used), FileNamer.ResolveConflict(path, mode, used)];
    }

    private static string Numbered(string path) => path[..^".gp".Length] + " (2).gp";

    [Fact]
    public void ResolveConflict_TwoPartsWithOneName_ASecondRunWithOverwriteWritesTheSameTwoFiles()
    {
        using var folder = new TempFolder("names");
        string path = Path.Combine(folder.Path, "Verse.gp");

        var first = RunOfTwoPartsWithOneName(path, ExistingFileMode.Overwrite);
        first.ForEach(name => File.WriteAllText(name!, "music"));
        var second = RunOfTwoPartsWithOneName(path, ExistingFileMode.Overwrite);

        Assert.Equal([path, Numbered(path)], first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void ResolveConflict_TwoPartsWithOneName_SkipWritesTheSecondOneWhenOnlyTheFirstIsThere()
    {
        using var folder = new TempFolder("names");
        string path = Path.Combine(folder.Path, "Verse.gp");
        File.WriteAllText(path, "music");

        var names = RunOfTwoPartsWithOneName(path, ExistingFileMode.Skip);

        Assert.Equal([null, Numbered(path)], names);
    }

    [Theory]
    [InlineData(ExistingFileMode.Skip)]
    [InlineData(ExistingFileMode.Overwrite)]
    [InlineData(ExistingFileMode.AddNumber)]
    public void CountToWrite_TwoPartsWithOneName_IsTheNumberOfFilesThatAreWritten(ExistingFileMode mode)
    {
        using var folder = new TempFolder("names");
        string path = Path.Combine(folder.Path, "Verse.gp");
        for (int run = 1; run <= 2; run++)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int part = 1; part <= 2; part++)
            {
                int counted = FileNamer.CountToWrite([path], mode, used);
                string? name = FileNamer.ResolveConflict(path, mode, used);

                Assert.Equal(name == null ? 0 : 1, counted);
                if (name != null)
                {
                    File.WriteAllText(name, "music");
                }
            }
        }
    }

    [Fact]
    public void ResolveConflict_Skip_WritesAgainAFileThatIsEmptyOrZeros_AndLeavesEveryOtherOne()
    {
        using var folder = new TempFolder("names");
        string empty = Path.Combine(folder.Path, "empty.gp");
        string zeros = Path.Combine(folder.Path, "zeros.gp");
        string other = Path.Combine(folder.Path, "other.gp");
        File.WriteAllBytes(empty, []);
        File.WriteAllBytes(zeros, new byte[100]);
        File.WriteAllText(other, "not a song");
        var used = new HashSet<string>();

        Assert.Equal(empty, FileNamer.ResolveConflict(empty, ExistingFileMode.Skip, used));
        Assert.Equal(zeros, FileNamer.ResolveConflict(zeros, ExistingFileMode.Skip, used));
        Assert.Null(FileNamer.ResolveConflict(other, ExistingFileMode.Skip, used));
    }
}
