using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Core.Settings;

/// <summary>A settings problem. Field is the setting path, e.g. "Split.BarsPerPart" or "Tracks.Operations[0]".</summary>
public sealed record SettingsProblem(string Field, string Message)
{
    /// <summary>The field name of track operation row "index", so the app can show the problem next to that row.</summary>
    public static string OperationField(int index) => $"Tracks.Operations[{index}]";
}

/// <summary>Checks settings before a run (spec section 10, "Input validation").</summary>
public static class SettingsValidator
{
    public static List<SettingsProblem> Validate(WizardSettings settings, bool checkFolders = true)
    {
        var problems = new List<SettingsProblem>();
        if (checkFolders)
        {
            CheckFolders(settings, problems);
        }

        CheckSplit(settings.Split, problems);
        CheckMatch(settings.Match, problems);
        CheckDuplicates(settings.Duplicates, problems);
        CheckTracks(settings.Tracks, problems);
        CheckPitch(settings.Pitch, problems);
        CheckPractice(settings.Practice, problems);
        CheckLibrary(settings.Library, problems);
        CheckOutput(settings.Output, problems);
        CheckRange(problems, "Sheets.BarsPerLine", "Bars per line", settings.Sheets.BarsPerLine, 0, SheetRules.MostBarsPerLine);
        return problems;
    }

    private static void CheckFolders(WizardSettings settings, List<SettingsProblem> problems)
    {
        string input = settings.Input.InputFolder;
        string output = settings.Output.OutputFolder;
        if (string.IsNullOrWhiteSpace(input) || !Directory.Exists(input))
        {
            problems.Add(new("Input.InputFolder", "Choose your songs folder (step 1 on the Start tab); it must exist."));
        }

        if (string.IsNullOrWhiteSpace(output))
        {
            problems.Add(new("Output.OutputFolder", "Choose where to save the new files (step 3 on the Start tab)."));
            return;
        }

        // The output folder is never read as input, so an input folder inside it would find no songs.
        if (SourceScanner.IsSameOrInside(input, output))
        {
            problems.Add(new("Output.OutputFolder", "The save folder must be different from the songs folder and must not contain it."));
        }

        if (settings.Input.FileTypes.Count == 0)
        {
            problems.Add(new("Input.FileTypes", "Choose at least one file type."));
        }
    }

    private static void CheckSplit(SplitSettings split, List<SettingsProblem> problems)
    {
        CheckRange(problems, "Split.BarsPerPart", "Bars per part", split.BarsPerPart, 1, 999);
        CheckRange(problems, "Split.BeatsPerPart", "Beats per part", split.BeatsPerPart, 1, 64);
        CheckRange(problems, "Split.NumberOfParts", "Number of parts", split.NumberOfParts, 1, 999);
        CheckRange(problems, "Split.EmptyBarsInRow", "Empty bars", split.EmptyBarsInRow, 1, 999);
        CheckRange(problems, "Split.MinimumBarsPerPart", "Shortest part", split.MinimumBarsPerPart, 1, 999);
        CheckRange(problems, "Split.MaximumBarsPerPart", "Longest part", split.MaximumBarsPerPart, 1, 999);
        CheckRange(problems, "Split.SnapWithinBars", "Snap range", split.SnapWithinBars, 0, 64);
        if (split.MinimumBarsPerPart > split.MaximumBarsPerPart)
        {
            problems.Add(new("Split.MaximumBarsPerPart", "Longest part must be at least the shortest part."));
        }

        if (split.Method == SplitMethod.ByRepeats && !SettingRules.AllowsByRepeats(split.WriteOutRepeats))
        {
            problems.Add(new("Split.Method", "\"By repeats\" cannot be used while \"Write out repeats\" is on."));
        }
    }

    private static void CheckMatch(MatchSettings match, List<SettingsProblem> problems)
    {
        CheckRange(problems, "Match.SimilarityPercent", "Similarity", match.SimilarityPercent,
            SettingRules.LowestSimilarityPercent, SettingRules.HighestSimilarityPercent);
        CheckRange(problems, "Match.MinimumPatternBars", "Shortest Pattern", match.MinimumPatternBars, 1, 64);
        CheckRange(problems, "Match.MaximumPatternBars", "Longest Pattern", match.MaximumPatternBars, 1, 64);
        if (match.MinimumPatternBars > match.MaximumPatternBars)
        {
            problems.Add(new("Match.MaximumPatternBars", "Longest Pattern must be at least the shortest Pattern."));
        }
    }

    private static void CheckDuplicates(DuplicateSettings duplicates, List<SettingsProblem> problems)
    {
        CheckRange(problems, "Duplicates.CopiesToKeep", "Copies to keep", duplicates.CopiesToKeep, 1, 99);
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
                problems.Add(new(SettingsProblem.OperationField(index), $"Track operation {index + 1}: {message}"));
            }
        }
    }

    private const int MostSemitones = 24;
    private const int FastestTempo = 999;

    private static void CheckPitch(PitchSettings pitch, List<SettingsProblem> problems)
    {
        if (pitch.Mode == TransposeMode.BySemitones && (pitch.Semitones == 0 || Math.Abs(pitch.Semitones) > MostSemitones))
        {
            problems.Add(new("Pitch.Semitones", $"Semitones must be from -{MostSemitones} to {MostSemitones}, and not 0."));
        }

        if (pitch.Mode == TransposeMode.ToKey && !KeyNames.TryParse(pitch.TargetKey, out _))
        {
            problems.Add(new("Pitch.TargetKey", "Choose the key to move to, like C/Am or G/Em."));
        }

        if (pitch.Retune == RetuneTarget.Off)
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

        CheckRange(problems, "Library.MinimumTempo", "Lowest tempo", library.MinimumTempo, 0, FastestTempo);
        CheckRange(problems, "Library.MaximumTempo", "Highest tempo", library.MaximumTempo, 0, FastestTempo);
        if (library.MinimumTempo > 0 && library.MaximumTempo > 0 && library.MinimumTempo > library.MaximumTempo)
        {
            problems.Add(new("Library.MaximumTempo", "Highest tempo must be at least the lowest tempo."));
        }

        CheckRange(problems, "Library.MinimumLevel", "Lowest level", library.MinimumLevel, SongLevels.Lowest, SongLevels.Highest);
        CheckRange(problems, "Library.MaximumLevel", "Highest level", library.MaximumLevel, SongLevels.Lowest, SongLevels.Highest);
        if (library.MinimumLevel > library.MaximumLevel)
        {
            problems.Add(new("Library.MaximumLevel", "Highest level must be at least the lowest level."));
        }
    }

    private static void CheckOutput(OutputSettings output, List<SettingsProblem> problems)
    {
        if (string.IsNullOrWhiteSpace(output.FileNameTemplate))
        {
            problems.Add(new("Output.FileNameTemplate", "Enter a file name template."));
        }
    }

    private static void CheckRule(List<SettingsProblem> problems, string field, string rule)
    {
        if (!TrackRule.TryParse(rule, out _, out string error))
        {
            problems.Add(new(field, error));
        }
    }

    private static void CheckRange(List<SettingsProblem> problems, string field, string label, int value, int minimum, int maximum)
    {
        if (value < minimum || value > maximum)
        {
            problems.Add(new(field, $"{label} must be between {minimum} and {maximum}."));
        }
    }
}
