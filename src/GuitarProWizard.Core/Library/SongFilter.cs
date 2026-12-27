using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Library;

/// <summary>
/// The library filters: only songs with one of the chosen tunings or keys, a main tempo and a level in range are
/// processed. Empty lists and 0 tempos or levels mean "any". A song whose key is unclear never matches a key filter.
/// </summary>
public sealed class SongFilter
{
    private const string LeftOutPrefix = "Left out by the ";

    private readonly HashSet<string> tunings;
    private readonly List<MusicalKey> keys;
    private readonly LibrarySettings settings;

    public SongFilter(LibrarySettings settings)
    {
        this.settings = settings;
        tunings = SplitList(settings.Tunings).Select(Tunings.MainName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _ = KeyNames.TryParseList(settings.Keys, out keys, out _);
    }

    public bool IsActive =>
        tunings.Count > 0 || keys.Count > 0 || settings.MinimumTempo > 0 || settings.MaximumTempo > 0
        || settings.MinimumLevel > SongLevels.Lowest || (settings.MaximumLevel > 0 && settings.MaximumLevel < SongLevels.Highest);

    /// <summary>"" when the song passes, otherwise why it was left out.</summary>
    public string Check(SongFacts facts)
    {
        if (tunings.Count > 0 && !facts.TuningNames.Any(name => tunings.Contains(Tunings.MainName(name))))
        {
            string has = facts.TuningNames.Count > 0 ? string.Join(", ", facts.TuningNames) : "no guitar or bass track";
            return $"{LeftOutPrefix}tuning filter (tuning: {has}).";
        }

        if (keys.Count > 0 && (facts.Key.Key is not MusicalKey key || !keys.Any(wanted => wanted.Class == key.Class)))
        {
            string has = facts.Key.HasNotes ? facts.Key.Text : "no pitched notes";
            return $"{LeftOutPrefix}key filter (key: {has}).";
        }

        bool tooSlow = settings.MinimumTempo > 0 && facts.MainTempo < settings.MinimumTempo;
        bool tooFast = settings.MaximumTempo > 0 && facts.MainTempo > settings.MaximumTempo;
        if (tooSlow || tooFast)
        {
            return $"{LeftOutPrefix}tempo filter (tempo: {facts.MainTempo} BPM).";
        }

        // A level of 0 (or an empty box) means any, like the tempo boxes.
        bool tooEasy = settings.MinimumLevel > 0 && facts.Level < settings.MinimumLevel;
        bool tooHard = settings.MaximumLevel > 0 && facts.Level > settings.MaximumLevel;
        if (tooEasy || tooHard)
        {
            return $"{LeftOutPrefix}level filter (level: {facts.Level}).";
        }

        return "";
    }

    /// <summary>
    /// "" when every typed tuning is one some song has; otherwise one line naming the typed tunings no song has and the
    /// tunings the songs do have (a tuning typed wrong would otherwise just match nothing). "" when no song was read.
    /// </summary>
    /// <param name="songsNotRead">Songs whose tuning is not known: one of them may have a typed tuning.</param>
    public string UnknownTuningNotice(IEnumerable<SongFacts> allFacts, int songsNotRead = 0)
    {
        var readSongs = allFacts.ToList();
        if (readSongs.Count == 0)
        {
            return "";
        }

        var songsTunings = readSongs.SelectMany(facts => facts.TuningNames).ToList();
        var foundMainNames = songsTunings.Select(Tunings.MainName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknown = SplitList(settings.Tunings).Where(typed => !foundMainNames.Contains(Tunings.MainName(typed))).ToList();
        if (unknown.Count == 0)
        {
            return "";
        }

        string names = string.Join(", ", unknown.Select(typed => $"\"{typed}\""));
        string tunings = $"{(unknown.Count == 1 ? "tuning" : "tunings")} {names}";
        string notice = songsNotRead == 0 ? $"No song has the {tunings}." : NoReadSongHas(tunings, readSongs.Count, songsNotRead);
        var found = songsTunings.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        return found.Count == 0 ? notice : $"{notice} Tunings found in your songs: {string.Join(", ", found)}.";
    }

    private static string NoReadSongHas(string tunings, int songsRead, int songsNotRead)
    {
        string read = songsRead == 1 ? "The 1 song that was read does not have" : $"None of the {Counts.Of(songsRead, "song")} that were read has";
        return $"{read} the {tunings}; {Counts.Of(songsNotRead, "song", "was", "were")} not read.";
    }

    /// <summary>"tuning filter", "key filter" … from the reason <see cref="Check"/> gave, or "" when the reason is not a filter's.</summary>
    public static string FilterNameOf(string reason)
    {
        if (!reason.StartsWith(LeftOutPrefix, StringComparison.Ordinal))
        {
            return "";
        }

        int end = reason.IndexOf(" (", StringComparison.Ordinal);
        return end < 0 ? "" : reason[LeftOutPrefix.Length..end];
    }

    public static List<string> SplitList(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}
