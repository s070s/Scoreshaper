using AlphaTab.Model;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// One row of a drum staff in the roll: the drum sound (a General MIDI drum number), its name, the place of its drum in the track's own drum list
/// (the number a note of the track stores; -1 when the list has no such drum, and on a staff that is not a drum staff).
/// </summary>
public sealed record RollDrumRow(int Sound, string Name, int ArticulationIndex)
{
    /// <summary>The kit pieces' names made short enough for the key column, which is 48 pixels wide (the pane and the tools keep the full names).</summary>
    private static readonly Dictionary<int, string> ColumnNames = new()
    {
        [37] = "Stick",
        [39] = "Clap",
        [42] = "Hi-hat",
        [44] = "Pedal HH",
        [46] = "Open HH",
    };

    /// <summary>The name the key column shows: a short one for the kit pieces whose name would be cut, else the name.</summary>
    public string ColumnName => Name == DrumKit.NameOf(Sound) && ColumnNames.TryGetValue(Sound, out string? shorter) ? shorter : Name;
}

/// <summary>
/// The rows of a drum staff in the piano roll (FR-R01 to FR-R05, FR-R13, FR-R16, FR-R18, BR-GC13, BR-GC28): drum names instead of piano keys, in the order of the
/// Percussion pane (<see cref="DrumKit.PiecesOf"/>, the first drum, Kick, at the bottom) with the three hi-hats next to each other, then the other drums of
/// the track's own list (Guitar Pro articulations such as the ride bell, by sound number), then drums the notes use that the list lacks. The view works in
/// rows, not in pitches: a <em>slot</em> is the number of a row counted from the bottom (0 = bottom row), which is the value <see cref="RollViewport"/> uses
/// for its vertical axis while <see cref="RollViewport.DrumRows"/> is set. Build the rows again after every edit (a new hit can be on a drum the rows
/// did not show) and after the track's drum list changes.
/// </summary>
public sealed class RollDrumRows
{
    private const int DrumChannel = 9; // MIDI channel 10, counted from 0
    private const long TicksBeforeSong = 1L << 40;

    private static readonly int[] HiHats = [42, 44, 46];

    /// <summary>The General MIDI percussion map, notes 35 to 81, with its words (the base of the Kit map).</summary>
    internal static readonly Dictionary<int, string> GeneralMidiNames = new()
    {
        [35] = "Acoustic bass drum",
        [36] = "Bass drum",
        [37] = "Side stick",
        [38] = "Acoustic snare",
        [39] = "Hand clap",
        [40] = "Electric snare",
        [41] = "Low floor tom",
        [42] = "Closed hi-hat",
        [43] = "High floor tom",
        [44] = "Pedal hi-hat",
        [45] = "Low tom",
        [46] = "Open hi-hat",
        [47] = "Low-mid tom",
        [48] = "High-mid tom",
        [49] = "Crash cymbal",
        [50] = "High tom",
        [51] = "Ride cymbal",
        [52] = "Chinese cymbal",
        [53] = "Ride bell",
        [54] = "Tambourine",
        [55] = "Splash cymbal",
        [56] = "Cowbell",
        [57] = "Crash cymbal 2",
        [58] = "Vibraslap",
        [59] = "Ride cymbal 2",
        [60] = "High bongo",
        [61] = "Low bongo",
        [62] = "Mute high conga",
        [63] = "Open high conga",
        [64] = "Low conga",
        [65] = "High timbale",
        [66] = "Low timbale",
        [67] = "High agogo",
        [68] = "Low agogo",
        [69] = "Cabasa",
        [70] = "Maracas",
        [71] = "Short whistle",
        [72] = "Long whistle",
        [73] = "Short guiro",
        [74] = "Long guiro",
        [75] = "Claves",
        [76] = "High wood block",
        [77] = "Low wood block",
        [78] = "Mute cuica",
        [79] = "Open cuica",
        [80] = "Mute triangle",
        [81] = "Open triangle",
    };

    private readonly List<RollDrumRow> rowsBottomUp;

    // Which staff the rows are of and whether empty rows were left out: what the next rows of the same view keep.
    private readonly Staff staffShown;
    private readonly bool hidesEmptyRows;

    private RollDrumRows(List<RollDrumRow> rowsBottomUp, Staff staffShown, bool hidesEmptyRows)
    {
        this.rowsBottomUp = rowsBottomUp;
        this.staffShown = staffShown;
        this.hidesEmptyRows = hidesEmptyRows;
    }

    /// <summary>The rows from the bottom one up (slot 0 first).</summary>
    public IReadOnlyList<RollDrumRow> Rows => rowsBottomUp;

    public int Count => rowsBottomUp.Count;

    /// <summary>True when the roll shows the staff as drum rows: a drum staff, or a staff of a track on MIDI channel 10 that is not marked as drums (BR-GC28).</summary>
    public static bool IsDrumView(Staff staff) => staff.IsPercussion || staff.Track.PlaybackInfo.PrimaryChannel == DrumChannel;

    /// <summary>The hi-hat edge numbers a drum track takes as its hi-hat: those its own drum list has no drum for. None on any other track.</summary>
    public static HiHatEdgeKeys EdgeKeysOf(Staff staff)
    {
        if (!IsDrumView(staff))
        {
            return default;
        }

        var own = staff.Track.PercussionArticulations.Select(articulation => (int)articulation.OutputMidiNumber).ToHashSet();
        return new HiHatEdgeKeys(!own.Contains(HiHatEdgeKeys.ClosedEdge), !own.Contains(HiHatEdgeKeys.OpenEdge));
    }

    /// <summary>
    /// The rows of the staff for the notes of the model. With <paramref name="hideEmptyRows"/> only the drums with a hit in any voice are listed (FR-R02, FR-R16),
    /// unless it has none; else the whole kit is, so a hit can be put on any drum. <paramref name="before"/> are the rows shown until now: while empty rows
    /// stay hidden, a row of the same staff does not go away under the mouse when its last hit is taken off.
    /// </summary>
    public static RollDrumRows Build(Staff staff, RollModel model, bool hideEmptyRows = false, RollDrumRows? before = null)
    {
        // The roll shows every voice, so a drum that only another voice hits keeps its row.
        var hits = model.NotesIn(-TicksBeforeSong, model.Time.SongEnd + 1, int.MinValue, int.MaxValue).ToList();
        var usedSounds = hits.Select(note => note.Pitch).ToHashSet();
        var kit = KitSounds(staff);
        bool keepsRows = hideEmptyRows && before is { hidesEmptyRows: true } && before.staffShown == staff;
        IEnumerable<int> keptSounds = keepsRows ? before!.rowsBottomUp.Select(row => row.Sound) : [];
        var wantedSounds = usedSounds.Union(keptSounds).ToHashSet();
        var unlisted = wantedSounds.Except(kit).Order();
        var allSounds = GroupHiHats([.. kit.Concat(unlisted)]);
        var shownSounds = hideEmptyRows && wantedSounds.Count > 0 ? allSounds.Where(wantedSounds.Contains).ToList() : allSounds;
        var rows = shownSounds.Select(sound => new RollDrumRow(sound, DrumKit.NameOf(staff, sound), staff.IsPercussion ? DrumKit.IndexOf(staff, sound) : -1));
        return new RollDrumRows([.. rows], staff, hideEmptyRows);
    }

    /// <summary>The name of a drum: the Percussion pane's word when the pane has it ("Kick"), else its General MIDI name, else "Drum 31".</summary>
    public static string NameOf(int sound) =>
        EuclidTool.DrumSounds.Any(entry => entry.Sound == sound) ? DrumKit.NameOf(sound) : GeneralMidiNames.GetValueOrDefault(sound) ?? DrumKit.NameOf(sound);

    /// <summary>The row of the drum counted from the bottom (0 = bottom row), or null when the rows have no such drum.</summary>
    public int? SlotOf(int sound)
    {
        int index = rowsBottomUp.FindIndex(row => row.Sound == sound);
        return index < 0 ? null : index;
    }

    /// <summary>The drum of the row counted from the bottom, or null when there is no such row.</summary>
    public int? SoundAtSlot(int slot) => slot >= 0 && slot < Count ? rowsBottomUp[slot].Sound : null;

    public RollDrumRow? RowOf(int sound) => rowsBottomUp.Find(row => row.Sound == sound);

    /// <summary>The sounds of the rows from slot <paramref name="lowSlot"/> to slot <paramref name="highSlot"/>, ends included (what a box over those rows covers).</summary>
    public IReadOnlyList<int> SoundsBetween(int lowSlot, int highSlot)
    {
        int first = Math.Max(lowSlot, 0);
        int last = Math.Min(highSlot, Count - 1);
        return [.. Enumerable.Range(first, Math.Max(0, last - first + 1)).Select(slot => rowsBottomUp[slot].Sound)];
    }

    /// <summary>The kit of the staff in row order: the pane's drums, then the other drums of the track's own list. A staff that is no drum staff has the whole pane.</summary>
    private static List<int> KitSounds(Staff staff)
    {
        var pane = staff.IsPercussion ? DrumKit.PiecesOf(staff).Select(piece => piece.Sound).ToList() : [.. EuclidTool.DrumSounds.Select(entry => entry.Sound)];
        var others = staff.Track.PercussionArticulations.Select(articulation => (int)articulation.OutputMidiNumber).Where(sound => !pane.Contains(sound)).Distinct().Order();
        return [.. pane.Concat(others)];
    }

    /// <summary>The hi-hat sounds of a list move next to the first of them (FR-R13), keeping their order.</summary>
    private static List<int> GroupHiHats(List<int> sounds)
    {
        int first = sounds.FindIndex(HiHats.Contains);
        if (first < 0)
        {
            return sounds;
        }

        var result = sounds.Where(sound => !HiHats.Contains(sound)).ToList();
        result.InsertRange(first, sounds.Where(HiHats.Contains));
        return result;
    }
}
