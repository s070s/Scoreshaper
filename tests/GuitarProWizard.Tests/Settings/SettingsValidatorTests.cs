using GuitarProWizard.Core.Settings;

// Not namespace ...Tests.Settings: that name would hide the "Settings" variables of the other tests.
namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The folder checks: pasted paths are cleaned up, and a save folder that cannot be used says so in plain words.</summary>
public sealed class SettingsValidatorTests : IDisposable
{
    private const string InputField = "Input.InputFolder";
    private const string OutputField = "Output.OutputFolder";

    private readonly TempFolder temp = new("validator");
    private readonly string songs;

    public SettingsValidatorTests()
    {
        songs = Path.Combine(temp.Path, "songs");
        Directory.CreateDirectory(songs);
    }

    public void Dispose() => temp.Dispose();

    private static WizardSettings SettingsWith(string inputFolder, string outputFolder)
    {
        var settings = new WizardSettings();
        settings.Input.InputFolder = inputFolder;
        settings.Output.OutputFolder = outputFolder;
        return settings;
    }

    private static List<SettingsProblem> ProblemsOf(WizardSettings settings, string field) =>
        SettingsValidator.Validate(settings).Where(problem => problem.Field == field).ToList();

    [Theory]
    [InlineData(TransposeMode.Off, true)]
    [InlineData(TransposeMode.BySemitones, false)]
    [InlineData(TransposeMode.ToKey, false)]
    public void SameFrets_NeedsATranspose_SoItIsAProblemOnlyWhenModeIsOff(TransposeMode mode, bool isProblem)
    {
        var settings = new WizardSettings();
        settings.Pitch.Mode = mode;
        settings.Pitch.Semitones = 2;
        settings.Pitch.TargetKey = "C/Am";
        settings.Pitch.Retune = RetuneTarget.SameFrets;

        var problems = ProblemsOf(settings, "Pitch.Retune");

        Assert.Equal(isProblem, problems.Count == 1);
        if (isProblem)
        {
            Assert.Equal("Same frets follows a transpose. Choose By semitones or To key under Mode.", problems[0].Message);
        }
    }

    [Theory]
    [InlineData(RetuneTarget.SameFrets, false)]
    [InlineData(RetuneTarget.Off, false)]
    [InlineData(RetuneTarget.DropD, true)]
    public void RetuneTracks_AreCheckedOnlyWhenTheTargetUsesThem(RetuneTarget target, bool isProblem)
    {
        var settings = new WizardSettings();
        settings.Pitch.Mode = TransposeMode.BySemitones;
        settings.Pitch.Semitones = 2;
        settings.Pitch.Retune = target;
        settings.Pitch.RetuneTracks = "\"unfinished";

        Assert.Equal(isProblem, ProblemsOf(settings, "Pitch.RetuneTracks").Count == 1);
    }

    [Fact]
    public void UnreadableNumber_AsksForAWholeNumberInTheBoxsOwnRange()
    {
        Assert.Equal("Type a whole number from 1 to 999.", SettingsValidator.UnreadableNumberProblem("Split.BarsPerPart")!.Message);
        Assert.Equal("Type a whole number from 1 to 64.", SettingsValidator.UnreadableNumberProblem("Split.BeatsPerPart")!.Message);
        Assert.Equal("Type a whole number from -24 to 24.", SettingsValidator.UnreadableNumberProblem("Pitch.Semitones")!.Message);
        Assert.Equal("Split.BarsPerPart", SettingsValidator.UnreadableNumberProblem("Split.BarsPerPart")!.Field);
        Assert.Null(SettingsValidator.UnreadableNumberProblem("Output.OutputFolder"));
    }

    [Fact]
    public void BadNoteRange_IsReportedAsATrackChangeWithTheWordsNoteRange()
    {
        var settings = new WizardSettings();
        settings.Tracks.Operations = [new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, PitchRanges = "X1-B2" }];

        string message = SettingsValidator.Validate(settings).Single(problem => problem.Field == SettingsProblem.OperationField(0)).Message;

        Assert.StartsWith("Track change 1: ", message);
        Assert.Contains("not a note range", message);
        Assert.DoesNotContain("pitch range", message);
    }

    [Fact]
    public void UnreadableCopies_NamesTheRowAndTheCopiesRange()
    {
        SettingsProblem problem = SettingsValidator.UnreadableCopiesProblem(2);

        Assert.Equal(SettingsProblem.OperationField(2), problem.Field);
        Assert.Equal("Type a whole number from 1 to 10.", problem.Message);
    }

    [Fact]
    public void EveryNBeats_DoesNotCheckThePartRulesItDoesNotUse()
    {
        var settings = SettingsWith(songs, Path.Combine(temp.Path, "out"));
        settings.Split.Method = SplitMethod.EveryNBeats;
        settings.Split.MinimumBarsPerPart = 40;
        settings.Split.MaximumBarsPerPart = 8;

        Assert.Empty(ProblemsOf(settings, "Split.MaximumBarsPerPart"));

        settings.Split.Method = SplitMethod.EveryNBars;

        Assert.NotEmpty(ProblemsOf(settings, "Split.MaximumBarsPerPart"));
    }

    [Fact]
    public void WholeSong_DoesNotCheckThePartRulesItDoesNotUse()
    {
        var settings = SettingsWith(songs, Path.Combine(temp.Path, "out"));
        settings.Split.Method = SplitMethod.WholeSong;
        settings.Split.MinimumBarsPerPart = 40;
        settings.Split.MaximumBarsPerPart = 8;

        Assert.Empty(ProblemsOf(settings, "Split.MaximumBarsPerPart"));

        settings.Split.Method = SplitMethod.EveryNBars;

        Assert.NotEmpty(ProblemsOf(settings, "Split.MaximumBarsPerPart"));
    }

    [Fact]
    public void ANumberOfAnotherSplitMethod_IsNotChecked()
    {
        var settings = SettingsWith(songs, Path.Combine(temp.Path, "out"));
        settings.Split.Method = SplitMethod.BySections;
        settings.Split.BarsPerPart = 0;
        settings.Split.BeatsPerPart = 0;
        settings.Split.NumberOfParts = 0;
        settings.Split.EmptyBarsInRow = 0;

        Assert.Empty(ProblemsOf(settings, "Split.BarsPerPart"));
        Assert.Empty(ProblemsOf(settings, "Split.BeatsPerPart"));
        Assert.Empty(ProblemsOf(settings, "Split.NumberOfParts"));
        Assert.Empty(ProblemsOf(settings, "Split.EmptyBarsInRow"));
    }

    [Theory]
    [InlineData(SplitMethod.EveryNBars, "Split.BarsPerPart")]
    [InlineData(SplitMethod.EveryNBeats, "Split.BeatsPerPart")]
    [InlineData(SplitMethod.EqualParts, "Split.NumberOfParts")]
    [InlineData(SplitMethod.ByEmptyBars, "Split.EmptyBarsInRow")]
    public void TheNumberOfTheChosenSplitMethod_IsChecked(SplitMethod method, string field)
    {
        var settings = SettingsWith(songs, Path.Combine(temp.Path, "out"));
        settings.Split.Method = method;
        settings.Split.BarsPerPart = 0;
        settings.Split.BeatsPerPart = 0;
        settings.Split.NumberOfParts = 0;
        settings.Split.EmptyBarsInRow = 0;

        Assert.NotEmpty(ProblemsOf(settings, field));
    }

    [Fact]
    public void QuotedPath_IsAccepted()
    {
        var settings = SettingsWith($"\"{songs}\"", Path.Combine(temp.Path, "out"));

        Assert.Empty(SettingsValidator.Validate(settings));
    }

    [Fact]
    public void PathWithLeadingAndTrailingSpaces_IsAccepted()
    {
        var settings = SettingsWith($"  {songs} ", $" \"{Path.Combine(temp.Path, "out")}\" ");

        Assert.Empty(SettingsValidator.Validate(settings));
    }

    [Fact]
    public void PathWithAnEnvironmentVariable_IsAccepted()
    {
        var settings = SettingsWith("%TEMP%", Path.Combine(temp.Path, "out"));

        Assert.Empty(ProblemsOf(settings, InputField));
    }

    [Fact]
    public void CleanFolders_WritesTheCleanedPathsBack()
    {
        var settings = SettingsWith($"\"{songs}\"", $" {Path.Combine(temp.Path, "out")} ");

        FolderPaths.CleanFolders(settings);

        Assert.Equal(songs, settings.Input.InputFolder);
        Assert.Equal(Path.Combine(temp.Path, "out"), settings.Output.OutputFolder);
    }

    [Fact]
    public void FileNameTemplate_NamesAMisspelledVariableAndSuggestsTheRightOne()
    {
        var settings = SettingsWith("", "");
        settings.Output.FileNameTemplate = "{sng} - {part:00} {sectoin}";

        var problem = Assert.Single(ProblemsOf(settings, "Output.FileNameTemplate"));

        Assert.Equal("{sng} cannot be used in a file name. Did you mean {song}? {sectoin} cannot be used in a file name. Did you mean {section}?", problem.Message);
        settings.Output.FileNameTemplate = "{song} - {part:00} - {section}";
        Assert.Empty(ProblemsOf(settings, "Output.FileNameTemplate"));
    }

    [Fact]
    public void SongFilePath_GivesTheSongFileMessage()
    {
        string songFile = Path.Combine(songs, "riff.gp");
        File.WriteAllText(songFile, "x");

        var problem = Assert.Single(ProblemsOf(SettingsWith(songFile, Path.Combine(temp.Path, "out")), InputField));

        Assert.Equal("That is a song file; choose the folder that holds it.", problem.Message);
        Assert.False(problem.IsMissingInput);
    }

    [Fact]
    public void EmptyFolders_AreMarkedAsMissingInput_AndATypedFolderThatIsNotThereIsNot()
    {
        var empty = SettingsValidator.Validate(SettingsWith("", ""));
        var typed = ProblemsOf(SettingsWith(Path.Combine(temp.Path, "nothing"), Path.Combine(temp.Path, "out")), InputField);

        Assert.Equal([InputField, OutputField], empty.Select(problem => problem.Field));
        Assert.All(empty, problem => Assert.True(problem.IsMissingInput));
        Assert.False(Assert.Single(typed).IsMissingInput);
    }

    [Fact]
    public void SaveFolderOnAMissingDrive_GivesThePlainMessage()
    {
        char freeLetter = Enumerable.Range('D', 'Z' - 'D' + 1).Select(letter => (char)letter).First(letter => !Directory.Exists($@"{letter}:\"));

        var problem = Assert.Single(ProblemsOf(SettingsWith(songs, $@"{freeLetter}:\nowhere\out"), OutputField));

        Assert.Equal($"The save folder cannot be used: the drive {freeLetter}: is not available. Choose another folder.", problem.Message);
    }

    [Fact]
    public void SaveFolderThatIsAFile_GivesThePlainMessage()
    {
        string file = Path.Combine(temp.Path, "notes.txt");
        File.WriteAllText(file, "x");

        var problem = Assert.Single(ProblemsOf(SettingsWith(songs, file), OutputField));

        Assert.Equal("The save folder cannot be used: a file with that name already exists. Choose another folder.", problem.Message);
    }

    [Fact]
    public void SaveFolderInsideAFile_GivesThePlainMessage()
    {
        string file = Path.Combine(temp.Path, "notes.txt");
        File.WriteAllText(file, "x");

        var problem = Assert.Single(ProblemsOf(SettingsWith(songs, Path.Combine(file, "out")), OutputField));

        Assert.Equal("The save folder cannot be used: \"notes.txt\" is a file, not a folder. Choose another folder.", problem.Message);
    }

    [Theory]
    [InlineData("<")]
    [InlineData("?")]
    [InlineData("|")]
    public void SaveFolderWithInvalidCharacters_GivesThePlainMessage(string badCharacter)
    {
        var problem = Assert.Single(ProblemsOf(SettingsWith(songs, Path.Combine(temp.Path, $"out{badCharacter}x")), OutputField));

        Assert.Equal(
            "The save folder cannot be used: the folder name has characters Windows does not allow (< > : \" | ? *). Choose another folder.",
            problem.Message);
    }

    [Fact]
    public void SaveFolderThatIsNotThereYetOnAnExistingDrive_IsAccepted_AndNotCreatedByTheCheck()
    {
        string newFolder = Path.Combine(temp.Path, "new", "deeper", "out");

        Assert.Empty(ProblemsOf(SettingsWith(songs, newFolder), OutputField));
        Assert.False(Directory.Exists(newFolder));
    }

    [Fact]
    public void NoFileTypes_IsReportedAlsoWhileTheSaveFolderIsStillEmpty()
    {
        var settings = SettingsWith(songs, "");
        settings.Input.FileTypes = [];

        var fields = SettingsValidator.Validate(settings).Select(problem => problem.Field).ToList();

        Assert.Contains("Input.FileTypes", fields);
        Assert.Contains(OutputField, fields);
    }

    [Fact]
    public void RepeatLengthProblems_UseTheWordRepeat_NotPattern()
    {
        var settings = SettingsWith(songs, Path.Combine(temp.Path, "out"));
        settings.Match.MinimumPatternBars = 8;
        settings.Match.MaximumPatternBars = 4;
        settings.Duplicates.CopiesToKeep = 0;
        settings.Match.SimilarityPercent = 10;
        var problems = SettingsValidator.Validate(settings);

        Assert.Equal("Longest repeat must be at least the shortest repeat.", Assert.Single(problems, problem => problem.Field == "Match.MaximumPatternBars").Message);
        Assert.Equal("Repeats to keep must be between 1 and 99.", Assert.Single(problems, problem => problem.Field == "Duplicates.CopiesToKeep").Message);
        Assert.Equal("How alike must be between 50 and 100.", Assert.Single(problems, problem => problem.Field == "Match.SimilarityPercent").Message);
    }

    [Fact]
    public void NetworkSaveFolder_IsNotCheckedOnTheDisk()
    {
        Assert.Empty(ProblemsOf(SettingsWith(songs, @"\\no-such-server\share\out"), OutputField));
    }

    [Fact]
    public void LibraryLevelsOfZero_MeanAny_AndKeysMayBeWrittenLikeAFileName()
    {
        var settings = SettingsWith(songs, Path.Combine(temp.Path, "out"));
        settings.Library.MinimumLevel = 0;
        settings.Library.MaximumLevel = 0;
        settings.Library.Keys = "C-Am, G/Em";

        var fields = SettingsValidator.Validate(settings, checkFolders: false).Select(problem => problem.Field).ToList();

        Assert.DoesNotContain("Library.MinimumLevel", fields);
        Assert.DoesNotContain("Library.MaximumLevel", fields);
        Assert.DoesNotContain("Library.Keys", fields);
    }

    [Fact]
    public void KeyAndFileNameErrors_UseTheAppsOwnWords()
    {
        var settings = SettingsWith("", "");
        settings.Library.Keys = "H Major";
        settings.Output.FileNameTemplate = "";

        Assert.Equal("\"H Major\" is not a key. Write keys like C/Am, G/Em or Bb/Gm.", Assert.Single(ProblemsOf(settings, "Library.Keys")).Message);
        Assert.Equal("Type a file name, for example {song} - {part:00}.", Assert.Single(ProblemsOf(settings, "Output.FileNameTemplate")).Message);
    }

    [Fact]
    public void LibraryLevelAbove10_IsStillRejected()
    {
        var settings = SettingsWith(songs, Path.Combine(temp.Path, "out"));
        settings.Library.MaximumLevel = 11;

        var fields = SettingsValidator.Validate(settings, checkFolders: false).Select(problem => problem.Field).ToList();

        Assert.Contains("Library.MaximumLevel", fields);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(30, false)]
    [InlineData(0, true)]
    [InlineData(31, true)]
    public void BackupMinutes_MustBeFromOneToThirty(int minutes, bool isRejected)
    {
        var settings = SettingsWith(inputFolder: "", outputFolder: "");
        settings.Output.BackupMinutes = minutes;

        var fields = SettingsValidator.Validate(settings, checkFolders: false).Select(problem => problem.Field).ToList();

        Assert.Equal(isRejected, fields.Contains("Output.BackupMinutes"));
        Assert.Equal("Type a whole number from 1 to 30.", SettingsValidator.UnreadableNumberProblem("Output.BackupMinutes")!.Message);
    }

    [Fact]
    public void EveryPreset_StartsWithTheFiveMinuteBackup()
    {
        // "Reset to the preset" loads the preset's settings, so this is the value it goes back to.
        foreach (string name in BuiltInPresets.Names)
        {
            Assert.Equal(5, BuiltInPresets.Create(name).Output.BackupMinutes);
        }
    }

    [Theory]
    [InlineData("Split.MaximumBarsPerPart", false)]
    [InlineData("Split.MaximumBarsPerPart", true)]
    [InlineData("Duplicates.CopiesToKeep", false)]
    [InlineData("Duplicates.CopiesToKeep", true)]
    [InlineData("Sheets.BarsPerLine", false)]
    [InlineData("Sheets.BarsPerLine", true)]
    [InlineData("Output.FileNameTemplate", false)]
    [InlineData("Output.FileNameTemplate", true)]
    public void AWrongValue_IsAProblemOnlyWhenItsRowIsUsed(string field, bool isUsed)
    {
        var settings = SettingsWith(songs, Path.Combine(temp.Path, "out"));
        settings.Split.Method = SplitMethod.EqualParts;
        settings.Duplicates.Mode = DuplicateRemovalMode.Off;
        settings.Output.Format = OutputFormat.CatalogOnly;
        switch (field)
        {
            case "Split.MaximumBarsPerPart":
                settings.Split.Method = isUsed ? SplitMethod.EveryNBars : SplitMethod.EqualParts;
                settings.Split.MinimumBarsPerPart = 20;
                settings.Split.MaximumBarsPerPart = 16;
                break;
            case "Duplicates.CopiesToKeep":
                settings.Duplicates.AcrossSongs = isUsed;
                settings.Duplicates.CopiesToKeep = 0;
                break;
            case "Sheets.BarsPerLine":
                settings.Output.Format = isUsed ? OutputFormat.GuitarPro : OutputFormat.CatalogOnly;
                settings.Sheets.MakeSheets = true;
                settings.Sheets.BarsPerLine = 99;
                break;
            default:
                settings.Output.Format = isUsed ? OutputFormat.GuitarPro : OutputFormat.CatalogOnly;
                settings.Output.FileNameTemplate = "{nothing}";
                break;
        }

        Assert.Equal(isUsed, ProblemsOf(settings, field).Count > 0);
    }

    [Theory]
    [InlineData("Output.BackupMinutes")]
    [InlineData("Editor.VelocityStep")]
    public void AWrongEditorNumber_ShowsOnItsRowButDoesNotStopARun(string field)
    {
        var settings = SettingsWith(songs, Path.Combine(temp.Path, "out"));
        settings.Output.BackupMinutes = field == "Output.BackupMinutes" ? 45 : 5;
        settings.Editor.VelocityStep = field == "Editor.VelocityStep" ? 0 : settings.Editor.VelocityStep;

        SettingsProblem problem = Assert.Single(SettingsValidator.Validate(settings));

        Assert.Equal(field, problem.Field);
        Assert.False(problem.StopsRun);
        Assert.False(SettingsValidator.UnreadableNumberProblem(field)!.StopsRun);
    }

    private const string NotAWholePath = @"it is not a whole path with its drive, such as C:\Music\My riffs. Choose another folder.";

    [Theory]
    [InlineData("My riffs")]
    [InlineData("C:Riffs")]
    [InlineData(@"\Riffs")]
    public void SaveFolder_ThatIsNotAWholePath_IsAProblem(string typed)
    {
        var problem = Assert.Single(ProblemsOf(SettingsWith(songs, typed), OutputField));

        Assert.Equal("The save folder cannot be used: " + NotAWholePath, problem.Message);
    }

    [Fact]
    public void SaveFolder_WrittenAsAWholePath_StaysFine()
    {
        string whole = Path.Combine(temp.Path, "out");

        foreach (string typed in new[] { whole, $"\"{whole}\"", @"%TEMP%\ss-riffs", @"\\server\share\riffs" })
        {
            Assert.Empty(ProblemsOf(SettingsWith(songs, typed), OutputField));
        }
    }

    [Fact]
    public void SongsFolder_ThatIsOnlyAName_IsNotAWholePath()
    {
        var problem = Assert.Single(ProblemsOf(SettingsWith("My riffs", Path.Combine(temp.Path, "out")), InputField));

        Assert.Equal("The songs folder cannot be used: " + NotAWholePath, problem.Message);
    }

    [Fact]
    public void SongsFolder_ThatIsADriveAlone_IsStillTaken()
    {
        var problems = ProblemsOf(SettingsWith("E:", Path.Combine(temp.Path, "out")), InputField);

        Assert.DoesNotContain(problems, problem => problem.Message.Contains("whole path", StringComparison.Ordinal));
    }
}
