using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The song templates the person saved (File, Save as template…): the tracks of a song, no music, one .gp file each in the templates folder next to settings.json (like track-colours.json).
/// The file name is the template's name. A file that cannot be read is left out of the list. Rename and Delete change the file; Delete moves it to the Recycle Bin.
/// </summary>
/// <param name="settingsFolder">The folder of settings.json (the templates folder is inside it); tests pass a temp folder.</param>
/// <param name="songFiles">Renames and deletes the files (the Recycle Bin move is its); tests pass fakes.</param>
/// <param name="isDemo">The Demo saves nothing.</param>
public sealed class TemplateStore(string? settingsFolder = null, SongFiles? songFiles = null, bool? isDemo = null)
{
    public const string FolderName = "templates";
    public const string Ending = ".gp";
    public const string DemoMessage = "The Demo does not save templates. The full version does.";

    private readonly string folder = Path.Combine(settingsFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name), FolderName);
    private readonly SongFiles files = songFiles ?? new SongFiles();
    private readonly bool demo = isDemo ?? ProductInfo.IsDemo;

    public string Folder => folder;

    /// <summary>The ready templates, then the saved ones by name.</summary>
    public IReadOnlyList<SongTemplate> All() => [.. SongTemplates.BuiltIn, .. Own()];

    /// <summary>The saved templates by name; a file that is not a song, or has no track, is left out.</summary>
    public IReadOnlyList<SongTemplate> Own()
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var found = new List<SongTemplate>();
        foreach (string path in Directory.EnumerateFiles(folder, "*" + Ending).Order(StringComparer.OrdinalIgnoreCase))
        {
            var tracks = ReadTracks(path);
            if (tracks.Count > 0)
            {
                found.Add(new SongTemplate(Path.GetFileNameWithoutExtension(path), tracks, path));
            }
        }

        return found;
    }

    /// <summary>Saves the tracks of the song (name, sound, tuning, capo and staves of each; no notes) as a template of this name. "" when it worked, else why not; nothing is written then.</summary>
    public string Save(string name, Score song)
    {
        name = PlainName(name);
        string problem = demo && NameProblem(name).Length == 0 ? DemoMessage : SaveProblem(name);
        var tracks = song.Tracks.Select(TemplateTrack.Of).ToList();
        string path = PathOf(name);
        if (problem.Length > 0)
        {
            return problem;
        }

        var empty = EditorSongs.CreateEmpty(name.Trim(), template: new SongTemplate(name.Trim(), tracks));
        return empty.Song is null ? empty.Message : Write(path, empty.Song.Score);
    }

    /// <summary>Gives a saved template another name. "" when it worked, else why not.</summary>
    public string Rename(SongTemplate template, string newName)
    {
        newName = PlainName(newName);
        string problem = RenameProblem(template, newName);
        return problem.Length > 0 ? problem : files.Rename(template.FilePath, newName.Trim()).Problem;
    }

    /// <summary>Why a new template cannot have this name (the name itself, or one that is taken), else "". The name window checks with it.</summary>
    public string SaveProblem(string name)
    {
        name = PlainName(name);
        string problem = NameProblem(name);
        if (problem.Length > 0)
        {
            return problem;
        }

        string path = PathOf(name);
        return File.Exists(path) ? TakenNameProblem(name, path) : "";
    }

    /// <summary>Why the template cannot be renamed to this name, else "". A change of upper and lower case stays allowed.</summary>
    public string RenameProblem(SongTemplate template, string newName)
    {
        newName = PlainName(newName);
        string problem = SongFiles.SamePath(template.FilePath, PathOf(newName)) ? "" : NameProblem(newName);
        return problem.Length > 0 ? problem : Settings.TemplateRenameRules.TakenProblem(template.FilePath, newName, TakenNameProblem);
    }

    /// <summary>Moves a saved template to the Recycle Bin. "" when it worked, else why not.</summary>
    public string Delete(SongTemplate template) => files.Delete(template.FilePath);

    /// <summary>"" when the name can be a saved template's name, else one plain sentence.</summary>
    public static string NameProblem(string name)
    {
        name = PlainName(name);
        if (name.Length == 0)
        {
            return "Type a name for the template.";
        }

        if (SongTemplates.IsBuiltInName(name))
        {
            return $"\"{name}\" is the name of a ready template. Type another name.";
        }

        return SongFiles.NameProblem(name);
    }

    // A file that cannot be read may only be locked for the moment, so it is not written over.
    private static string TakenNameProblem(string name, string path) => ReadTracks(path).Count > 0
        ? $"A template named \"{name}\" is saved already. Type another name, or rename or delete that one."
        : $"The templates folder has a file named {Path.GetFileName(path)} that cannot be read. Delete it or type another name.";

    /// <summary>The name as it is kept and listed: without blanks around it and without a typed ".gp".</summary>
    public static string PlainName(string name)
    {
        string trimmed = name.Trim();
        return trimmed.EndsWith(Ending, StringComparison.OrdinalIgnoreCase) ? trimmed[..^Ending.Length].TrimEnd() : trimmed;
    }

    private string PathOf(string name) => Path.Combine(folder, PlainName(name) + Ending);

    private static string Write(string path, Score score)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            SafeFile.WriteAllBytes(path, GuitarProWriter.ToBytes(score));
            return "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return ErrorText.Describe(error, "The template could not be saved", ErrorText.TryAgainOrChooseFolder);
        }
    }

    private static IReadOnlyList<TemplateTrack> ReadTracks(string path)
    {
        try
        {
            // The same door as every run: the size limit and the depth check come before alphaTab reads.
            var score = SongProcessor.ReadScore(ScoreReader.ReadSongFile(path), [], out _);
            return [.. score.Tracks.Select(TemplateTrack.Of)];
        }
        catch (Exception)
        {
            // The reader of the song file throws its own kinds of error for a file that is not a song: the template is simply not listed.
            return [];
        }
    }
}
