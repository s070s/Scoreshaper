using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The Pattern library: the patterns the person saved (<see cref="LibraryPattern"/>), kept as pattern-library.json next to settings.json:
/// <c>{"version":1,"patterns":[{"name":"Rock beat","folder":"Drums","kind":"notes","settings":{},"notes":{...}}]}</c>. It is a file of its own so
/// that settings.json and every older version reading it stay as they are. A file that cannot be read means no patterns (a pattern that is not
/// good is left out); every change follows <see cref="KeptFile{TList}"/>. A pattern is found by its kind and name (any letter case);
/// the folder only files it. Any tool saves and loads through <see cref="Save"/> and <see cref="Find"/> with its own kind. The patterns that come with
/// ScoreShaper (<see cref="BuiltInPatterns"/>) are listed and found with the saved ones, but never saved, renamed, moved or deleted.
/// </summary>
public sealed class PatternLibraryStore
{
    private const string FileName = "pattern-library.json";
    private const int FileVersion = 1;
    private const string BuiltInProblem = "The patterns that come with ScoreShaper keep their name, folder and place; save a copy under your own name.";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly KeptFile<List<LibraryPattern>> file;
    private List<LibraryPattern> patterns;
    private readonly IReadOnlyList<LibraryPattern> builtIn;

    /// <param name="folder">The folder of the file (null = next to settings.json).</param>
    /// <param name="withBuiltIn">False leaves out the built-in patterns (for a test of the saved ones alone).</param>
    public PatternLibraryStore(string? folder = null, bool withBuiltIn = true)
    {
        file = new(folder, FileName, Parse, Format, () => []);
        patterns = file.Read();
        builtIn = withBuiltIn ? BuiltInPatterns.All : [];
    }

    /// <summary>Every pattern, built-in ones included, by folder and then name.</summary>
    public IReadOnlyList<LibraryPattern> All => [.. Everything.OrderBy(pattern => pattern.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(pattern => pattern.Name, StringComparer.OrdinalIgnoreCase)];

    private IEnumerable<LibraryPattern> Everything => builtIn.Concat(patterns);

    /// <summary>The folders in use, in alphabetical order ("" is not listed).</summary>
    public IReadOnlyList<string> Folders => [.. Everything.Select(pattern => pattern.Folder).Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The names of the saved patterns of one kind, in alphabetical order.</summary>
    public IReadOnlyList<string> Names(string kind) => [.. Everything.Where(pattern => IsKind(pattern, kind)).Select(pattern => pattern.Name).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The pattern of this kind and name (any letter case), or null.</summary>
    public LibraryPattern? Find(string kind, string name) => FindIn(patterns, kind, name);

    /// <summary>Why <see cref="Delete"/> would refuse this name (unknown, or a pattern that comes with ScoreShaper); "" when it can be deleted.</summary>
    public string ProblemOfDelete(string kind, string name) =>
        Find(kind, name) is null ? $"There is no saved pattern called {name.Trim()}." : ProblemOfChange(kind, name);

    private LibraryPattern? FindIn(List<LibraryPattern> saved, string kind, string name) =>
        builtIn.Concat(saved).FirstOrDefault(pattern => IsKind(pattern, kind) && IsName(pattern, name));

    /// <summary>Why this pattern cannot be replaced, renamed or deleted when it comes with ScoreShaper; "" for every other name.</summary>
    public string ProblemOfChange(string kind, string name) => Find(kind, name)?.IsBuiltIn == true ? BuiltInProblem : "";

    /// <summary>Saves the pattern (its name and folder are trimmed), replacing a pattern of that kind and name. "" or the sentence that says why not.</summary>
    public string Save(LibraryPattern pattern)
    {
        var trimmed = pattern with { Name = pattern.Name.Trim(), Folder = pattern.Folder.Trim(), Kind = pattern.Kind.Trim() };
        string problem = trimmed.Problem();
        if (problem.Length == 0 && (trimmed.IsBuiltIn || Find(trimmed.Kind, trimmed.Name)?.IsBuiltIn == true))
        {
            problem = BuiltInProblem;
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        return Change(saved =>
        {
            saved.RemoveAll(old => IsKind(old, trimmed.Kind) && IsName(old, trimmed.Name));
            saved.Add(trimmed);
            return "";
        });
    }

    /// <summary>The patterns whose name or folder holds the text (any letter case), by folder and then name; an empty text finds all. A kind of null looks in every kind.</summary>
    public IReadOnlyList<LibraryPattern> Search(string text, string? kind = null)
    {
        string wanted = text.Trim();
        bool Matches(LibraryPattern pattern) =>
            (kind is null || IsKind(pattern, kind))
            && (pattern.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase) || pattern.Folder.Contains(wanted, StringComparison.OrdinalIgnoreCase));
        return [.. All.Where(Matches)];
    }

    /// <summary>Gives a pattern another name; the new name must not belong to another pattern of the kind. "" or the sentence that says why not.</summary>
    public string Rename(string kind, string name, string newName) => Change(saved => RenameIn(saved, kind, name, newName));

    /// <summary>Why <see cref="Rename"/> would refuse, tried on a copy of the list; nothing is saved.</summary>
    public string RenameProblem(string kind, string name, string newName) => RenameIn([.. patterns], kind, name, newName);

    private string RenameIn(List<LibraryPattern> saved, string kind, string name, string newName)
    {
        if (FindIn(saved, kind, name) is not { } pattern)
        {
            return $"There is no saved pattern called {name.Trim()}.";
        }

        var renamed = pattern with { Name = newName.Trim() };
        string problem = pattern.IsBuiltIn ? BuiltInProblem : renamed.Problem();
        if (problem.Length == 0 && FindIn(saved, kind, newName) is { } other && other != pattern)
        {
            problem = $"A pattern called {newName.Trim()} is already saved.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        saved[saved.IndexOf(pattern)] = renamed;
        return "";
    }

    /// <summary>Files a pattern in another folder ("" = no folder). "" or the sentence that says why not.</summary>
    public string Move(string kind, string name, string newFolder) => Change(saved => MoveIn(saved, kind, name, newFolder));

    private string MoveIn(List<LibraryPattern> saved, string kind, string name, string newFolder)
    {
        if (FindIn(saved, kind, name) is not { } pattern)
        {
            return $"There is no saved pattern called {name.Trim()}.";
        }

        var moved = pattern with { Folder = newFolder.Trim() };
        string problem = pattern.IsBuiltIn || moved.IsBuiltIn ? BuiltInProblem : moved.Problem();
        if (problem.Length > 0)
        {
            return problem;
        }

        saved[saved.IndexOf(pattern)] = moved;
        return "";
    }

    /// <summary>Takes a pattern out of the library; the others stay. "" or the sentence that says why not.</summary>
    public string Delete(string kind, string name) => Change(saved => DeleteIn(saved, kind, name));

    private string DeleteIn(List<LibraryPattern> saved, string kind, string name)
    {
        if (FindIn(saved, kind, name) is not { } pattern)
        {
            return $"There is no saved pattern called {name.Trim()}.";
        }

        if (pattern.IsBuiltIn)
        {
            return BuiltInProblem;
        }

        saved.Remove(pattern);
        return "";
    }

    private string Change(Func<List<LibraryPattern>, string> change) => file.Change(change, saved => patterns = saved);

    private static bool IsKind(LibraryPattern pattern, string kind) => string.Equals(pattern.Kind, kind.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool IsName(LibraryPattern pattern, string name) => string.Equals(pattern.Name, name.Trim(), StringComparison.OrdinalIgnoreCase);

    private static List<LibraryPattern>? Parse(string json)
    {
        if (JsonSerializer.Deserialize<StoreFile>(json, JsonOptions) is not { Version: FileVersion, Patterns: not null } file)
        {
            return null;
        }

        var good = new List<LibraryPattern>();
        foreach (var pattern in file.Patterns.Where(pattern => pattern?.Name is not null && pattern.Folder is not null && pattern.Kind is not null && pattern.Settings is not null))
        {
            bool isTaken = good.Exists(known => IsKind(known, pattern.Kind) && IsName(known, pattern.Name));
            if (!isTaken && !pattern.IsBuiltIn && pattern.Problem().Length == 0)
            {
                good.Add(pattern);
            }
        }

        return good;
    }

    private static string Format(List<LibraryPattern> saved) =>
        JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Patterns = [.. saved] }, JsonOptions);

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("patterns")]
        public List<LibraryPattern>? Patterns { get; set; }
    }
}
