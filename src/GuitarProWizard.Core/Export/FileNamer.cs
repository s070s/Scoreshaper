using System.Globalization;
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
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    /// <summary>The key after any pitch change, as "C-Am"; "" when unclear.</summary>
    public string Key { get; set; } = "";
    public string Tuning { get; set; } = "";
    public int Bpm { get; set; }
    public int Level { get; set; }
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
    private const string EmptyNameReplacement = "_";

    // Windows device names: a file or folder with one of these names (with any extension) cannot be created.
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    [GeneratedRegex(@"\{(\w+)(?::(0+))?\}")]
    private static partial Regex VariablePattern();

    // Two or more separators in a row (left behind by empty variables) collapse into one.
    [GeneratedRegex(@"(\s*[-_]\s*){2,}")]
    private static partial Regex RepeatedSeparators();

    [GeneratedRegex(@"^[\s\-_.]+|[\s\-_.]+$")]
    private static partial Regex EdgeSeparators();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex RepeatedSpaces();

    // Stands in for a filled value while the separators are tidied; this character never appears in names.
    private const char ValueMark = '\u0001';

    [GeneratedRegex(@"\u0001(\d+)\u0001")]
    private static partial Regex ValueMarkPattern();

    /// <summary>
    /// Fills the template. Separators left over by empty variables are tidied before the values go in, so the tidy-up
    /// never changes the song's or section's own name ("Metallica_-_One" stays as it is).
    /// </summary>
    public static string Render(string template, FileNameValues values)
    {
        var filledValues = new List<string>();
        string skeleton = VariablePattern().Replace(template, match =>
        {
            string value = ValueFor(match, values);
            if (value.Length == 0 || value == match.Value)
            {
                return value;
            }

            filledValues.Add(value);
            return $"{ValueMark}{filledValues.Count - 1}{ValueMark}";
        });
        skeleton = RepeatedSeparators().Replace(skeleton, " - ");
        skeleton = RepeatedSpaces().Replace(skeleton, " ");
        skeleton = EdgeSeparators().Replace(skeleton, "");
        string name = ValueMarkPattern().Replace(skeleton, match => filledValues[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)]);
        name = ReplaceInvalidCharacters(name);
        return name.Length == 0 ? $"{FallbackName} {values.Part}" : SafeName(name);
    }

    /// <summary>
    /// A name that is safe as one folder or file name: no invalid characters, no dots or spaces at the end (Windows
    /// drops them, so the path would no longer exist), never "." or "..", and never a device name such as NUL.
    /// </summary>
    public static string SafeName(string name)
    {
        string safe = ReplaceInvalidCharacters(name).TrimEnd(' ', '.');
        if (safe.Length == 0)
        {
            return EmptyNameReplacement;
        }

        string nameBeforeDot = safe.Split('.')[0].Trim();
        return ReservedNames.Contains(nameBeforeDot) ? EmptyNameReplacement + safe : safe;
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

    private static string ReplaceInvalidCharacters(string name)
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
            "artist" => values.Artist,
            "album" => values.Album,
            "key" => values.Key,
            "tuning" => values.Tuning,
            "bpm" => values.Bpm > 0 ? Pad(values.Bpm, padding) : "",
            "level" => values.Level > 0 ? Pad(values.Level, padding) : "",
            _ => match.Value,
        };
    }

    private static string Pad(int number, string padding) =>
        number.ToString(CultureInfo.InvariantCulture).PadLeft(padding.Length, '0');

    /// <summary>Final path for one new output, or null when it must be skipped (see ResolveConflicts).</summary>
    public static string? ResolveConflict(string path, ExistingFileMode mode, ISet<string> usedInThisRun) =>
        ResolveConflicts([path], mode, usedInThisRun)[0];

    /// <summary>
    /// Final paths for one part's outputs (its .gp and .mid), or null for one that must be skipped. Paths already used
    /// in this run always get a number, so one run never overwrites its own outputs; when a number is needed, all
    /// outputs of the part get the same number, so they keep matching names.
    /// </summary>
    /// <param name="ownedPaths">Files the same song made earlier (watch folder): they count as free and are written over.</param>
    public static List<string?> ResolveConflicts(
        IReadOnlyList<string> paths, ExistingFileMode mode, ISet<string> usedInThisRun, IReadOnlySet<string>? ownedPaths = null)
    {
        lock (usedInThisRun)
        {
            bool IsOtherSongsFile(string path) => File.Exists(path) && ownedPaths?.Contains(path) != true;
            bool usedBefore = paths.Any(usedInThisRun.Contains);
            bool exists = paths.Any(IsOtherSongsFile);
            bool needsNumber = usedBefore || (exists && mode == ExistingFileMode.AddNumber);
            var finalPaths = needsNumber
                ? NextFreePaths(paths, usedInThisRun, ownedPaths)
                : paths.Select(path => IsOtherSongsFile(path) && mode == ExistingFileMode.Skip ? null : path).ToList();
            foreach (string? finalPath in finalPaths)
            {
                if (finalPath != null)
                {
                    usedInThisRun.Add(finalPath);
                }
            }

            return finalPaths;
        }
    }

    /// <summary>
    /// The lowest " (N)" number that is free for every path. A numbered file the same song made earlier (watch folder)
    /// counts as free, so a changed song writes over its own " (2)" files instead of adding " (3)".
    /// </summary>
    private static List<string?> NextFreePaths(IReadOnlyList<string> paths, ISet<string> usedInThisRun, IReadOnlySet<string>? ownedPaths)
    {
        bool IsFree(string candidate) =>
            !usedInThisRun.Contains(candidate) && (!File.Exists(candidate) || ownedPaths?.Contains(candidate) == true);

        for (int number = 2; ; number++)
        {
            var candidates = paths.Select(path => WithNumber(path, number)).ToList();
            if (candidates.All(IsFree))
            {
                return [.. candidates];
            }
        }
    }

    private static string WithNumber(string path, int number)
    {
        string folder = Path.GetDirectoryName(path) ?? "";
        return Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(path)} ({number}){Path.GetExtension(path)}");
    }
}
