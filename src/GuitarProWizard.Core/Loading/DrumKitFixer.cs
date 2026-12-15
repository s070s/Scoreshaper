using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Older files (Guitar Pro 3-6, alphaTex, MIDI) give a drum track no drum list; each drum note then stores the id of a
/// standard drum sound. alphaTab's Guitar Pro 7 writer saves that id as a position in its standard drum list, so the
/// saved file plays other drums (a kick, id 36, came back as a bongo). Every loaded song is therefore given the standard
/// drum list, and each drum note points at its own sound's position in it, which every writer handles correctly.
/// </summary>
public static class DrumKitFixer
{
    private static readonly Lazy<List<InstrumentArticulation>> StandardKit = new(ReadStandardKit);

    /// <summary>
    /// alphaTab keeps its standard drum list (PercussionMapper.InstrumentArticulations, in the order its writer uses)
    /// internal, so it is read by name. A test checks it is found, in case a newer alphaTab renames it.
    /// </summary>
    private static List<InstrumentArticulation> ReadStandardKit()
    {
        var mapper = typeof(Score).Assembly.GetType("AlphaTab.Model.PercussionMapper")
            ?? throw new InvalidOperationException("alphaTab's standard drum list was not found.");
        var map = mapper.GetProperty("InstrumentArticulations")?.GetValue(null) as AlphaTab.Collections.IMap<string, InstrumentArticulation>;
        var kit = map?.Values().ToList() ?? throw new InvalidOperationException("alphaTab's standard drum list was not found.");
        // A Guitar Pro 7 file stores the drums grouped by kind (snare, hi-hat …); a few sounds of the standard list sit
        // apart from their group and would come back at another position, so each group is kept together.
        var kindOrder = kit.Select(drum => drum.ElementType).Distinct().ToList();
        return kit.OrderBy(drum => kindOrder.IndexOf(drum.ElementType)).ToList();
    }

    /// <summary>The standard list's drum that plays this sound number (a copy of it is the start of a new Kit map piece); null when alphaTab's list has none.</summary>
    internal static InstrumentArticulation? StandardDrumPlaying(int sound) =>
        StandardKit.Value.Find(drum => (int)drum.Id == sound && (int)drum.OutputMidiNumber == sound) ?? StandardKit.Value.Find(drum => (int)drum.OutputMidiNumber == sound);

    /// <summary>The standard list's drum with this id (the half-open hi-hat is id 92, which plays 46 like the open one); null when alphaTab's list has none.</summary>
    internal static InstrumentArticulation? StandardDrumWithId(int id) =>
        StandardKit.Value.Find(drum => (int)drum.Id == id);

    /// <summary>True when the name is one alphaTab's standard list gives its drums ("snare"), not a name somebody typed.</summary>
    internal static bool IsStandardElementType(string elementType) => StandardKit.Value.Exists(drum => drum.ElementType == elementType);

    /// <summary>The number of drums in alphaTab's standard list (for the check that it was found).</summary>
    public static int StandardKitSize => StandardKit.Value.Count;

    public static void Fix(Score score)
    {
        foreach (var track in score.Tracks.Where(track => track.IsPercussion))
        {
            if (track.PercussionArticulations.Count == 0)
            {
                GiveStandardKit(track);
            }
            else
            {
                PointSoundlessNotesAtFirstDrum(track);
            }
        }
    }

    /// <summary>
    /// A drum note without a sound in a file that has its own drum list is saved pointing at the list's first drum
    /// (that is how the Guitar Pro 7 writer stores it), so it gets that drum now and every output plays the same.
    /// </summary>
    private static void PointSoundlessNotesAtFirstDrum(Track track)
    {
        var soundless = Building.ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes)
            .Where(note => !note.IsPercussion && !note.IsStringed);
        foreach (var note in soundless)
        {
            note.PercussionArticulation = 0;
        }
    }

    /// <summary>Gives the track alphaTab's standard drum list (the one Guitar Pro uses), so its notes can name any common drum.</summary>
    internal static void GiveStandardKit(Track track)
    {
        var kit = new List<InstrumentArticulation>(StandardKit.Value);
        var positionById = new Dictionary<int, int>();
        for (int position = 0; position < kit.Count; position++)
        {
            positionById.TryAdd((int)kit[position].Id, position);
        }

        foreach (var beat in Building.ScoreFacts.AllBeats(track))
        {
            foreach (var note in beat.Notes.ToList())
            {
                int id = SoundId(note);
                if (!positionById.TryGetValue(id, out int position))
                {
                    // A sound outside the standard list gets its own entry at the end of the list.
                    kit.Add(new InstrumentArticulation { Id = id, OutputMidiNumber = id, StaffLine = kit[0].StaffLine });
                    position = kit.Count - 1;
                    positionById[id] = position;
                }

                MakeDrumNote(beat, note, position);
            }
        }

        foreach (var articulation in kit)
        {
            track.PercussionArticulations.Add(articulation);
        }
    }

    /// <summary>
    /// The drum sound a note plays: its stored sound id, or for a drum note saved like a guitar note (some Guitar Pro 5
    /// files) the fret, which holds the sound number there. A drum note with neither (some Guitar Pro 3 files) has no
    /// sound (0); it keeps that, instead of the snare the Guitar Pro 7 writer would give it.
    /// </summary>
    private static int SoundId(Note note) =>
        note.IsPercussion ? (int)note.PercussionArticulation : (int)note.RealValue;

    private static void MakeDrumNote(Beat beat, Note note, int position)
    {
        if (!note.IsStringed)
        {
            note.PercussionArticulation = position;
            return;
        }

        // The beat looks its notes up by string, so the note is taken out while it stops being a string note.
        beat.RemoveNote(note);
        note.String = -1;
        note.Fret = -1;
        note.PercussionArticulation = position;
        beat.AddNote(note);
    }
}
