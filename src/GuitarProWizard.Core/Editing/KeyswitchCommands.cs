using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Gives a track its keyswitch map (<see cref="KeyswitchMaps"/>), or takes the map away (null). The notes are not changed; the MIDI writer uses the map's
/// lead time for the keyswitch notes the notes already have.
/// </summary>
public sealed class SetKeyswitchMapCommand(int trackIndex, KeyswitchMap? map) : IEditCommand
{
    private KeyswitchMap? oldMap;

    public string Description => map is null ? "Remove the keyswitch map" : "Set the keyswitch map";

    public EditResult Apply(Score score)
    {
        if (trackIndex < 0 || trackIndex >= score.Tracks.Count)
        {
            return EditResult.Refused("There is no such track.");
        }

        var track = score.Tracks[trackIndex];
        if (track.IsPercussion)
        {
            return EditResult.Refused("A drum track has no keyswitches.");
        }

        var current = KeyswitchMaps.Of(track);
        if (map is null ? current is null : map.SameAs(current))
        {
            return EditResult.Refused(map is null ? "The track has no keyswitch map." : "The track already has this keyswitch map.");
        }

        oldMap = current;
        KeyswitchMaps.Set(track, map);
        return EditResult.Done([]);
    }

    public void Undo(Score score) => KeyswitchMaps.Set(score.Tracks[trackIndex], oldMap);
}
