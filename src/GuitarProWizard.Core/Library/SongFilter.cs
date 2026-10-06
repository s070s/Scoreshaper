using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Library;

/// <summary>
/// The library filters: only songs with one of the chosen tunings or keys, a main tempo and a level in range are
/// processed. Empty lists and 0 tempos mean "any". A song whose key is unclear never matches a key filter.
/// </summary>
public sealed class SongFilter
{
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
        || settings.MinimumLevel > SongLevels.Lowest || settings.MaximumLevel < SongLevels.Highest;

    /// <summary>"" when the song passes, otherwise why it was left out.</summary>
    public string Check(SongFacts facts)
    {
        if (tunings.Count > 0 && !facts.TuningNames.Any(name => tunings.Contains(Tunings.MainName(name))))
        {
            string has = facts.TuningNames.Count > 0 ? string.Join(", ", facts.TuningNames) : "no guitar or bass track";
            return $"Left out by the tuning filter (tuning: {has}).";
        }

        if (keys.Count > 0 && (facts.Key.Key is not MusicalKey key || !keys.Any(wanted => wanted.Class == key.Class)))
        {
            string has = facts.Key.HasNotes ? facts.Key.Text : "no pitched notes";
            return $"Left out by the key filter (key: {has}).";
        }

        bool tooSlow = settings.MinimumTempo > 0 && facts.MainTempo < settings.MinimumTempo;
        bool tooFast = settings.MaximumTempo > 0 && facts.MainTempo > settings.MaximumTempo;
        if (tooSlow || tooFast)
        {
            return $"Left out by the tempo filter (tempo: {facts.MainTempo} BPM).";
        }

        if (facts.Level < settings.MinimumLevel || facts.Level > settings.MaximumLevel)
        {
            return $"Left out by the level filter (level: {facts.Level}).";
        }

        return "";
    }

    public static List<string> SplitList(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}
