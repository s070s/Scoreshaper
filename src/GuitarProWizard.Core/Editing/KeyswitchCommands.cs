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

/// <summary>
/// Gives the selected notes of one track the keyswitch their technique has in a map (the first technique of the map that the note has), and makes that the
/// track's map (so its lead time is the one the MIDI writer uses); a note with no technique of the map, and a tied note (it plays no note of its own), is left
/// as it is. With no map it takes the keyswitch off the selected notes instead. The keyswitch is a MIDI-only value of the note (<see cref="NotePerformances"/>):
/// a MIDI save and a drag write it exactly, just before the note; a Guitar Pro save keeps only the technique marking. Undo puts the notes' values and the map back.
/// </summary>
public sealed class SetKeyswitchesCommand(int trackIndex, IReadOnlyList<SelectedItem> items, KeyswitchMap? map) : IEditCommand
{
    private readonly List<(Note Note, NotePerformance? Before)> changed = [];
    private KeyswitchMap? oldMap;

    public string Description => map is null ? "Remove keyswitches" : "Add keyswitches";

    public EditResult Apply(Score score)
    {
        if (trackIndex < 0 || trackIndex >= score.Tracks.Count || score.Tracks[trackIndex].IsPercussion)
        {
            return EditResult.Refused("A keyswitch goes on the notes of a pitched track.");
        }

        var track = score.Tracks[trackIndex];
        string problem = VelocityNotes.Collect(score, items, out var selected);
        var notes = selected.Where(note => note.Beat.Voice.Bar.Staff.Track == track).ToList();
        if (problem.Length == 0 && notes.Count == 0)
        {
            problem = $"Select notes of the track {track.Name}.";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        changed.Clear();
        foreach (var note in notes)
        {
            int? pitch = map is null ? null : note.IsTieDestination ? null : map.PitchFor(note);
            int? current = NotePerformances.Get(note)?.Keyswitch;
            // A "Normal" switch of an earlier run would now contradict the switch of another note of the chord.
            bool isOutdatedNormal = map is not null && pitch is null && !note.IsTieDestination && current is not null && current == map.NormalPitch;
            bool isChange = map is null ? current is not null : isOutdatedNormal || (pitch is not null && current != pitch);
            if (isChange)
            {
                var before = NotePerformances.Get(note);
                changed.Add((note, before));
                NotePerformances.Set(note, (before ?? new NotePerformance()) with { Keyswitch = pitch });
            }
        }

        if (changed.Count == 0)
        {
            return EditResult.Refused(map is null ? "No selected note has a keyswitch." : "No selected note has a technique that the map gives a keyswitch.");
        }

        oldMap = KeyswitchMaps.Of(track);
        if (map is not null)
        {
            KeyswitchMaps.Set(track, map);
        }

        return EditResult.Done([.. changed.Select(entry => (int)entry.Note.Beat.Voice.Bar.Index).Distinct().Order()]);
    }

    public void Undo(Score score)
    {
        foreach (var (note, before) in changed)
        {
            NotePerformances.Set(note, before);
        }

        KeyswitchMaps.Set(score.Tracks[trackIndex], oldMap);
    }
}
