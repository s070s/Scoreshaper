using System.Text;
using System.Text.Json;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings each tool had when it was last used (the tool dialog opens with them), kept as tool-settings.json next to settings.json. It is a
/// file of its own so that settings.json and every older version reading it stay as they are. A file that cannot be read or written only means
/// the dialogs open with their defaults.
/// </summary>
public sealed class ToolSettingsStore
{
    private const string FileName = "tool-settings.json";

    private readonly string folder;
    private readonly Dictionary<string, Dictionary<string, string>> saved;

    public ToolSettingsStore(string? folder = null)
    {
        this.folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);
        saved = Read();
    }

    /// <summary>The tool's saved settings where they still suit its fields; the defaults for a tool never used, or a field that is new.</summary>
    public ToolValues Load(EditorTool tool) => ToolValues.Merge(tool.Fields, WithoutForgotten(tool, saved.GetValueOrDefault(tool.Id)));

    /// <summary>Remembers the settings of a tool (also in the file, for the next start); a choice with fixed keys is kept as its key.</summary>
    public void Save(EditorTool tool, ToolValues values)
    {
        saved[tool.Id] = WithoutForgotten(tool, values.SavedTexts(tool.Fields))!;
        Write();
    }

    /// <summary>The saved texts without the fields the tool does not remember (also those an older version saved).</summary>
    private static Dictionary<string, string>? WithoutForgotten(EditorTool tool, Dictionary<string, string>? texts) =>
        texts?.Where(entry => !tool.ForgottenKeys.Contains(entry.Key)).ToDictionary(entry => entry.Key, entry => entry.Value);

    /// <summary>Remembers these texts as they are, for a tool id.</summary>
    public void Save(string toolId, ToolValues values)
    {
        saved[toolId] = new Dictionary<string, string>(values.Texts);
        Write();
    }

    private Dictionary<string, Dictionary<string, string>> Read()
    {
        try
        {
            string path = Path.Combine(folder, FileName);
            return File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(path)) ?? []
                : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private void Write()
    {
        try
        {
            Directory.CreateDirectory(folder);
            SafeFile.WriteAllText(Path.Combine(folder, FileName), JsonSerializer.Serialize(saved), new UTF8Encoding(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The settings are still kept for this run; the next start opens the dialogs with their defaults.
            return;
        }
    }
}
