using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// A settings problem. Field is the setting path, e.g. "Split.BarsPerPart" or "Tracks.Operations[0]".
/// IsMissingInput: the field is simply still empty (a to-do, not a mistake), so the window waits to show it until the buyer touches the field.
/// </summary>
public sealed record SettingsProblem(string Field, string Message, bool IsMissingInput = false)
{
    /// <summary>False for a number only the Editor reads: it is shown on its row, but Preview, Process and the command line go on.</summary>
    public bool StopsRun { get; init; } = true;

    /// <summary>The field name of track operation row "index", so the app can show the problem next to that row.</summary>
    public static string OperationField(int index) => $"Tracks.Operations[{index}]";
}

/// <summary>Checks settings before a run (spec section 10, "Input validation").</summary>
public static class SettingsValidator
{
    /// <param name="isDemo">True also finds what only the full version can do; null = the edition of this program.</param>
    public static List<SettingsProblem> Validate(WizardSettings settings, bool checkFolders = true, bool? isDemo = null)
    {
        var problems = new List<SettingsProblem>();
        string demoProblem = isDemo ?? ProductInfo.IsDemo ? DemoFeatures.RunProblem(settings) : "";
        if (demoProblem.Length > 0)
        {
            problems.Add(new("PresetName", demoProblem));
        }

        if (checkFolders)
        {
            CheckFolders(settings, problems);
        }

        // A catalogue-only run switches these pages off, so a wrong value there must not stop it: it could not be corrected.
        if (SettingRules.WritesSongFiles(settings.Output.Format))
        {
            CheckSplit(settings.Split, problems);
            CheckMatch(settings.Match, problems);
            CheckDuplicates(settings.Duplicates, problems);
            CheckTracks(settings.Tracks, problems);
            CheckPitch(settings.Pitch, problems);
            CheckPractice(settings.Practice, problems);
        }

        CheckLibrary(settings.Library, problems);
        CheckOutput(settings.Output, problems);
        if (SettingRules.UsesSheets(settings.Sheets.MakeSheets, settings.Output.Format))
        {
            CheckNumber(problems, "Sheets.BarsPerLine", settings.Sheets.BarsPerLine);
        }

        CheckNumber(problems, "Output.BackupMinutes", settings.Output.BackupMinutes);
        CheckNumber(problems, "Editor.VelocityStep", settings.Editor.VelocityStep);
        return problems;
    }

    /// <summary>The problems of the folders alone: the only ones that ask the disk, so the window asks for them in the background.</summary>
    public static List<SettingsProblem> FolderProblems(WizardSettings settings)
    {
        var problems = new List<SettingsProblem>();
        CheckFolders(settings, problems);
        return problems;
    }

    /// <summary>All problems, with the folder problems that were asked for before.</summary>
    public static List<SettingsProblem> Validate(WizardSettings settings, IReadOnlyList<SettingsProblem> folderProblems) =>
        [.. folderProblems, .. Validate(settings, checkFolders: false)];

    /// <summary>
    /// The problem for a number box whose text is not a whole number (abc, 4.5, empty): the setting keeps its last good
    /// value, so only the window can see it. Null for a field that is not a number box.
    /// </summary>
    public static SettingsProblem? UnreadableNumberProblem(string field)
    {
        if (!NumberRanges.TryGetValue(field, out NumberRange? range))
        {
            return null;
        }

        return new SettingsProblem(field, $"Type a whole number from {range.Minimum} to {range.Maximum}.") { StopsRun = !IsEditorNumber(field) };
    }

    /// <summary>The same for the "Copies" box of the track operation in row "operationIndex" (shown next to that row).</summary>
    public static SettingsProblem UnreadableCopiesProblem(int operationIndex) =>
        new(SettingsProblem.OperationField(operationIndex),
            $"Type a whole number from {DuplicateOperation.MinimumCopies} to {DuplicateOperation.MaximumCopies}.");

    private static void CheckFolders(WizardSettings settings, List<SettingsProblem> problems)
    {
        string input = FolderPaths.Clean(settings.Input.InputFolder);
        string output = FolderPaths.Clean(settings.Output.OutputFolder);
        CheckInputFolder(input, problems);

        if (settings.Input.FileTypes.Count == 0)
        {
            problems.Add(new("Input.FileTypes", "Choose at least one file type."));
        }

        if (output.Length == 0)
        {
            problems.Add(new("Output.OutputFolder", "Choose the save folder for the new files (step 3, Where to save).", IsMissingInput: true));
            return;
        }

        // The output folder is never read as input, so an input folder inside it would find no songs.
        if (SourceScanner.IsSameOrInside(RealPaths.Of(input), RealPaths.Of(output)))
        {
            problems.Add(new("Output.OutputFolder", "The save folder must be different from the songs folder and must not contain it."));
        }
        else
        {
            CheckSaveFolder(output, problems);
        }
    }

    private static void CheckInputFolder(string input, List<SettingsProblem> problems)
    {
        const string Field = "Input.InputFolder";
        if (input.Length == 0)
        {
            problems.Add(new(Field, "Choose your songs folder (step 1, Your songs); it must exist.", IsMissingInput: true));
        }
        else if (IsOnlyAName(input))
        {
            problems.Add(new(Field, $"The songs folder cannot be used: {NotAWholePath}. Choose another folder."));
        }
        else if (File.Exists(input))
        {
            problems.Add(new(Field, "That is a song file; choose the folder that holds it."));
        }
        else if (!Directory.Exists(input))
        {
            problems.Add(new(Field, "The songs folder does not exist. Choose the folder that holds your songs."));
        }
    }

    private const string NotAWholePath = @"it is not a whole path with its drive, such as C:\Music\My riffs";

    /// <summary>True for a songs folder such as "My riffs"; a drive alone ("E:") is taken as it is.</summary>
    private static bool IsOnlyAName(string folder)
    {
        bool isDriveAlone = folder.Length == 2 && folder[1] == Path.VolumeSeparatorChar;
        return !isDriveAlone && !Path.IsPathFullyQualified(folder);
    }

    /// <summary>A save folder that does not exist yet is fine on a drive that is there: the run creates it.</summary>
    private static void CheckSaveFolder(string output, List<SettingsProblem> problems)
    {
        string reason = SaveFolderProblem(output);
        if (reason.Length > 0)
        {
            problems.Add(new("Output.OutputFolder", $"The save folder cannot be used: {reason}. Choose another folder."));
        }
    }

    /// <summary>Why the folder can never be made or written to, or "" when it exists or can be created.</summary>
    private static string SaveFolderProblem(string folder)
    {
        // Windows would complete a name with the folder the app was started in: nobody chose that place.
        if (!Path.IsPathFullyQualified(folder))
        {
            return NotAWholePath;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(folder);
        }
        catch (PathTooLongException)
        {
            return "the folder name is too long";
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            return $"the folder name has characters Windows does not allow ({InvalidCharactersText})";
        }

        string root = Path.GetPathRoot(fullPath) ?? "";
        foreach (string name in fullPath[root.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return $"the folder name has characters Windows does not allow ({InvalidCharactersText})";
            }
        }

        // A network folder (\\server\share) is not checked: asking a server that is away would make the window wait.
        bool isDriveLetter = root.Length == 3 && root[1] == Path.VolumeSeparatorChar;
        if (!isDriveLetter)
        {
            return "";
        }

        if (Directory.Exists(fullPath))
        {
            return "";
        }

        if (File.Exists(fullPath))
        {
            return "a file with that name already exists";
        }

        if (!Directory.Exists(root))
        {
            return $"the drive {root[..2]} is not available";
        }

        return FileInsideThePath(fullPath);
    }

    internal const string InvalidCharactersText = "< > : \" | ? *";

    /// <summary>A file where a folder is needed ("C:\notes.txt\out"), or "" when the first folder that exists is a folder.</summary>
    private static string FileInsideThePath(string fullPath)
    {
        string? parent = Path.GetDirectoryName(fullPath);
        while (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
        {
            if (File.Exists(parent))
            {
                return $"\"{Path.GetFileName(parent)}\" is a file, not a folder";
            }

            parent = Path.GetDirectoryName(parent);
        }

        return "";
    }

    private static void CheckSplit(SplitSettings split, List<SettingsProblem> problems)
    {
        // Only the number of the chosen method is checked: a wrong number left in an unused (greyed) box cannot block a run.
        switch (split.Method)
        {
            case SplitMethod.EveryNBars:
                CheckNumber(problems, "Split.BarsPerPart", split.BarsPerPart);
                break;
            case SplitMethod.EveryNBeats:
                CheckNumber(problems, "Split.BeatsPerPart", split.BeatsPerPart);
                break;
            case SplitMethod.EqualParts:
                CheckNumber(problems, "Split.NumberOfParts", split.NumberOfParts);
                break;
            case SplitMethod.ByEmptyBars:
                CheckNumber(problems, "Split.EmptyBarsInRow", split.EmptyBarsInRow);
                break;
        }

        // "Whole song" and "Every N beats" never use the part rules (they are greyed in the window), so they cannot block a run.
        if (SettingRules.UsesPartRules(split.Method))
        {
            CheckPartRules(split, problems);
        }

        if (split.Method == SplitMethod.ByRepeats && !SettingRules.AllowsByRepeats(split.WriteOutRepeats))
        {
            problems.Add(new("Split.Method", "\"Between repeat signs\" cannot be used while \"Write out repeats\" is on."));
        }
    }

    private static void CheckPartRules(SplitSettings split, List<SettingsProblem> problems)
    {
        CheckNumber(problems, "Split.MinimumBarsPerPart", split.MinimumBarsPerPart);
        if (!SettingRules.UsesLongestPart(split.Method))
        {
            return;
        }

        CheckNumber(problems, "Split.MaximumBarsPerPart", split.MaximumBarsPerPart);
        if (split.MinimumBarsPerPart > split.MaximumBarsPerPart)
        {
            problems.Add(new("Split.MaximumBarsPerPart", "Longest part must be at least the shortest part."));
        }
    }

    private static void CheckMatch(MatchSettings match, List<SettingsProblem> problems)
    {
        CheckRange(problems, "Match.SimilarityPercent", "How alike", match.SimilarityPercent,
            SettingRules.LowestSimilarityPercent, SettingRules.HighestSimilarityPercent);
        CheckNumber(problems, "Match.MinimumPatternBars", match.MinimumPatternBars);
        CheckNumber(problems, "Match.MaximumPatternBars", match.MaximumPatternBars);
        if (match.MinimumPatternBars > match.MaximumPatternBars)
        {
            problems.Add(new("Match.MaximumPatternBars", "Longest repeat must be at least the shortest repeat."));
        }
    }

    private static void CheckDuplicates(DuplicateSettings duplicates, List<SettingsProblem> problems)
    {
        if (DuplicateRules.RepeatRowsAreUsed(duplicates.Mode, duplicates.AcrossSongs))
        {
            CheckNumber(problems, "Duplicates.CopiesToKeep", duplicates.CopiesToKeep);
        }
    }

    private static void CheckTracks(TrackSettings tracks, List<SettingsProblem> problems)
    {
        CheckRule(problems, "Tracks.KeepTracks", tracks.KeepTracks);
        if (tracks.AnalysisMode == AnalysisTracksMode.TrackRule)
        {
            CheckRule(problems, "Tracks.AnalysisRule", tracks.AnalysisRule);
        }

        for (int index = 0; index < tracks.Operations.Count; index++)
        {
            string message = TrackOperationRunner.Validate(tracks.Operations[index]);
            if (message.Length > 0)
            {
                TrackOperationSettings operation = tracks.Operations[index];
                bool isMissingRule = SettingRules.UsesTrackRule(operation.Kind) && string.IsNullOrWhiteSpace(operation.Rule);
                problems.Add(new(SettingsProblem.OperationField(index), $"Track change {index + 1}: {message}", isMissingRule));
            }
        }
    }

    private const int MostSemitones = 24;
    private const int FastestTempo = 999;

    private sealed record NumberRange(string Label, int Minimum, int Maximum);

    /// <summary>Every number box of the window: the name shown in its message and the numbers it accepts.</summary>
    private static readonly Dictionary<string, NumberRange> NumberRanges = new()
    {
        ["Split.BarsPerPart"] = new("Bars per part", 1, 999),
        ["Split.BeatsPerPart"] = new("Beats per part", 1, 64),
        ["Split.NumberOfParts"] = new("Number of parts", 1, 999),
        ["Split.EmptyBarsInRow"] = new("Empty bars", 1, 999),
        ["Split.MinimumBarsPerPart"] = new("Shortest part", 1, 999),
        ["Split.MaximumBarsPerPart"] = new("Longest part", 1, 999),
        ["Match.MinimumPatternBars"] = new("Shortest repeat", 1, 64),
        ["Match.MaximumPatternBars"] = new("Longest repeat", 1, 64),
        ["Duplicates.CopiesToKeep"] = new("Repeats to keep", 1, 99),
        ["Pitch.Semitones"] = new("Semitones", -MostSemitones, MostSemitones),
        ["Sheets.BarsPerLine"] = new("Bars per line", 0, SheetRules.MostBarsPerLine),
        ["Output.BackupMinutes"] = new("Minutes between backups", EditorBackups.LeastMinutes, EditorBackups.MostMinutes),
        ["Editor.VelocityStep"] = new("Velocity step", EditorSettings.LeastVelocityStep, EditorSettings.MostVelocityStep),
        ["Library.MinimumTempo"] = new("Lowest tempo", 0, FastestTempo),
        ["Library.MaximumTempo"] = new("Highest tempo", 0, FastestTempo),
        // 0 = any level, like the tempo boxes.
        ["Library.MinimumLevel"] = new("Lowest level", 0, SongLevels.Highest),
        ["Library.MaximumLevel"] = new("Highest level", 0, SongLevels.Highest),
    };

    private static bool IsEditorNumber(string field) => field is "Output.BackupMinutes" or "Editor.VelocityStep";

    private static void CheckPitch(PitchSettings pitch, List<SettingsProblem> problems)
    {
        if (pitch.Mode == TransposeMode.BySemitones && (pitch.Semitones == 0 || Math.Abs(pitch.Semitones) > MostSemitones))
        {
            problems.Add(new("Pitch.Semitones", $"Semitones must be from -{MostSemitones} to {MostSemitones}, and not 0."));
        }

        if (pitch.Mode == TransposeMode.ToKey && !KeyNames.TryParse(pitch.TargetKey, out _))
        {
            problems.Add(new("Pitch.TargetKey", "Choose the key to move to, like C major or E minor."));
        }

        // Same frets moves the strings by the transpose; with no transpose there is nothing to follow and songs are written unchanged.
        if (pitch.Retune == RetuneTarget.SameFrets && pitch.Mode == TransposeMode.Off)
        {
            problems.Add(new("Pitch.Retune", "Same frets follows a transpose. Choose By semitones or To key under Mode."));
        }

        // Same frets moves every tab track, so the track rule (greyed on the page) is not used.
        if (pitch.Retune is RetuneTarget.Off or RetuneTarget.SameFrets)
        {
            return;
        }

        CheckRule(problems, "Pitch.RetuneTracks", pitch.RetuneTracks);
        if (pitch.Retune == RetuneTarget.Custom && !Tunings.TryParseCustom(pitch.CustomTuning, out _, out string error))
        {
            problems.Add(new("Pitch.CustomTuning", error));
        }
    }

    private static void CheckPractice(PracticeSettings practice, List<SettingsProblem> problems)
    {
        if (!PracticeSpeeds.TryParse(practice.Speeds, out _, out string error))
        {
            problems.Add(new("Practice.Speeds", error));
        }
    }

    private static void CheckLibrary(LibrarySettings library, List<SettingsProblem> problems)
    {
        if (!KeyNames.TryParseList(library.Keys, out _, out string keyError))
        {
            problems.Add(new("Library.Keys", keyError));
        }

        CheckNumber(problems, "Library.MinimumTempo", library.MinimumTempo);
        CheckNumber(problems, "Library.MaximumTempo", library.MaximumTempo);
        if (library.MinimumTempo > 0 && library.MaximumTempo > 0 && library.MinimumTempo > library.MaximumTempo)
        {
            problems.Add(new("Library.MaximumTempo", "Highest tempo must be at least the lowest tempo."));
        }

        CheckNumber(problems, "Library.MinimumLevel", library.MinimumLevel);
        CheckNumber(problems, "Library.MaximumLevel", library.MaximumLevel);
        if (library.MaximumLevel > 0 && library.MinimumLevel > library.MaximumLevel)
        {
            problems.Add(new("Library.MaximumLevel", "Highest level must be at least the lowest level."));
        }
    }

    private static void CheckOutput(OutputSettings output, List<SettingsProblem> problems)
    {
        if (!SettingRules.WritesSongFiles(output.Format))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(output.FileNameTemplate))
        {
            problems.Add(new("Output.FileNameTemplate", "Type a file name, for example {song} - {part:00}."));
            return;
        }

        var unknownNames = FileNamer.UnknownNames(output.FileNameTemplate);
        if (unknownNames.Count > 0)
        {
            problems.Add(new("Output.FileNameTemplate", string.Join(" ", unknownNames.Select(UnknownNameMessage))));
        }
    }

    private static string UnknownNameMessage(string name)
    {
        string? suggestion = FileNamer.SuggestName(name);
        return suggestion == null
            ? $"{{{name}}} cannot be used in a file name."
            : $"{{{name}}} cannot be used in a file name. Did you mean {{{suggestion}}}?";
    }

    private static void CheckRule(List<SettingsProblem> problems, string field, string rule)
    {
        if (!TrackRule.TryParse(rule, out _, out string error))
        {
            problems.Add(new(field, error));
        }
    }

    private static void CheckNumber(List<SettingsProblem> problems, string field, int value)
    {
        NumberRange range = NumberRanges[field];
        CheckRange(problems, field, range.Label, value, range.Minimum, range.Maximum);
    }

    private static void CheckRange(List<SettingsProblem> problems, string field, string label, int value, int minimum, int maximum)
    {
        if (value < minimum || value > maximum)
        {
            problems.Add(new(field, $"{label} must be between {minimum} and {maximum}.") { StopsRun = !IsEditorNumber(field) });
        }
    }
}
