using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The command line's options and exit codes, held in Core.</summary>
public sealed class CommandLineOptionsTests
{
    private static string ErrorOf(params string[] args)
    {
        Assert.Null(CommandLineOptions.Parse(args, out string error));
        return error;
    }

    [Fact]
    public void AnUnknownOption_IsRefused() => Assert.Equal("Unknown option --inptu.", ErrorOf("--inptu", "a"));

    [Fact]
    public void AMissingValue_IsRefused()
    {
        Assert.Equal("Missing value after --input.", ErrorOf("--input", "--output", "b"));
        Assert.Equal("Both --input and --output are required.", ErrorOf("--input", "a"));
    }

    [Theory]
    [InlineData("--input", "")]
    [InlineData("--input", " ")]
    [InlineData("--output", "")]
    [InlineData("--output", " ")]
    [InlineData("--preset", "")]
    [InlineData("--preset", " ")]
    [InlineData("--settings", "")]
    [InlineData("--settings", " ")]
    [InlineData("--key", "")]
    [InlineData("--key", " ")]
    public void AnEmptyValue_IsAMissingValue(string name, string value) => Assert.Equal($"Missing value after {name}.", ErrorOf(name, value));

    [Theory]
    [InlineData("--input", "C:\\My songs\" --output D:\\out")]
    [InlineData("--output", "D:\\out\" --input C:\\My")]
    public void AValueWithAQuoteSign_IsExplained(string name, string value) => Assert.Equal(
        $"The text after {name} holds a quote sign. When a folder in quotes ends with a backslash, leave that backslash out.", ErrorOf(name, value, "songs"));

    [Fact]
    public void AFolderThatEndsInABackslash_IsReadAsItIs() =>
        Assert.Equal("C:\\songs\\", CommandLineOptions.Parse(["--input", "C:\\songs\\", "--output", "b"], out _)!.Input);

    [Fact]
    public void AKey_NeedsASongAndAKey()
    {
        Assert.StartsWith("--key needs a song and a key", ErrorOf("--input", "a", "--output", "b", "--key", "song.gp"));

        var options = CommandLineOptions.Parse(["--input", "a", "--output", "b", "--key", "song.gp=G/Em", "--move-copies"], out _)!;

        Assert.Equal("song.gp", options.KeyChoices.Single().File);
        Assert.Equal("G/Em", options.KeyChoices.Single().Key);
        Assert.True(options.MoveCopies);
    }

    [Fact]
    public void APresetsOldName_IsReadAndStillKnown()
    {
        const string oldName = "Split every track separately";

        var options = CommandLineOptions.Parse(["--input", "a", "--output", "b", "--preset", oldName], out _)!;

        Assert.Equal(oldName, options.Preset);
        Assert.NotNull(BuiltInPresets.RenamedTo(options.Preset));
    }

    [Theory]
    [InlineData(0, false, "", 0)]
    [InlineData(2, false, "", 1)]
    [InlineData(0, true, "", 3)]
    [InlineData(1, true, "", 3)]
    [InlineData(1, true, "The disk is full.", 1)]
    public void TheExitCode_FollowsTheResult(int failed, bool cancelled, string stoppedBecause, int expected)
    {
        var result = new BatchResult { Failed = failed, WasCancelled = cancelled, StoppedBecause = stoppedBecause, Files = [new FileReport()] };

        Assert.Equal(expected, CommandLineExit.CodeOf(result));
    }

    [Theory]
    [InlineData(0, 0, false, 0, 5)]
    [InlineData(1, 1, false, 0, 5)]
    [InlineData(1, 0, true, 0, 5)]
    [InlineData(1, 0, false, 1, 5)]
    [InlineData(1, 0, false, 0, 0)]
    public void TheExitCode_SaysWhenSomethingWasLeftOut(int songs, int unreadableFolders, bool isReportUnsaved, int sheetsMissing, int expected)
    {
        var song = new FileReport();
        song.Parts.Add(new PartReport { SheetsMissing = sheetsMissing });
        var result = new BatchResult
        {
            Files = [.. Enumerable.Repeat(song, songs)],
            UnreadableFolders = [.. Enumerable.Repeat("Locked", unreadableFolders)],
            IsReportUnsaved = isReportUnsaved,
        };

        Assert.Equal(expected, CommandLineExit.CodeOf(result));
    }

    [Theory]
    [InlineData("sub\\Song.gp", "--key \"sub\\Song.gp=<key>\"")]
    [InlineData("Don't.gp", "--key \"Don't.gp=<key>\"")]
    [InlineData("Song $(Get-Date).gp", "--key 'Song $(Get-Date).gp=<key>' (for PowerShell)")]
    [InlineData("A$AP's.gp", "--key 'A$AP''s.gp=<key>' (for PowerShell)")]
    [InlineData("A$AP\u2019s.gp", "--key 'A$AP\u2019\u2019s.gp=<key>' (for PowerShell)")]
    public void TheKeyOption_CannotRunACommandFromASongsName(string relativePath, string expected)
    {
        Assert.Equal(expected, CommandLineNotices.KeyOption(relativePath));
    }
}

/// <summary>What the command line says about a --key that names no song or that the run cannot use.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class CommandLineKeysTests : IDisposable
{
    private const string ToC = "Songs moved to C Major";

    private readonly TempFolder temp = new("clikeys");

    public CommandLineKeysTests()
    {
        Directory.CreateDirectory(Path.Combine(temp.Path, "sub"));
        File.WriteAllBytes(Path.Combine(temp.Path, "sub", "song.gp"), [1]);
    }

    public void Dispose() => temp.Dispose();

    private static CommandLineOptions Options(params string[] more)
    {
        string[] folders = ["--input", "a", "--output", "b"];
        return CommandLineOptions.Parse([.. folders, .. more], out _)!;
    }

    private WizardSettings SettingsFor(string preset, CommandLineOptions options)
    {
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = temp.Path;
        settings.Input.KeyChoices.AddRange(options.KeyChoices);
        return settings;
    }

    [Fact]
    public void ASongPathWithASlash_IsReadAsTheRunWritesIt()
    {
        var options = Options("--key", "sub/song.gp=G/Em");

        Assert.Equal(@"sub\song.gp", options.KeyChoices.Single().File);
        Assert.Equal("", CommandLineKeys.Problem(options, SettingsFor(ToC, options)));
    }

    [Fact]
    public void ASongThatIsNotThere_IsRefused()
    {
        var options = Options("--key", "sub/sonk.gp=G/Em");

        Assert.Equal(@"There is no song sub\sonk.gp in the input folder.", CommandLineKeys.Problem(options, SettingsFor(ToC, options)));
    }

    [Fact]
    public void ATypedKeyWithoutMovingToAKey_IsRefused_ButAKeyOfTheSettingsFileIsNot()
    {
        var typed = Options("--key", "sub/song.gp=G/Em");
        var saved = SettingsFor(BuiltInPresets.DefaultPresetName, typed);

        Assert.Equal("--key only works when songs are moved to a key, for example with --preset \"Songs moved to C Major\".",
            CommandLineKeys.Problem(typed, saved));
        Assert.Equal("", CommandLineKeys.Problem(Options(), saved));
    }

    [Fact]
    public void OnlyChosenKeys_NeedsAKey()
    {
        var options = Options("--only-chosen-keys");
        var settings = SettingsFor(ToC, options);

        Assert.Equal("--only-chosen-keys needs at least one --key.", CommandLineKeys.Problem(options, settings));

        settings.Input.KeyChoices.Add(new KeyChoice { File = "other.gp", Key = "G/Em" });
        Assert.Equal("", CommandLineKeys.Problem(options, settings));
    }

    [Theory]
    [InlineData("G/Em", "Key of clear.gp is clear (C/Am), so --key was not used.")]
    [InlineData("C/Am", "")]
    public void AfterTheRun_AClearSongWithAnotherKey_IsNamed(string typedKey, string expected)
    {
        var score = TestSongs.FromAlphaTex(":4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 | 3.5 2.4 0.3 1.2 |");
        var report = new FileReport { RelativePath = "clear.gp", Facts = SongFacts.Read(score) };
        Assert.Equal("C/Am", report.Facts.Key.Text);
        var options = Options("--key", $"clear.gp={typedKey}");

        var lines = CommandLineKeys.UnusedLines(options, new BatchResult { Files = [report] });

        Assert.Equal(expected, string.Join("|", lines));
    }
}
