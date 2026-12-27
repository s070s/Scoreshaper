using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Settings;

/// <summary>One line with the main choices of saved settings, like "Every 8 bars, PDF sheets, Drop D", so saved presets can be told apart.</summary>
public static class PresetSummary
{
    private const string NothingSpecial = "Your saved settings.";

    public static string Of(WizardSettings settings)
    {
        var choices = new List<string> { SplitText(settings.Split) };
        if (settings.Duplicates.Mode != DuplicateRemovalMode.Off)
        {
            choices.Add("repeated music left out");
        }

        if (settings.Tracks.Operations.Count > 0)
        {
            choices.Add(settings.Tracks.Operations.Count == 1 ? "1 track change" : $"{settings.Tracks.Operations.Count} track changes");
        }

        AddTrackChoices(settings.Tracks, choices);
        if (settings.Sheets.MakeSheets)
        {
            choices.Add("PDF sheets");
        }

        AddPitchChoices(settings.Pitch, choices);
        var speeds = PracticeSpeeds.Read(settings.Practice.Speeds);
        if (speeds is not [PracticeSpeeds.FullSpeed])
        {
            choices.Add($"at {string.Join(", ", speeds)}%");
        }

        if (HasLibraryFilter(settings.Library))
        {
            choices.Add("only some songs");
        }

        if (settings.Output.Format != OutputFormat.GuitarProAndMidi)
        {
            choices.Add(FormatText(settings.Output.Format));
        }

        string line = string.Join(", ", choices);
        return line.Length == 0 ? NothingSpecial : char.ToUpperInvariant(line[0]) + line[1..];
    }

    private static string SplitText(SplitSettings split) => split.Method switch
    {
        SplitMethod.WholeSong => "whole songs",
        SplitMethod.EveryNBars => split.BarsPerPart == 1 ? "every bar" : $"every {split.BarsPerPart} bars",
        SplitMethod.BySections => "by sections",
        SplitMethod.ByRepeats => "between repeat signs",
        SplitMethod.EqualParts => split.NumberOfParts == 1 ? "1 part" : $"{split.NumberOfParts} equal parts",
        SplitMethod.ByEmptyBars => "cut at empty bars",
        SplitMethod.EveryNBeats => split.BeatsPerPart == 1 ? "every beat" : $"every {split.BeatsPerPart} beats",
        _ => "",
    };

    private static void AddTrackChoices(TrackSettings tracks, List<string> choices)
    {
        string kept = tracks.KeepTracks.Trim();
        if (kept.Length > 0 && !kept.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            choices.Add($"keeps {kept}");
        }

        if (tracks.OutputFiles == OutputFilesMode.OnePerTrack)
        {
            choices.Add("one file per track");
        }
        else if (tracks.OutputFiles == OutputFilesMode.OnePerFamily)
        {
            choices.Add("one file per family");
        }
    }

    /// <summary>Empty or 0 is no filter, and so is the whole range of levels.</summary>
    private static bool HasLibraryFilter(LibrarySettings library) =>
        !string.IsNullOrWhiteSpace(library.Tunings) || !string.IsNullOrWhiteSpace(library.Keys)
        || library.MinimumTempo > 0 || library.MaximumTempo > 0
        || library.MinimumLevel > SongLevels.Lowest || library.MaximumLevel is > 0 and < SongLevels.Highest;

    private static void AddPitchChoices(PitchSettings pitch, List<string> choices)
    {
        if (pitch.Mode == TransposeMode.BySemitones)
        {
            string unit = Math.Abs(pitch.Semitones) == 1 ? "semitone" : "semitones";
            choices.Add($"{pitch.Semitones:+#;-#} {unit}");
        }
        else if (pitch.Mode == TransposeMode.ToKey)
        {
            choices.Add($"moved to {KeyPick.Parse(pitch.TargetKey)?.Text ?? pitch.TargetKey}");
        }

        string retune = RetuneText(pitch);
        if (retune.Length > 0)
        {
            choices.Add(retune);
        }
    }

    private static string RetuneText(PitchSettings pitch) => pitch.Retune switch
    {
        RetuneTarget.Off => "",
        RetuneTarget.Standard => "standard tuning",
        RetuneTarget.EbStandard => "Eb standard",
        RetuneTarget.DStandard => "D standard",
        RetuneTarget.DropD => "Drop D",
        RetuneTarget.DropCSharp => "Drop C#",
        RetuneTarget.DropC => "Drop C",
        RetuneTarget.Custom => $"tuning {pitch.CustomTuning.Trim()}",
        RetuneTarget.SameFrets => "same frets",
        _ => "",
    };

    private static string FormatText(OutputFormat format) => format switch
    {
        OutputFormat.GuitarPro => "Guitar Pro files only",
        OutputFormat.Midi => "MIDI files only",
        OutputFormat.CatalogOnly => "catalogue only",
        OutputFormat.MusicXml => "MusicXML files only",
        OutputFormat.TextTab => "text tab files only",
        _ => "",
    };
}
