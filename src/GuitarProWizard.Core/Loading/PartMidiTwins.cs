using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A run writes each part as a Guitar Pro and a MIDI file. When the songs folder is a results folder or lies in one, the MIDI file that a report
/// names together with the Guitar Pro file beside it is the same part again, and the poorer one.
/// </summary>
public sealed class PartMidiTwins
{
    private readonly HashSet<string> namedFiles = new(StringComparer.OrdinalIgnoreCase);
    private bool isGuitarProRead;

    /// <summary>True when the songs folder is a results folder or lies in one.</summary>
    public bool IsInResults { get; private set; }

    public static PartMidiTwins Of(InputSettings input, CancellationToken cancel = default)
    {
        var twins = new PartMidiTwins { isGuitarProRead = input.FileTypes.Contains(InputFileTypes.GuitarPro7, StringComparer.OrdinalIgnoreCase) };
        string? folder = input.InputFolder.Length == 0 ? null : Path.GetFullPath(input.InputFolder);
        for (; folder != null; folder = Path.GetDirectoryName(folder))
        {
            if (EarlierResults.HoldsReports(folder))
            {
                twins.Read(folder, cancel);
            }
        }

        return twins;
    }

    private void Read(string resultsFolder, CancellationToken cancel)
    {
        IsInResults = true;
        try
        {
            namedFiles.UnionWith(SavedResults.Read(resultsFolder, cancel).NamedFiles);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Reports that cannot be read name nothing, so every MIDI file is read as before.
        }
    }

    /// <summary>True for a MIDI file that is left out because its Guitar Pro twin is read.</summary>
    public bool Holds(string file)
    {
        if (!isGuitarProRead || !file.EndsWith(InputFileTypes.Midi, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string fullPath = Path.GetFullPath(file);
        string twin = Path.ChangeExtension(fullPath, InputFileTypes.GuitarPro7);
        return namedFiles.Contains(fullPath) && namedFiles.Contains(twin) && File.Exists(twin);
    }
}
