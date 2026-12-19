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

        if (settings.Sheets.MakeSheets)
        {
            choices.Add("PDF sheets");
        }

        AddPitchChoices(settings.Pitch, choices);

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
        SplitMethod.ByRepeats => "by repeats",
        SplitMethod.EqualParts => split.NumberOfParts == 1 ? "1 part" : $"{split.NumberOfParts} equal parts",
        SplitMethod.ByEmptyBars => "cut at empty bars",
        SplitMethod.EveryNBeats => split.BeatsPerPart == 1 ? "every beat" : $"every {split.BeatsPerPart} beats",
        _ => "",
    };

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
        RetuneTarget.Custom => "your own tuning",
        RetuneTarget.SameFrets => "same frets",
        _ => "",
    };

    private static string FormatText(OutputFormat format) => format switch
    {
        OutputFormat.GuitarPro => "Guitar Pro files only",
        OutputFormat.Midi => "MIDI files only",
        OutputFormat.CatalogOnly => "catalog only",
        OutputFormat.MusicXml => "MusicXML files only",
        OutputFormat.TextTab => "text tab files only",
        _ => "",
    };
}
