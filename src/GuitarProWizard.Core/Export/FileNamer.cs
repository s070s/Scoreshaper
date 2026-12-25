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

    /// <summary>The names a template may use (the cases of ValueFor), for the check that finds misspelled ones.</summary>
    private static readonly string[] KnownNames =
    [
        "song", "title", "part", "parts", "section", "start", "end", "track", "pattern", "artist", "album", "key", "tuning", "bpm", "level",
    ];

    /// <summary>A misspelling is only suggested when it is at most this many letters away from a known name.</summary>
    private const int MaximumSuggestionDistance = 2;

    /// <summary>The {names} in the template that are not file name variables, in the order they appear, each once.</summary>
    public static List<string> UnknownNames(string template) => VariablePattern().Matches(template)
        .Select(match => match.Groups[1].Value)
        .Where(name => !KnownNames.Contains(name, StringComparer.OrdinalIgnoreCase))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>The known name closest to a misspelled one ("sng" gives "song"), or null when none is close.</summary>
    public static string? SuggestName(string unknownName)
    {
        string? best = null;
        int bestDistance = MaximumSuggestionDistance + 1;
        foreach (string known in KnownNames)
        {
            int distance = EditDistance(unknownName.ToLowerInvariant(), known);
            if (distance < bestDistance)
            {
                best = known;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>Number of single-letter changes (add, remove, change) that turn one text into the other.</summary>
    private static int EditDistance(string first, string second)
    {
        var previous = Enumerable.Range(0, second.Length + 1).ToArray();
        for (int row = 1; row <= first.Length; row++)
        {
            var current = new int[second.Length + 1];
            current[0] = row;
            for (int column = 1; column <= second.Length; column++)
            {
                int change = first[row - 1] == second[column - 1] ? 0 : 1;
                current[column] = Math.Min(Math.Min(current[column - 1] + 1, previous[column] + 1), previous[column - 1] + change);
            }

            previous = current;
        }

        return previous[second.Length];
    }

    /// <summary>
    /// The name the template gives to a made-up first part of the song, for the grey example under the File name box.
    /// Only the song's name is real; the other values are plain samples.
    /// </summary>
    public static string Example(string template, string songName) => Render(template, new FileNameValues
    {
        Song = songName,
        Title = songName,
        Part = 1,
        Parts = 4,
        Section = "Intro",
        Start = 1,
        End = 8,
        Track = "Guitar",
        Pattern = "A",
        Artist = "Demo Band",
        Album = "Demo Album",
        Key = "C-Am",
        Tuning = "Standard",
        Bpm = 120,
        Level = 5,
    });

    /// <summary>
    /// The template with " - {track}" added when it has no {track}: files per track or family that share a folder would
    /// otherwise be told apart only by numbers.
    /// </summary>
    public static string TemplateWithTrack(string template) => HasVariable(template, "track") ? template : template + " - {track}";

    /// <summary>True when the template uses the variable, whatever its letter case ({Song}) or padding ({part:00}).</summary>
    public static bool HasVariable(string template, string name) =>
        VariablePattern().Matches(template).Any(match => match.Groups[1].Value.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>True when a song name is longer than MaxSongNameLength, so its folder and file names use only the start of it.</summary>
    public static bool NeedsShortening(string songName) => songName.Length > MaxSongNameLength;

    /// <summary>Final path for one new output, or null when it must be skipped (see ResolveConflicts).</summary>
    public static string? ResolveConflict(string path, ExistingFileMode mode, ISet<string> usedInThisRun) =>
        ResolveConflicts([path], mode, usedInThisRun)[0];

    /// <summary>
    /// Final paths for one part's outputs (its .gp and .mid), or null for one that must be skipped. Paths already used
    /// in this run always get a number, so one run never overwrites its own outputs; when a number is needed, all
    /// outputs of the part get the same number, so they keep matching names.
    /// </summary>
    /// <param name="ownedPaths">Files the same song made earlier (watch folder): they count as free and are written over.</param>
    /// <param name="isUsersFile">Watch folder: true for an existing file no report vouches for, which is left alone also with Overwrite.</param>
    public static List<string?> ResolveConflicts(
        IReadOnlyList<string> paths, ExistingFileMode mode, ISet<string> usedInThisRun, IReadOnlySet<string>? ownedPaths = null,
        Func<string, bool>? isUsersFile = null)
    {
        lock (usedInThisRun)
        {
            var finalPaths = NeedsNumber(paths, mode, usedInThisRun, ownedPaths)
                ? NextFreePaths(paths, usedInThisRun, ownedPaths)
                : paths.Select(path => IsLeftAlone(path, mode, ownedPaths, isUsersFile) ? null : path).ToList();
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

    /// <summary>How many of the paths <see cref="ResolveConflicts"/> would not skip, without taking any of the names.</summary>
    public static int CountToWrite(
        IReadOnlyList<string> paths, ExistingFileMode mode, ISet<string> usedInThisRun, IReadOnlySet<string>? ownedPaths = null,
        Func<string, bool>? isUsersFile = null)
    {
        lock (usedInThisRun)
        {
            return NeedsNumber(paths, mode, usedInThisRun, ownedPaths)
                ? paths.Count
                : paths.Count(path => !IsLeftAlone(path, mode, ownedPaths, isUsersFile));
        }
    }

    private static bool IsOtherSongsFile(string path, IReadOnlySet<string>? ownedPaths) => File.Exists(path) && ownedPaths?.Contains(path) != true;

    /// <summary>A name taken in this run, or an existing file with "Add a number": every output of the part is then written under a numbered name.</summary>
    private static bool NeedsNumber(IReadOnlyList<string> paths, ExistingFileMode mode, ISet<string> usedInThisRun, IReadOnlySet<string>? ownedPaths) =>
        paths.Any(usedInThisRun.Contains) || (mode == ExistingFileMode.AddNumber && paths.Any(path => IsOtherSongsFile(path, ownedPaths)));

    private static bool IsLeftAlone(string path, ExistingFileMode mode, IReadOnlySet<string>? ownedPaths, Func<string, bool>? isUsersFile) =>
        IsOtherSongsFile(path, ownedPaths) && (mode == ExistingFileMode.Skip || isUsersFile?.Invoke(path) == true);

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
