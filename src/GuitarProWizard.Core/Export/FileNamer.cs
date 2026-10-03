using System.Text.RegularExpressions;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Export;

/// <summary>Values for the file name template variables (spec section 9).</summary>
public sealed class FileNameValues
{
    public string Song { get; set; } = "";
    public string Title { get; set; } = "";
    public int Part { get; set; }
    public int Parts { get; set; }
    public string Section { get; set; } = "";
    public int Start { get; set; }
    public int End { get; set; }
    public string Track { get; set; } = "";
    public string Pattern { get; set; } = "";
}

public static partial class FileNamer
{
    private const string FallbackName = "Part";

    /// <summary>Long song names are used twice (folder and file), so they are shortened to keep paths short.</summary>
    public const int MaxSongNameLength = 60;

    // Windows normally allows 260 characters for a full path; this leaves room for the ".partial" temporary suffix.
    public const int MaxPathLength = 250;
    private const int MinimumFileNameLength = 12;
    private static readonly char[] TrailingCharacters = [' ', '.', '-', '_'];

    [GeneratedRegex(@"\{(\w+)(?::(0+))?\}")]
    private static partial Regex VariablePattern();

    // Two or more separators in a row (left behind by empty variables) collapse into one.
    [GeneratedRegex(@"(\s*[-_]\s*){2,}")]
    private static partial Regex RepeatedSeparators();

    [GeneratedRegex(@"^[\s\-_.]+|[\s\-_.]+$")]
    private static partial Regex EdgeSeparators();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex RepeatedSpaces();

    public static string Render(string template, FileNameValues values)
    {
        string name = VariablePattern().Replace(template, match => ValueFor(match, values));
        name = RepeatedSeparators().Replace(name, " - ");
        name = RepeatedSpaces().Replace(name, " ");
        name = EdgeSeparators().Replace(name, "");
        name = ReplaceInvalidCharacters(name);
        return name.Length == 0 ? $"{FallbackName} {values.Part}" : name;
    }

    /// <summary>Cuts the name to at most maxLength characters, without a dangling space, dot or dash at the end.</summary>
    public static string Shorten(string name, int maxLength)
    {
        if (name.Length <= maxLength)
        {
            return name;
        }

        return name[..maxLength].TrimEnd(TrailingCharacters);
    }

    /// <summary>
    /// Shortens the file name (not the folder) so folder + name + extension stays within MaxPathLength. A folder that
    /// is already too deep is left as it is; Windows then reports a clear error for that part.
    /// </summary>
    public static string FitFileName(string folder, string fileName, string extension)
    {
        int room = MaxPathLength - Path.GetFullPath(folder).Length - 1 - extension.Length;
        if (fileName.Length <= room || room < MinimumFileNameLength)
        {
            return fileName;
        }

        return Shorten(fileName, room);
    }

    public static string ReplaceInvalidCharacters(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var characters = name.Select(character => invalid.Contains(character) ? '_' : character).ToArray();
        return new string(characters).Trim();
    }

    private static string ValueFor(Match match, FileNameValues values)
    {
        string variable = match.Groups[1].Value.ToLowerInvariant();
        string padding = match.Groups[2].Value;
        return variable switch
        {
            "song" => values.Song,
            "title" => values.Title,
            "part" => Pad(values.Part, padding),
            "parts" => Pad(values.Parts, padding),
            "section" => values.Section,
            "start" => Pad(values.Start, padding),
            "end" => Pad(values.End, padding),
            "track" => values.Track,
            "pattern" => values.Pattern,
            _ => match.Value,
        };
    }

    private static string Pad(int number, string padding) =>
        number.ToString().PadLeft(padding.Length, '0');

    /// <summary>
    /// Final path for a new output, or null when it must be skipped. Paths already used in this run always get a
    /// number, so one run never overwrites its own outputs.
    /// </summary>
    public static string? ResolveConflict(string path, ExistingFileMode mode, ISet<string> usedInThisRun)
    {
        lock (usedInThisRun)
        {
            bool usedBefore = usedInThisRun.Contains(path);
            if (!usedBefore && File.Exists(path) && mode == ExistingFileMode.Skip)
            {
                return null;
            }

            bool needsNumber = usedBefore || (File.Exists(path) && mode == ExistingFileMode.AddNumber);
            string finalPath = needsNumber ? NextFreePath(path, usedInThisRun) : path;
            usedInThisRun.Add(finalPath);
            return finalPath;
        }
    }

    private static string NextFreePath(string path, ISet<string> usedInThisRun)
    {
        string folder = Path.GetDirectoryName(path) ?? "";
        string name = Path.GetFileNameWithoutExtension(path);
        string extension = Path.GetExtension(path);
        for (int number = 2; ; number++)
        {
            string candidate = Path.Combine(folder, $"{name} ({number}){extension}");
            if (!File.Exists(candidate) && !usedInThisRun.Contains(candidate))
            {
                return candidate;
            }
        }
    }
}
