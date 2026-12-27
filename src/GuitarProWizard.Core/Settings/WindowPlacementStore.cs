using System.Text;
using System.Text.Json;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// Saves where a window was: the main window as window.json next to settings.json, a dialog in a file of its own name. These are files of their own so that
/// presets and settings.json (and every older version reading them) stay as they are.
/// </summary>
public sealed class WindowPlacementStore
{
    private const string DefaultFileName = "window.json";

    private readonly string folder;
    private readonly string fileName;

    /// <summary>The main window keeps window.json; a dialog that remembers its place passes a file name of its own.</summary>
    public WindowPlacementStore(string? folder = null, string fileName = DefaultFileName)
    {
        this.fileName = fileName;
        this.folder = folder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);
    }

    /// <summary>The saved place, or null when there is none or the file cannot be read (the window then opens in the centre).</summary>
    public WindowPlacement? Load()
    {
        try
        {
            string path = Path.Combine(folder, fileName);
            return File.Exists(path) ? JsonSerializer.Deserialize<WindowPlacement>(File.ReadAllText(path)) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Remembering the window is a convenience: a folder that cannot be written must not stop the app from closing.</summary>
    public void Save(WindowPlacement placement)
    {
        try
        {
            Directory.CreateDirectory(folder);
            SafeFile.WriteAllText(Path.Combine(folder, fileName), JsonSerializer.Serialize(placement), new UTF8Encoding(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The window opens in the centre next time.
            return;
        }
    }
}
