using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Maps;

/// <summary>The parts of the song map that a tool can follow.</summary>
[Flags]
public enum MapKinds
{
    None = 0,
    Scale = 1,
    Chords = 2,
    Tempo = 4,
    TimeSignature = 8,
    Sections = 16,
}

/// <summary>
/// The setting "Follow the maps" of a tool: one tick for each map it can use. A ticked map is followed fully; what the map does not say comes from the tool's own
/// settings (<see cref="HarmonySource"/>). Settings and patterns saved before this setting existed have no tick, so they do what they did.
/// </summary>
public static class FollowMaps
{
    public const string Key = "follow-maps";

    private const string NoTick = "";

    /// <summary>The label of each tick and the fixed word a file keeps for it.</summary>
    private static readonly (MapKinds Kind, string Label, string Saved)[] Ticks =
    [
        (MapKinds.Scale, "Scale", "scale"),
        (MapKinds.Chords, "Chords", "chords"),
        (MapKinds.Tempo, "Tempo", "tempo"),
        (MapKinds.TimeSignature, "Time signature", "time-signature"),
        (MapKinds.Sections, "Sections", "sections"),
    ];

    /// <param name="canFollow">The maps the tool can use: each gets a tick.</param>
    /// <param name="startsOn">The ticks that are set for a tool that was never used.</param>
    public static ToolField Field(MapKinds canFollow, MapKinds startsOn = MapKinds.None)
    {
        var shown = Ticks.Where(tick => canFollow.HasFlag(tick.Kind)).ToList();
        return ToolField.Ticks(Key, "Follow the maps", [.. shown.Select(tick => tick.Label)], [.. shown.Select(tick => tick.Saved)], TextOf(startsOn & canFollow))
            .MissingMeans(NoTick)
            .Explained("Each note uses the song map at its own place in the song. Where the map says nothing, the settings of this window count.");
    }

    /// <summary>The text of the setting for these ticks.</summary>
    public static string TextOf(MapKinds kinds) => string.Join(' ', Ticks.Where(tick => kinds.HasFlag(tick.Kind)).Select(tick => tick.Saved));

    /// <summary>The maps that are ticked.</summary>
    public static MapKinds Read(ToolValues values)
    {
        string[] ticked = values.Text(Key).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Ticks.Where(tick => ticked.Contains(tick.Saved)).Aggregate(MapKinds.None, (kinds, tick) => kinds | tick.Kind);
    }
}
