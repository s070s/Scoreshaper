using AlphaTab.Model;
using GuitarProWizard.Core.Export;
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

    /// <summary>Saves the tracks of the song (name, sound and tuning of each; no notes) as a template of this name. "" when it worked, else why not; nothing is written then.</summary>
    public string Save(string name, Score song)
    {
        string problem = NameProblem(name);
        if (problem.Length == 0 && demo)
        {
            problem = DemoMessage;
        }

        var tracks = new List<TemplateTrack>();
        foreach (var track in song.Tracks)
        {
            var kept = TemplateTrack.Of(track);
            if (kept is null && problem.Length == 0)
            {
                problem = $"The track \"{track.Name}\" has strings but not a guitar or bass sound, so a template cannot keep it. Change its sound first.";
            }

            tracks.AddRange(kept is null ? [] : [kept]);
        }

        string path = PathOf(name);
        if (problem.Length == 0 && File.Exists(path))
        {
            problem = $"A template named \"{name.Trim()}\" is saved already. Type another name, or rename or delete that one.";
        }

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
        string problem = SongFiles.SamePath(template.FilePath, PathOf(newName)) ? "" : NameProblem(newName);
        return problem.Length > 0 ? problem : files.Rename(template.FilePath, newName.Trim()).Problem;
    }

    /// <summary>Moves a saved template to the Recycle Bin. "" when it worked, else why not.</summary>
    public string Delete(SongTemplate template) => files.Delete(template.FilePath);

    /// <summary>"" when the name can be a saved template's name, else one plain sentence.</summary>
    public static string NameProblem(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Type a name for the template.";
        }

        if (SongTemplates.IsBuiltInName(name))
        {
            return $"\"{name.Trim()}\" is the name of a ready template. Type another name.";
        }

        return SongFiles.NameProblem(name);
    }

    private string PathOf(string name) => Path.Combine(folder, name.Trim() + Ending);

    private static string Write(string path, Score score)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, GuitarProWriter.ToBytes(score));
            return "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return $"The template could not be saved: {error.Message}";
        }
    }

    private static IReadOnlyList<TemplateTrack> ReadTracks(string path)
    {
        try
        {
            var score = ScoreReader.Load(File.ReadAllBytes(path));
            return [.. score.Tracks.Select(TemplateTrack.Of).OfType<TemplateTrack>()];
        }
        catch (Exception)
        {
            // The reader of the song file throws its own kinds of error for a file that is not a song: the template is simply not listed.
            return [];
        }
    }
}
