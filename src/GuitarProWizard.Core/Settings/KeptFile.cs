using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// The one rule of the small list files beside settings.json (tunings, patterns, kits, the lists kept per song and so on). ScoreShaper can run
/// twice, so every change reads the file again and changes only its own item. A file that is there but cannot be read is never written over, and
/// a damaged or newer one is kept as a copy before it is replaced.
/// </summary>
/// <param name="folder">The folder of the file (null = next to settings.json).</param>
/// <param name="parse">The list in the file's text; null (or a JsonException) when the text is not a list of this version.</param>
/// <param name="format">The list as the file's text.</param>
/// <param name="empty">A new list with nothing in it.</param>
internal sealed class KeptFile<TList>(string? folder, string fileName, Func<string, TList?> parse, Func<TList, string> format, Func<TList> empty)
    where TList : class
{
    private const int FileVersion = 1;

    private readonly string path = Path.Combine(
        folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name), fileName);

    private enum State
    {
        Good,
        Missing,
        Damaged,
        Unreadable,
    }

    /// <summary>The list as it is in the file now; empty when there is none that can be read.</summary>
    public TList Read() => ReadFile().List;

    /// <summary>
    /// Reads the file, lets <paramref name="change"/> change the list and writes it back. "" from the change means write; a sentence refuses it;
    /// null means there is nothing to write. <paramref name="keep"/> gets the list as the file now has it. "" or the sentence that says why the
    /// file was not changed.
    /// </summary>
    public string Change(Func<TList, string?> change, Action<TList>? keep = null)
    {
        var (list, state, text) = ReadFile();
        if (state == State.Unreadable)
        {
            return $"Nothing was changed: \"{path}\" cannot be read (another program may have it open).";
        }

        string? answer = change(list);
        if (answer is { Length: > 0 })
        {
            return answer;
        }

        string problem = answer is null ? "" : Write(list, state, text);
        if (problem.Length == 0)
        {
            keep?.Invoke(list);
        }

        return problem;
    }

    private (TList List, State State, string Text) ReadFile()
    {
        string text = "";
        try
        {
            if (!File.Exists(path))
            {
                return (empty(), State.Missing, text);
            }

            text = File.ReadAllText(path);
            return parse(text) is { } list ? (list, State.Good, text) : (empty(), State.Damaged, text);
        }
        catch (JsonException)
        {
            return (empty(), State.Damaged, text);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (empty(), State.Unreadable, text);
        }
    }

    private string Write(TList list, State state, string oldText)
    {
        if (state == State.Damaged && !SettingsStore.KeepCopy(path, IsFromNewerVersion(oldText) ? SettingsStore.NewerVersionCopyLabel : SettingsStore.DamagedCopyLabel))
        {
            return $"Nothing was changed: no copy of the damaged file \"{path}\" could be kept.";
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            SafeFile.WriteAllText(path, format(list), new UTF8Encoding(false));
            return "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return $"Nothing was changed: \"{path}\" cannot be written (it may be read-only or open in another program).";
        }
    }

    private static bool IsFromNewerVersion(string text)
    {
        try
        {
            return JsonNode.Parse(text) is JsonObject root && root["version"] is JsonValue value && value.TryGetValue(out int version) && version > FileVersion;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
