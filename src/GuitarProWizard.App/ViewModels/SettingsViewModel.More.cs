using System.IO;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Patterns, duplicates, tracks, keep in output, output and run settings.</summary>
public sealed partial class SettingsViewModel
{
    // ----- Patterns (matching) -----

    public CompareMode Compare
    {
        get => settings.Match.Compare;
        set => SetProperty(settings.Match.Compare, value, settings.Match, (match, newValue) => match.Compare = newValue);
    }

    public bool TransposedCopiesMatch
    {
        get => settings.Match.TransposedCopiesMatch;
        set
        {
            if (SetProperty(settings.Match.TransposedCopiesMatch, value, settings.Match, (match, newValue) => match.TransposedCopiesMatch = newValue))
            {
                OnPropertyChanged(nameof(UsesOctaveMatch));
            }
        }
    }

    public bool UsesOctaveMatch => SettingRules.OctaveMatchReason(TransposedCopiesMatch).Length == 0;

    public bool OctaveCopiesMatch
    {
        get => settings.Match.OctaveCopiesMatch;
        set => SetProperty(settings.Match.OctaveCopiesMatch, value, settings.Match, (match, newValue) => match.OctaveCopiesMatch = newValue);
    }

    /// <summary>The slider's ends; a slider needs decimal numbers, so the core's whole-number limits are given here.</summary>
    public double LowestSimilarityPercent => SettingRules.LowestSimilarityPercent;
    public double HighestSimilarityPercent => SettingRules.HighestSimilarityPercent;

    public int SimilarityPercent
    {
        get => settings.Match.SimilarityPercent;
        set => SetProperty(settings.Match.SimilarityPercent, value, settings.Match, (match, newValue) => match.SimilarityPercent = newValue);
    }

    public bool MatchAcrossTracks
    {
        get => settings.Match.MatchAcrossTracks;
        set => SetProperty(settings.Match.MatchAcrossTracks, value, settings.Match, (match, newValue) => match.MatchAcrossTracks = newValue);
    }

    public int MinimumPatternBars
    {
        get => settings.Match.MinimumPatternBars;
        set => SetProperty(settings.Match.MinimumPatternBars, value, settings.Match, (match, newValue) => match.MinimumPatternBars = newValue);
    }

    public int MaximumPatternBars
    {
        get => settings.Match.MaximumPatternBars;
        set => SetProperty(settings.Match.MaximumPatternBars, value, settings.Match, (match, newValue) => match.MaximumPatternBars = newValue);
    }

    // ----- Duplicates -----

    public DuplicateRemovalMode DuplicateMode
    {
        get => settings.Duplicates.Mode;
        set
        {
            if (SetProperty(settings.Duplicates.Mode, value, settings.Duplicates, (duplicates, newValue) => duplicates.Mode = newValue))
            {
                OnPropertyChanged(nameof(RemovesDuplicates));
                OnPropertyChanged(nameof(UsesRepeatRows));
                OnPropertyChanged(nameof(WholeSongLeavesOutRepeats));
                OnPropertyChanged(nameof(ShowsAfterCutting));
            }
        }
    }

    /// <summary>True while the saved Remove value is the older "After split": the list then shows it as a fifth choice, so nothing changes by itself.</summary>
    public bool ShowsAfterCutting => DuplicateMode == DuplicateRemovalMode.AfterSplitting;

    public bool RemovesDuplicates => DuplicateMode != DuplicateRemovalMode.Off;

    /// <summary>Repeats to keep and Which repeats are used by Remove and by Also across songs (it keeps the same copies of a part).</summary>
    public bool UsesRepeatRows => DuplicateRules.RepeatRowsAreUsed(DuplicateMode, AcrossSongs);

    public int CopiesToKeep
    {
        get => settings.Duplicates.CopiesToKeep;
        set => SetProperty(settings.Duplicates.CopiesToKeep, value, settings.Duplicates, (duplicates, newValue) => duplicates.CopiesToKeep = newValue);
    }

    public KeepWhichCopies KeepCopies
    {
        get => settings.Duplicates.Keep;
        set => SetProperty(settings.Duplicates.Keep, value, settings.Duplicates, (duplicates, newValue) => duplicates.Keep = newValue);
    }

    public bool AcrossSongs
    {
        get => settings.Duplicates.AcrossSongs;
        set
        {
            if (SetProperty(settings.Duplicates.AcrossSongs, value, settings.Duplicates, (duplicates, newValue) => duplicates.AcrossSongs = newValue))
            {
                OnPropertyChanged(nameof(UsesRepeatRows));
            }
        }
    }

    // ----- Tracks -----

    public string KeepTracks
    {
        get => settings.Tracks.KeepTracks;
        set => SetProperty(settings.Tracks.KeepTracks, value, settings.Tracks, (tracks, newValue) => tracks.KeepTracks = newValue);
    }

    public AnalysisTracksMode AnalysisMode
    {
        get => settings.Tracks.AnalysisMode;
        set
        {
            if (SetProperty(settings.Tracks.AnalysisMode, value, settings.Tracks, (tracks, newValue) => tracks.AnalysisMode = newValue))
            {
                OnPropertyChanged(nameof(UsesAnalysisRule));
            }
        }
    }

    public bool UsesAnalysisRule => AnalysisMode == AnalysisTracksMode.TrackRule;

    public string AnalysisRule
    {
        get => settings.Tracks.AnalysisRule;
        set => SetProperty(settings.Tracks.AnalysisRule, value, settings.Tracks, (tracks, newValue) => tracks.AnalysisRule = newValue);
    }

    public OutputFilesMode OutputFiles
    {
        get => settings.Tracks.OutputFiles;
        set
        {
            if (SetProperty(settings.Tracks.OutputFiles, value, settings.Tracks, (tracks, newValue) => tracks.OutputFiles = newValue))
            {
                OnPropertyChanged(nameof(UsesFilePerTrack));
                OnPropertyChanged(nameof(UsesFolderPerTrack));
                OnPropertyChanged(nameof(FolderPerTrack));
                OnPropertyChanged(nameof(FileNameExample));
            }
        }
    }

    /// <summary>"Folder per track" only matters with one file per track or family.</summary>
    public bool UsesFilePerTrack => OutputFiles != OutputFilesMode.AllTogether;

    /// <summary>"Folder per track" needs one file per track or family, and song files to put in folders.</summary>
    public bool UsesFolderPerTrack => UsesFilePerTrack && WritesSongFiles;

    // ----- Notation -----

    public bool UsesLyrics => Uses(KeepSwitch.Lyrics);

    public bool UsesChordNames => Uses(KeepSwitch.ChordNames);

    public bool UsesSectionMarkers => Uses(KeepSwitch.SectionMarkers);

    public bool UsesDynamics => Uses(KeepSwitch.Dynamics);

    public bool UsesPlayingTechniques => Uses(KeepSwitch.PlayingTechniques);

    public bool UsesTexts => Uses(KeepSwitch.Texts);

    private bool Uses(KeepSwitch keepSwitch) => SettingRules.NotationReason(keepSwitch, Format, MakeSheets).Length == 0;

    private void OnNotationRulesChanged()
    {
        OnPropertyChanged(nameof(UsesLyrics));
        OnPropertyChanged(nameof(UsesChordNames));
        OnPropertyChanged(nameof(UsesSectionMarkers));
        OnPropertyChanged(nameof(UsesDynamics));
        OnPropertyChanged(nameof(UsesPlayingTechniques));
        OnPropertyChanged(nameof(UsesTexts));
    }

    public bool KeepLyrics
    {
        get => settings.Keep.Lyrics;
        set => SetProperty(settings.Keep.Lyrics, value, settings.Keep, (keep, newValue) => keep.Lyrics = newValue);
    }

    public bool KeepChordNames
    {
        get => settings.Keep.ChordNames;
        set => SetProperty(settings.Keep.ChordNames, value, settings.Keep, (keep, newValue) => keep.ChordNames = newValue);
    }

    public bool KeepSectionMarkers
    {
        get => settings.Keep.SectionMarkers;
        set => SetProperty(settings.Keep.SectionMarkers, value, settings.Keep, (keep, newValue) => keep.SectionMarkers = newValue);
    }

    public bool KeepDynamics
    {
        get => settings.Keep.Dynamics;
        set => SetProperty(settings.Keep.Dynamics, value, settings.Keep, (keep, newValue) => keep.Dynamics = newValue);
    }

    public bool KeepPlayingTechniques
    {
        get => settings.Keep.PlayingTechniques;
        set => SetProperty(settings.Keep.PlayingTechniques, value, settings.Keep, (keep, newValue) => keep.PlayingTechniques = newValue);
    }

    public bool KeepTexts
    {
        get => settings.Keep.Texts;
        set => SetProperty(settings.Keep.Texts, value, settings.Keep, (keep, newValue) => keep.Texts = newValue);
    }

    // ----- Output -----

    public string OutputFolder
    {
        get => settings.Output.OutputFolder;
        set => SetProperty(settings.Output.OutputFolder, value, settings.Output, (output, newValue) => output.OutputFolder = newValue);
    }

    /// <summary>The Editor's backup copies are written every this many minutes (the Demo has none).</summary>
    public int BackupMinutes
    {
        get => settings.Output.BackupMinutes;
        set => SetProperty(settings.Output.BackupMinutes, value, settings.Output, (output, newValue) => output.BackupMinutes = newValue);
    }

    public bool KeepsBackups => !ProductInfo.IsDemo;

    public OutputFormat Format
    {
        get => settings.Output.Format;
        set
        {
            if (SetProperty(settings.Output.Format, value, settings.Output, (output, newValue) => output.Format = newValue))
            {
                OnPropertyChanged(nameof(UsesSheets));
                OnPropertyChanged(nameof(UsesFitTwoBars));
                OnPropertyChanged(nameof(WritesSongFiles));
                OnPropertyChanged(nameof(UsesFolderPerTrack));
                OnPropertyChanged(nameof(WritesCatalog));
                OnPropertyChanged(nameof(CanChooseCatalogue));
                OnNotationRulesChanged();
            }
        }
    }

    /// <summary>Catalog only writes no song files, so the settings of those files (folders, names, sheets) have no effect.</summary>
    public bool WritesSongFiles => SettingRules.WritesSongFiles(Format);

    public bool FolderPerSong
    {
        get => settings.Output.FolderPerSong;
        set => SetProperty(settings.Output.FolderPerSong, value, settings.Output, (output, newValue) => output.FolderPerSong = newValue);
    }

    public bool FolderPerInstrument
    {
        get => settings.Output.FolderPerInstrument;
        set
        {
            if (SetProperty(settings.Output.FolderPerInstrument, value, settings.Output, (output, newValue) => output.FolderPerInstrument = newValue))
            {
                OnPropertyChanged(nameof(FileNameExample));
            }
        }
    }

    public bool FolderPerTrack
    {
        // Shown unticked while not used, so the screen never shows a choice that has no effect.
        get => settings.Output.FolderPerTrack && UsesFilePerTrack;
        set
        {
            if (SetProperty(settings.Output.FolderPerTrack, value, settings.Output, (output, newValue) => output.FolderPerTrack = newValue))
            {
                OnPropertyChanged(nameof(FileNameExample));
            }
        }
    }

    public string FileNameTemplate
    {
        get => settings.Output.FileNameTemplate;
        set
        {
            if (SetProperty(settings.Output.FileNameTemplate, value, settings.Output, (output, newValue) => output.FileNameTemplate = newValue))
            {
                OnPropertyChanged(nameof(FileNameExample));
            }
        }
    }

    private const string ExampleSongName = "Demo Song";
    private const int MostFilesLookedAtForExample = 500;

    // The first song is looked up again only when the songs folder or the file types change.
    private string exampleSongKey = "";
    private string exampleSongName = ExampleSongName;

    /// <summary>
    /// "Example: Song - 01 - Intro" for the first song in the songs folder ("Demo Song" while there is none); "" while the
    /// template is empty or holds a name that is not a variable (the red line says what is wrong).
    /// </summary>
    public string FileNameExample
    {
        get
        {
            string template = settings.Output.FileNameTemplate;
            if (string.IsNullOrWhiteSpace(template) || FileNamer.UnknownNames(template).Count > 0)
            {
                return "";
            }

            return $"Example: {SettingRules.FileNameExample(settings, FirstSongName())}";
        }
    }

    private string FirstSongName()
    {
        string folder = FolderPaths.Clean(settings.Input.InputFolder);
        string key = $"{folder}|{settings.Input.IncludeSubfolders}|{string.Join(",", settings.Input.FileTypes)}";
        if (key == exampleSongKey)
        {
            return exampleSongName;
        }

        exampleSongKey = key;
        exampleSongName = ExampleSongName;
        _ = FindExampleSongAsync(key, folder, settings.Input.IncludeSubfolders, [.. settings.Input.FileTypes]);
        return exampleSongName;
    }

    /// <summary>Off the window's thread: a network drive that is away takes seconds to answer.</summary>
    private async Task FindExampleSongAsync(string key, string folder, bool includeSubfolders, List<string> fileTypes)
    {
        string? found = await Task.Run(() => FindFirstSongName(folder, includeSubfolders, fileTypes));
        if (found != null && key == exampleSongKey)
        {
            exampleSongName = found;
            OnPropertyChanged(nameof(FileNameExample));
        }
    }

    /// <summary>The name (without ending) of the first song file in the folder, cut like {song}; null when there is none.</summary>
    private static string? FindFirstSongName(string folder, bool includeSubfolders, List<string> fileTypes)
    {
        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            return null;
        }

        // Only the first files are looked at, so a huge folder (a whole drive) never makes the window wait.
        var options = new EnumerationOptions { RecurseSubdirectories = includeSubfolders, IgnoreInaccessible = true };
        var allowedTypes = new HashSet<string>(fileTypes, StringComparer.OrdinalIgnoreCase);
        try
        {
            string? firstSong = Directory.EnumerateFiles(folder, "*", options)
                .Take(MostFilesLookedAtForExample)
                .FirstOrDefault(path => SourceScanner.IsSongFile(Path.GetFileName(path), File.GetAttributes(path), allowedTypes));
            return firstSong == null ? null : FileNamer.ShortenKeepingEnd(Path.GetFileNameWithoutExtension(firstSong), FileNamer.MaxSongNameLength);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public ExistingFileMode IfFileExists
    {
        get => settings.Output.IfFileExists;
        set => SetProperty(settings.Output.IfFileExists, value, settings.Output, (output, newValue) => output.IfFileExists = newValue);
    }

    /// <summary>Empty bars between the parts that are dragged or copied as one MIDI file (0 = none).</summary>
    public int DragGapBars
    {
        get => settings.Output.DragGapBars;
        set => SetProperty(settings.Output.DragGapBars, value, settings.Output, (output, newValue) => output.DragGapBars = newValue);
    }

    // ----- New song (the Editor's start text for a new song; the Editor settings are kept when a preset is chosen) -----

    public string NewSongTranscriber
    {
        get => settings.Editor.NewSongTranscriber;
        set => SetProperty(settings.Editor.NewSongTranscriber, value, settings.Editor, (editor, newValue) => editor.NewSongTranscriber = newValue);
    }

    public string NewSongCopyright
    {
        get => settings.Editor.NewSongCopyright;
        set => SetProperty(settings.Editor.NewSongCopyright, value, settings.Editor, (editor, newValue) => editor.NewSongCopyright = newValue);
    }

    // ----- Reopen last song (the Editor's start; kept when a preset is chosen) -----

    public bool ReopenLastSong
    {
        get => settings.Editor.ReopenLastSong;
        set => SetProperty(settings.Editor.ReopenLastSong, value, settings.Editor, (editor, newValue) => editor.ReopenLastSong = newValue);
    }

    // ----- Velocity step (the Editor's Increase velocity and Decrease velocity; kept when a preset is chosen) -----

    public int VelocityStep
    {
        get => settings.Editor.VelocityStep;
        set => SetProperty(settings.Editor.VelocityStep, value, settings.Editor, (editor, newValue) => editor.VelocityStep = newValue);
    }

    // ----- Run -----

    public bool ParallelFiles
    {
        get => settings.Run.ParallelFiles;
        set => SetProperty(settings.Run.ParallelFiles, value, settings.Run, (run, newValue) => run.ParallelFiles = newValue);
    }

    public bool ShowAllSettings
    {
        get => settings.Run.ShowAllSettings;
        set => SetProperty(settings.Run.ShowAllSettings, value, settings.Run, (run, newValue) => run.ShowAllSettings = newValue);
    }

    public bool ValidateOutputs
    {
        get => settings.Run.ValidateOutputs;
        set => SetProperty(settings.Run.ValidateOutputs, value, settings.Run, (run, newValue) => run.ValidateOutputs = newValue);
    }

    // ----- Look (the position of the choice in its row of buttons is the value of the enum) -----

    public int ThemeIndex
    {
        get => (int)settings.Look.Theme;
        set => SetProperty((int)settings.Look.Theme, value, settings.Look, (look, newValue) => look.Theme = (LookTheme)newValue);
    }

    public int MainColourIndex
    {
        get => (int)settings.Look.MainColour;
        set => SetProperty((int)settings.Look.MainColour, value, settings.Look, (look, newValue) => look.MainColour = (LookColour)newValue);
    }

    public int MotionIndex
    {
        get => (int)settings.Look.Motion;
        set => SetProperty((int)settings.Look.Motion, value, settings.Look, (look, newValue) => look.Motion = (LookMotion)newValue);
    }

    /// <summary>
    /// True for a setting that belongs to the songs folder, the person or the PC: a preset never holds it, so changing it does not make the
    /// preset "Custom". A part of MainViewModel.IsKeptAcrossPresets; the lists for carrying over and for results out of date are in PersonalSettings.
    /// </summary>
    public static bool IsPersonalProperty(string? propertyName) =>
        propertyName is nameof(IncludeSubfolders) or nameof(IncludeGuitarPro7) or nameof(IncludeGuitarPro6) or nameof(IncludeGuitarPro5)
            or nameof(IncludeGuitarPro4) or nameof(IncludeGuitarPro3) or nameof(IncludeMidi) or nameof(IncludeMusicXml)
            or nameof(IncludePlainXml) or nameof(IncludeAlphaTex)
            or nameof(BackupMinutes) or nameof(DragGapBars) or nameof(ParallelFiles) or nameof(ValidateOutputs)
            or nameof(NewSongTranscriber) or nameof(NewSongCopyright) or nameof(VelocityStep) or nameof(ReopenLastSong);

    /// <summary>True for a change of the look: it is the person's own, so it is not a change of the preset and not a change of the results.</summary>
    public static bool IsLookProperty(string? propertyName) =>
        propertyName is nameof(ThemeIndex) or nameof(MainColourIndex) or nameof(MotionIndex);
}
