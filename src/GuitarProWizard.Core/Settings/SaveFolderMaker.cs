namespace GuitarProWizard.Core.Settings;

/// <summary>Makes the save folder before Process starts, so a place that cannot be written to stops the run with one plain sentence.</summary>
public static class SaveFolderMaker
{
    public const string CannotMakeText = "The save folder cannot be made there; choose another with Change… in step 3.";

    /// <summary>"" when the folder exists or was made; otherwise the sentence to show.</summary>
    public static string TryCreate(string saveFolder)
    {
        try
        {
            Directory.CreateDirectory(saveFolder);
            return "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return CannotMakeText;
        }
    }
}
