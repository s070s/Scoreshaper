using System.Text.Json;
using System.Text.Json.Nodes;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Library;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// The songs the Demo has saved on this PC, kept as demo-songs.json next to settings.json: <c>{"version":1,"songs":[["48231-9F..."]]}</c>. A song is known
/// by what is in its file, so a new name or folder takes no new place, and it may be saved again with other settings. A song made from audio has two
/// entries in its place: the sound file and the song that was saved. The window and the command line share the file; every change holds it alone, so two
/// that count at the same time lose no place. A damaged file follows <see cref="KeptFile{TList}"/>: it is kept as a copy and counting starts again.
/// The full version has no such file.
/// </summary>
/// <param name="settingsFolder">The folder of the file (null = next to settings.json).</param>
/// <param name="isDemo">Null = the edition of this program.</param>
/// <param name="places">How many songs may be saved (a test gives its own).</param>
public sealed class DemoSongCount(string? settingsFolder = null, bool? isDemo = null, int places = DemoLimits.SongsInTotal)
{
    public const string FileName = "demo-songs.json";

    private const int FileVersion = 1;

    private readonly string path = Path.Combine(
        settingsFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name), FileName);

    private readonly KeptFile<List<List<string>>> file = new(settingsFolder, FileName, Parse, Format, () => []);

    /// <summary>False in the full version: then every song may be saved and nothing is counted.</summary>
    public bool IsLimited { get; } = isDemo ?? ProductInfo.IsDemo;

    public int Places => places;

    /// <summary>The sentence for a count that cannot be kept.</summary>
    public string Problem => DemoLimits.CountProblem(path);

    /// <summary>The count as it is now.</summary>
    public DemoCount Read()
    {
        var songs = new List<List<string>>();
        string problem = IsLimited && file.Change(saved =>
        {
            songs = saved;
            return null;
        }).Length > 0 ? Problem : "";
        return new DemoCount(songs, places, problem);
    }

    /// <summary>What a song file is known by: its length and the sum of its bytes; "" when it cannot be read.</summary>
    public static string IdOf(string songPath)
    {
        string sum = FileSum.OfFile(songPath);
        return sum.Length == 0 ? "" : $"{DemoCount.LengthStart(songPath)}{sum}";
    }

    /// <summary>Takes a place for a song that is about to be saved. A song that has one keeps it.</summary>
    public PlaceTaken Take(string songId)
    {
        var taken = PlaceTaken.None;
        string problem = Change(songs =>
        {
            if (songs.Any(song => song.Contains(songId)))
            {
                taken = PlaceTaken.Had;
                return null;
            }

            if (songs.Count >= places)
            {
                return null;
            }

            songs.Add([songId]);
            taken = PlaceTaken.New;
            return "";
        });
        return problem.Length > 0 ? PlaceTaken.CountNotKept : taken;
    }

    /// <summary>Gives back the place of a song of which nothing was saved after all.</summary>
    public void GiveBack(string songId) => Change(songs => songs.RemoveAll(song => song.Contains(songId)) > 0 ? "" : null);

    /// <summary>Counts a song that was saved, also past the last place. With <paramref name="sourceId"/> it shares the place of the file it was made from.</summary>
    public void Keep(string songId, string sourceId = "") => Change(songs =>
    {
        if (songs.Any(song => song.Contains(songId)))
        {
            return null;
        }

        if (songs.Find(song => song.Contains(sourceId)) is { } place)
        {
            place.Add(songId);
            return "";
        }

        songs.Add([songId]);
        return "";
    });

    /// <summary>"" or the sentence that says why the count was not changed.</summary>
    private string Change(Func<List<List<string>>, string?> change)
    {
        if (!IsLimited)
        {
            return "";
        }

        try
        {
            using var alone = SharedFile.Lock(path);
            return file.Change(change).Length > 0 ? Problem : "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Problem;
        }
    }

    private static List<List<string>>? Parse(string text)
    {
        if (JsonNode.Parse(text) is not JsonObject root || root["version"] is not JsonValue version || !version.TryGetValue(out int number)
            || number != FileVersion || root["songs"] is not JsonArray songs)
        {
            return null;
        }

        return songs.Deserialize<List<List<string>>>() is { } list && list.All(song => song is { Count: > 0 }) ? list : null;
    }

    private static string Format(List<List<string>> songs) =>
        new JsonObject { ["version"] = FileVersion, ["songs"] = JsonSerializer.SerializeToNode(songs) }.ToJsonString();
}

/// <summary>What came of asking for a place: none was left, the song had one, it has one now, or the count could not be kept (nothing may be saved then).</summary>
public enum PlaceTaken
{
    None,
    Had,
    New,
    CountNotKept,
}

/// <summary>The Demo's count at one moment. <paramref name="Problem"/> is the sentence for a list that cannot be read, else "".</summary>
public sealed record DemoCount(IReadOnlyList<IReadOnlyList<string>> Songs, int Places, string Problem)
{
    public int Used => Songs.Count;

    /// <summary>None while the list cannot be read.</summary>
    public int Left => Problem.Length > 0 ? 0 : Math.Max(0, Places - Used);

    /// <summary>True for a song that has a place. Only a file as long as a counted one is read.</summary>
    public bool Has(string songPath)
    {
        string start = LengthStart(songPath);
        var sameLength = Songs.SelectMany(song => song).Where(id => id.StartsWith(start, StringComparison.Ordinal)).ToList();
        return sameLength.Count > 0 && sameLength.Contains(DemoSongCount.IdOf(songPath));
    }

    /// <summary>"48231-"; "-" for a file that cannot be looked at.</summary>
    internal static string LengthStart(string songPath)
    {
        try
        {
            return $"{new FileInfo(songPath).Length}-";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "-";
        }
    }
}
