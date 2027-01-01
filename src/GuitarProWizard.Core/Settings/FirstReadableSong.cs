using AlphaTab.Model;
using GuitarProWizard.Core.Library;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// The song whose tracks the Tracks page offers to tick: the first one of the folder that can be read. The ticks count by
/// name for every song, so any readable one serves.
/// </summary>
public static class FirstReadableSong
{
    public const int MostFilesTried = 10;

    /// <summary>The place of the first readable song in the files, with the song; (-1, null) when none can be read.</summary>
    /// <param name="open">Opens a song file; null = the way a run does.</param>
    public static (int Place, Score? Song) Find(IReadOnlyList<string> files, CancellationToken cancel, Func<string, Score>? open = null)
    {
        for (int place = 0; place < files.Count; place++)
        {
            cancel.ThrowIfCancellationRequested();
            if (TryOpen(files[place], open ?? FoundValuesReader.OpenSong) is { } song)
            {
                return (place, song);
            }
        }

        return (-1, null);
    }

    /// <summary>The line over the ticks; it says when files before the song were left out.</summary>
    public static string Title(IReadOnlyList<string> files, int place)
    {
        string title = $"Tracks of {Path.GetFileName(files[place])}";
        return place switch
        {
            0 => title,
            1 => $"{title} ({Path.GetFileName(files[0])} could not be read)",
            _ => $"{title} ({place} files before it could not be read)",
        };
    }

    /// <summary>The sentence when none of the files tried can be read.</summary>
    public static string NoneText(string firstFile) =>
        $"{Path.GetFileName(firstFile)} could not be read, so its tracks are not shown. Type a rule instead.";

    private static Score? TryOpen(string file, Func<string, Score> open)
    {
        try
        {
            return open(file);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // The library's own errors are of many kinds; the run says why a song cannot be read.
            return null;
        }
    }
}
