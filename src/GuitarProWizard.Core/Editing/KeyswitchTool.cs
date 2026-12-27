namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Keyswitch tool: a map from playing techniques to the MIDI notes a sample library uses as keyswitches (typed as "Palm mute=C1, Staccato=D1",
/// or a saved map), and the lead time before the note. "Add" gives the selected notes of the cursor's track the keyswitch of their technique and makes the map the track's;
/// a MIDI save and a drag then write the keyswitch note just before the note, a Guitar Pro save keeps only the technique marking (<see cref="SetKeyswitchesCommand"/>).
/// The same dialog removes keyswitches, only sets the track's map, and saves, renames and deletes named maps (<see cref="KeyswitchMapStore"/>).
/// </summary>
public static class KeyswitchTool
{
    /// <summary>The group of the instrument setup tools in the Tools menus.</summary>
    public const string Group = TuningTool.Group;

    private const string ActionKey = "keyswitchAction";
    private const string MapKey = "map";
    private const string LeadKey = "lead";
    private const string NameKey = "mapName";
    private const string NewNameKey = "newName";
    private const string AddKeyswitches = "Add keyswitches";
    private const string RemoveKeyswitches = "Remove keyswitches";
    private const string SetMapOnly = "Only set the track's map";
    private const string LoadMap = "Add with the saved map";
    private const string SaveMap = "Save the map";
    private const string RenameMap = "Rename the saved map";
    private const string DeleteMap = "Delete the saved map";

    private static KeyswitchMapStore? store;

    /// <summary>The saved maps. Tests give it a folder of their own.</summary>
    public static KeyswitchMapStore Store
    {
        get => store ??= new KeyswitchMapStore();
        set => store = value;
    }

    /// <summary>The saved maps for the dialog's buttons: Load puts a map and its lead time in the rows, Save keeps the typed map.</summary>
    public static ISavedToolItems Saved { get; } = new SavedToolItems(
        "map",
        () => Store.Names,
        [NameKey, NewNameKey],
        (name, values) => Store.Find(name) is { } map
            ? (values.With(MapKey, map.Text).With(LeadKey, map.LeadTicks.ToString(System.Globalization.CultureInfo.InvariantCulture)), "")
            : (values, $"There is no saved map called {name.Trim()}."),
        SaveTyped,
        (name, newName) => Store.Rename(name, newName),
        name => Store.Delete(name));

    /// <summary>The settings of the Keyswitch dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(ActionKey, "Action", AddKeyswitches, AddKeyswitches, RemoveKeyswitches, SetMapOnly).WithKeys("add", "remove", "set-map-only"),
        ToolField.NamedNotes(MapKey, "Map", "", [.. KeyswitchMap.Techniques.Select(entry => entry.Words)], CheckMap).Explained("Check a technique and pick its keyswitch note. With no technique checked the track's own map is used. Tick Normal too, so that the instrument goes back to its usual sound.").ShownOnlyWhen(ActionKey, AddKeyswitches, SetMapOnly),
        ToolField.Number(LeadKey, "Lead time (ticks)", KeyswitchMap.DefaultLeadTicks, KeyswitchMap.ShortestLeadTicks, KeyswitchMap.LongestLeadTicks).Explained("The number of ticks before the note; " + RollEditTools.TickScale + ".").ShownOnlyWhen(ActionKey, AddKeyswitches, SetMapOnly),
        ToolField.Text(NameKey, "Saved map name", ""),
        ToolField.Text(NewNameKey, "New name", "").Explained("Type a name here only to rename the saved item."),
    ];

    /// <summary>A track with a map of its own opens with it and its lead time; another one with the last map, as one library often serves several tracks.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen) =>
        KeyswitchMaps.Of(screen.Score.Tracks[screen.ActiveTrack]) is { } map
            ? [(MapKey, map.Text), (LeadKey, map.LeadTicks.ToString(System.Globalization.CultureInfo.InvariantCulture))]
            : [];

    /// <summary>Does what the action says on the selected notes of the cursor's track, as one undo step (saving, renaming and deleting a saved map change no note).</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        string action = values.Text(ActionKey);
        string name = values.Text(NameKey);
        if (action is RenameMap or DeleteMap)
        {
            string problem = action == RenameMap ? Store.Rename(name, values.Text(NewNameKey)) : Store.Delete(name);
            return problem.Length > 0 ? EditResult.Refused(problem) : EditResult.Done([]);
        }

        int track = screen.ActiveTrack;
        var map = action == RemoveKeyswitches ? null : MapOf(screen, values, out _);
        if (action != RemoveKeyswitches && map is null)
        {
            return EditResult.Refused(MapProblem(screen, values));
        }

        return action switch
        {
            SaveMap => SaveResult(name, map!),
            SetMapOnly => screen.Apply(new SetKeyswitchMapCommand(track, map)),
            _ => screen.Apply(new SetKeyswitchesCommand(track, screen.Selection.Items, map)),
        };
    }

    /// <summary>The sentence under the settings: how many selected notes get a keyswitch, or what the action does.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string action = values.Text(ActionKey);
        bool changesTheTrack = action is not (SaveMap or RenameMap or DeleteMap);
        if (changesTheTrack && screen.Score.Tracks[screen.ActiveTrack].IsPercussion)
        {
            return action == SetMapOnly ? SetKeyswitchMapCommand.DrumTrackRefusal : SetKeyswitchesCommand.DrumTrackRefusal;
        }

        if (action is RenameMap or DeleteMap or SaveMap or SetMapOnly)
        {
            return action switch
            {
                SaveMap => $"The map is saved as {values.Text(NameKey).Trim()}; the song is not changed.",
                SetMapOnly => "The map becomes the track's map; the notes are not changed.",
                _ => $"The saved map {values.Text(NameKey).Trim()} is {(action == RenameMap ? "renamed" : "deleted")}; the song is not changed.",
            };
        }

        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var selected);
        var notes = selected.Where(note => (int)note.Beat.Voice.Bar.Staff.Track.Index == screen.ActiveTrack).ToList();
        if (problem.Length > 0)
        {
            return problem;
        }

        if (action == RemoveKeyswitches)
        {
            int marked = notes.Count(note => NotePerformances.Get(note)?.Keyswitch is not null);
            return $"{marked} {(marked == 1 ? "note loses its keyswitch" : "notes lose their keyswitch")}.";
        }

        var map = MapOf(screen, values, out _);
        if (map is null)
        {
            return MapProblem(screen, values);
        }

        int given = notes.Count(note => !note.IsTieDestination && map.PitchFor(note) is not null);
        return $"{given} {(given == 1 ? "note gets a keyswitch" : "notes get a keyswitch")} {map.LeadTicks} ticks before the note ({RollEditTools.TickScale}).";
    }

    private static string SaveTyped(string name, ToolValues values)
    {
        string typed = values.Text(MapKey).Trim();
        if (typed.Length == 0)
        {
            return "Check a technique under Map first, then save.";
        }

        return KeyswitchMap.TryParse(typed, values.Int(LeadKey), out var map, out string error) ? Store.Save(name, map) : error;
    }

    private static EditResult SaveResult(string name, KeyswitchMap map)
    {
        string problem = Store.Save(name, map);
        return problem.Length > 0 ? EditResult.Refused(problem) : EditResult.Done([]);
    }

    /// <summary>The map the settings name: the saved one (load), the typed one with the lead time, or the track's own with the lead time; null when there is none.</summary>
    private static KeyswitchMap? MapOf(EditorScreen screen, ToolValues values, out string problem)
    {
        problem = "";
        if (values.Text(ActionKey) == LoadMap)
        {
            return Store.Find(values.Text(NameKey));
        }

        string typed = values.Text(MapKey).Trim();
        string text = typed.Length > 0 ? typed : KeyswitchMaps.Of(screen.Score.Tracks[screen.ActiveTrack])?.Text ?? "";
        bool isGood = KeyswitchMap.TryParse(text, values.Int(LeadKey), out var map, out problem);
        return isGood && map.Entries.Count > 0 ? map : null;
    }

    /// <summary>Why there is no map: no saved map of that name, a typed map that is wrong, or no map at all.</summary>
    private static string MapProblem(EditorScreen screen, ToolValues values)
    {
        if (values.Text(ActionKey) == LoadMap)
        {
            return $"There is no saved map called {values.Text(NameKey).Trim()}.";
        }

        string typed = values.Text(MapKey).Trim();
        string text = typed.Length > 0 ? typed : KeyswitchMaps.Of(screen.Score.Tracks[screen.ActiveTrack])?.Text ?? "";
        bool isGood = KeyswitchMap.TryParse(text, values.Int(LeadKey), out _, out string error);
        return isGood ? "Check a technique under Map and pick its keyswitch note: the track has no map yet." : error;
    }

    private static string CheckMap(string text) => KeyswitchMap.TryParse(text, KeyswitchMap.DefaultLeadTicks, out _, out string error) ? "" : error;
}
