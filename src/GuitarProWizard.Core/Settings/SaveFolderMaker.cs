namespace GuitarProWizard.Core.Settings;

/// <summary>Makes the save folder before Process starts, so a place that cannot be written to stops the run with one plain sentence.</summary>
public static class SaveFolderMaker
{
    public const string CannotMakeText = "The save folder cannot be made there; choose another with Change… in step 3.";

    public const string CannotWriteText = "Windows does not let ScoreShaper write in this save folder; choose another with Change… in step 3.";

    /// <summary>"" when the folder exists or was made and a file can be written in it; otherwise the sentence to show.</summary>
    /// <param name="writeProbe">Writes and removes one file in the folder. Null = the disk (tests pass their own).</param>
    public static string TryCreate(string saveFolder, Action<string>? writeProbe = null)
    {
        try
        {
            Directory.CreateDirectory(saveFolder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return CannotMakeText;
        }

        // A folder that is there may still refuse every file, so one is written before all songs are worked through.
        try
        {
            (writeProbe ?? WriteAndRemoveAFile)(saveFolder);
            return "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return CannotWriteText;
        }
    }

    private static void WriteAndRemoveAFile(string folder)
    {
        string name = $"ScoreShaper-write-test-{Guid.NewGuid():N}.tmp";
        using var file = File.Create(Path.Combine(folder, name), 1, FileOptions.DeleteOnClose);
    }
}
