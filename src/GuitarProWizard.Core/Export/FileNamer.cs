using System.Globalization;
using System.Text.RegularExpressions;
using GuitarProWizard.Core.Music;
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

    internal FileNameValues Copy() => (FileNameValues)MemberwiseClone();
}

/// <summary>The name one output of a run has; IsSkipped = the file that is there is left alone.</summary>
public sealed record OutputName(string Path, bool IsSkipped);

public static partial class FileNamer
{
    private const string FallbackName = "Part";

    /// <summary>Long song names are used twice (folder and file), so they are shortened to keep paths short.</summary>
    public const int MaxSongNameLength = 60;

    // Windows normally allows 260 characters for a full path. The longer name of an unfinished file may pass that: .NET writes such a name.
    public const int MaxPathLength = 250;
    private const int MinimumFileNameLength = 12;

    // What a name shortened in the middle keeps of its end: enough for " - bar 012" and " - 01 - Part 01 (70%)".
    private const int KeptEndLength = 24;
    private const int ShortestStartLength = 8;
    private const string MiddleCut = " … ";
    // Also the dots of an earlier cut of the same name.
    private static readonly char[] LeadingCharacters = [' ', '-', '…'];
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

        return TextCut.At(name, maxLength).TrimEnd(TrailingCharacters);
    }

    /// <summary>
    /// Cuts a song's name in the middle to at most maxLength characters, so the end stays: a bar, a part or a speed there tells
    /// two files apart. A length too short for a start, the dots and an end keeps the start only.
    /// </summary>
    public static string ShortenKeepingEnd(string name, int maxLength)
    {
        if (name.Length <= maxLength)
        {
            return name;
        }

        if (maxLength < (ShortestStartLength * 2) + MiddleCut.Length)
        {
            return Shorten(name, maxLength);
        }

        int endLength = Math.Min(KeptEndLength, maxLength - MiddleCut.Length - ShortestStartLength);
        string start = Shorten(name, maxLength - MiddleCut.Length - endLength);
        int endStart = name.Length - endLength;
        // Never half of a sign that takes two places, such as an emoji.
        endStart += char.IsLowSurrogate(name[endStart]) ? 1 : 0;
        return start + MiddleCut + name[endStart..].TrimStart(LeadingCharacters);
    }

    /// <summary>
    /// Shortens the file name (not the folder) so folder + name + extension stays within MaxPathLength. A folder that
    /// is already too deep is left as it is; Windows then reports a clear error for that part.
    /// </summary>
    public static string FitFileName(string folder, string fileName, string extension)
    {
        int room = RoomFor(folder, extension);
        if (fileName.Length <= room || room < MinimumFileNameLength)
        {
            return fileName;
        }

        return Shorten(fileName, room);
    }

    private static int RoomFor(string folder, string extension) => MaxPathLength - Path.GetFullPath(folder).Length - 1 - extension.Length;

    /// <summary>
    /// The filled template, fitted into the folder like <see cref="FitFileName"/>. The long text values are shortened first, so the
    /// numbers that tell the files apart stay; then the track's name, which has no limit of its own; the end is cut only after that.
    /// </summary>
    public static string FitName(string folder, string template, FileNameValues values, string ending)
    {
        int room = RoomFor(folder, ending);
        string name = Render(template, values);
        if (name.Length <= room || room < MinimumFileNameLength)
        {
            return name;
        }

        var shortened = values.Copy();
        var longValuesUsed = LongValues.Where(value => HasVariable(template, value.Variable)).ToList();
        ShortenUntilFits(template, shortened, longValuesUsed, room);
        ShortenUntilFits(template, shortened, [TrackValue], room);
        return FitFileName(folder, Render(template, shortened), ending);
    }

    /// <summary>A text value of the template that may be shortened.</summary>
    private sealed record TextValue(string Variable, Func<FileNameValues, string> Read, Action<FileNameValues, string> Write, bool KeepsEnd = false);

    private static readonly TextValue[] LongValues =
    [
        new("tuning", values => values.Tuning, (values, text) => values.Tuning = text),
        new("section", values => values.Section, (values, text) => values.Section = text),
        new("album", values => values.Album, (values, text) => values.Album = text),
        new("artist", values => values.Artist, (values, text) => values.Artist = text),
        new("title", values => values.Title, (values, text) => values.Title = text),
        new("song", values => values.Song, (values, text) => values.Song = text, KeepsEnd: true),
    ];

    private static readonly TextValue TrackValue = new("track", values => values.Track, (values, text) => values.Track = text);

    // A value is not shortened below this many letters, so a section such as "Part 100" keeps its number.
    private const int ShortestValueLength = 8;

    /// <summary>Shortens the longest of the values again and again until the name fits or all of them are short.</summary>
    private static void ShortenUntilFits(string template, FileNameValues values, IReadOnlyList<TextValue> texts, int room)
    {
        int excess = Render(template, values).Length - room;
        while (excess > 0 && texts.Count > 0)
        {
            var longest = texts.MaxBy(text => text.Read(values).Length)!;
            string value = longest.Read(values);
            if (value.Length <= ShortestValueLength)
            {
                return;
            }

            // Down to the next longest at most, so the long values end up about equally long.
            int nextLength = texts.Where(text => text != longest).Select(text => text.Read(values).Length).Append(ShortestValueLength).Max();
            int cut = Math.Max(1, Math.Min(excess, value.Length - nextLength));
            int length = value.Length - cut;
            longest.Write(values, longest.KeepsEnd ? ShortenKeepingEnd(value, length) : Shorten(value, length));
            excess = Render(template, values).Length - room;
        }
    }

    private static string ReplaceInvalidCharacters(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var characters = name.Select((character, index) => invalid.Contains(character) || IsLoneHalf(name, index) ? '_' : character).ToArray();
        return new string(characters).Trim();
    }

    /// <summary>True for one half of a two-place sign without the other one; a name cut by an older version can hold one.</summary>
    private static bool IsLoneHalf(string name, int index)
    {
        if (char.IsHighSurrogate(name[index]))
        {
            return index + 1 == name.Length || !char.IsLowSurrogate(name[index + 1]);
        }

        return char.IsLowSurrogate(name[index]) && (index == 0 || !char.IsHighSurrogate(name[index - 1]));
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
    public static string Example(string template, string songName, string trackName = "Guitar") => Render(template, new FileNameValues
    {
        Song = songName,
        Title = songName,
        Part = 1,
        Parts = 4,
        Section = "Intro",
        Start = 1,
        End = 8,
        Track = trackName,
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

    /// <summary>True when a song name is longer than MaxSongNameLength, so its folder and file names leave out its middle.</summary>
    public static bool NeedsShortening(string songName) => songName.Length > MaxSongNameLength;

    /// <summary>How much of a file is looked at to tell that it holds nothing (a power cut leaves zeros).</summary>
    private const int StartBytes = 8;

    /// <summary>Final path for one new output, or null when it must be skipped (see ResolveConflicts).</summary>
    public static string? ResolveConflict(string path, ExistingFileMode mode, ISet<string> usedInThisRun) =>
        ResolveConflicts([path], mode, usedInThisRun)[0];

    /// <summary>
    /// Final paths for one part's outputs (its .gp and .mid), or null for one that must be skipped (see NameOutputs).
    /// </summary>
    public static List<string?> ResolveConflicts(
        IReadOnlyList<string> paths, ExistingFileMode mode, ISet<string> usedInThisRun, IReadOnlySet<string>? ownedPaths = null,
        Func<string, bool>? isUsersFile = null) =>
        NameOutputs(paths, mode, usedInThisRun, ownedPaths, isUsersFile).Select(output => output.IsSkipped ? null : output.Path).ToList();

    /// <summary>
    /// The names of one part's outputs in this run, taken from now on, also the skipped ones. A name already taken in this
    /// run gets a number whatever is on the disk, so a second run gives the same parts the same names; all outputs of the
    /// part get the same number, so they keep matching names. Then "If file exists" applies to the numbered name.
    /// </summary>
    /// <param name="ownedPaths">Files the same song made earlier (watch folder): they count as free and are written over.</param>
    /// <param name="isUsersFile">Watch folder: true for an existing file no report vouches for, which is left alone also with Overwrite.</param>
    /// <param name="isOtherSongs">True for a file that a report names for another song of the songs folder; its name counts as taken.</param>
    public static List<OutputName> NameOutputs(
        IReadOnlyList<string> paths, ExistingFileMode mode, ISet<string> usedInThisRun, IReadOnlySet<string>? ownedPaths = null,
        Func<string, bool>? isUsersFile = null, Func<string, bool>? isOtherSongs = null)
    {
        lock (usedInThisRun)
        {
            var outputs = PlanNames(paths, mode, usedInThisRun, ownedPaths, isUsersFile, isOtherSongs);
            usedInThisRun.UnionWith(outputs.Select(output => output.Path));
            return outputs;
        }
    }

    /// <summary>How many of the paths <see cref="NameOutputs"/> would not skip, without taking any of the names.</summary>
    public static int CountToWrite(
        IReadOnlyList<string> paths, ExistingFileMode mode, ISet<string> usedInThisRun, IReadOnlySet<string>? ownedPaths = null,
        Func<string, bool>? isUsersFile = null, Func<string, bool>? isOtherSongs = null) =>
        PlanNames(paths, mode, usedInThisRun, ownedPaths, isUsersFile, isOtherSongs).Count(output => !output.IsSkipped);

    /// <summary>The names <see cref="NameOutputs"/> would give now, without taking them.</summary>
    public static List<OutputName> PlanNames(
        IReadOnlyList<string> paths, ExistingFileMode mode, ISet<string> usedInThisRun, IReadOnlySet<string>? ownedPaths = null,
        Func<string, bool>? isUsersFile = null, Func<string, bool>? isOtherSongs = null)
    {
        lock (usedInThisRun)
        {
            // Only "Add a number" looks for a free name on the disk; Skip and Overwrite apply to the name the run gives.
            bool IsTaken(string path) => usedInThisRun.Contains(path) || isOtherSongs?.Invoke(path) == true
                || (mode == ExistingFileMode.AddNumber && IsOtherSongsFile(path, ownedPaths));

            return FirstFreeNames(paths, IsTaken)
                .Select(path => new OutputName(path, IsLeftAlone(path, mode, ownedPaths, isUsersFile)))
                .ToList();
        }
    }

    private static bool IsOtherSongsFile(string path, IReadOnlySet<string>? ownedPaths) => File.Exists(path) && ownedPaths?.Contains(path) != true;

    private static bool IsLeftAlone(string path, ExistingFileMode mode, IReadOnlySet<string>? ownedPaths, Func<string, bool>? isUsersFile)
    {
        if (!IsOtherSongsFile(path, ownedPaths))
        {
            return false;
        }

        // Skip writes a file again that holds nothing: a run that a power cut ended can leave one.
        return mode == ExistingFileMode.Skip ? !IsEmptyOrZeroFilled(path) : isUsersFile?.Invoke(path) == true;
    }

    /// <summary>True for an empty file and one that starts with zero bytes; false when it cannot be read.</summary>
    private static bool IsEmptyOrZeroFilled(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var start = new byte[StartBytes];
            int read = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
            return start.Take(read).All(value => value == 0);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The paths as they are, or all with the lowest " (N)" number with which none of them is taken.</summary>
    private static IReadOnlyList<string> FirstFreeNames(IReadOnlyList<string> paths, Func<string, bool> isTaken)
    {
        var candidates = paths;
        for (int number = 2; candidates.Any(isTaken); number++)
        {
            candidates = paths.Select(path => WithNumber(path, number)).ToList();
        }

        return candidates;
    }

    private static string WithNumber(string path, int number)
    {
        string folder = Path.GetDirectoryName(path) ?? "";
        return Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(path)} ({number}){Path.GetExtension(path)}");
    }
}
