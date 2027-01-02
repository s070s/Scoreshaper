using System.Runtime.CompilerServices;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Older files (Guitar Pro 3-6, alphaTex, MIDI) give a drum track no drum list; each drum note then stores the id of a
/// standard drum sound. alphaTab's Guitar Pro 7 writer saves that id as a position in its standard drum list, so the
/// saved file plays other drums (a kick, id 36, came back as a bongo). Every loaded song is therefore given the standard
/// drum list, and each drum note points at its own sound's position in it, which every writer handles correctly.
/// A track that only lies on the drum channel (MIDI channel 10), without the drum mark, is made a drum track first.
/// </summary>
public static class DrumKitFixer
{
    private static readonly Lazy<List<InstrumentArticulation>> StandardKit = new(ReadStandardKit);

    // What the last repair of a song left out, for the sentences about the opened song.
    private static readonly ConditionalWeakTable<Score, string> LeftOut = [];

    private const int DrumChannel = 9;

    // The number alphaTab marks on a drum track that names no instrument, and the path its writer gives a sound of the standard kit.
    private const int UnnamedDrumMark = 25;
    private const string UnnamedDrumMarkText = "25";
    private const string StandardKitPath = "Midi/0";

    // The drum numbers of the bell of the ride cymbal and of the second ride cymbal's bell.
    private const int RideBell = 53;
    private const int SecondRideBell = 127;

    // alphaTab gives entry k of an old file's (.gp3, .gp4, .gp5) channel table the first channel 2 x k, so the file's channel 10
    // arrives as first channel 18 and second channel 9. A lower first channel with a second of 9 is a normal fifth track.
    private const int FirstChannelOfOldChannelTen = 18;

    // Old files write these drum numbers for other sounds; alphaTab changes them for marked drum tracks only.
    private static readonly Dictionary<int, int> OldDrumNumbers = new() { [27] = 42, [28] = 60, [29] = 29, [30] = 30, [32] = 31 };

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

    /// <summary>
    /// True when alphaTab's standard list gives this name ("Snare") to a drum with this number, as MIDI number or as id (some files use the ids as
    /// numbers). The same word on another number is a name somebody kept on purpose.
    /// </summary>
    internal static bool IsStandardName(string elementType, int number) =>
        StandardKit.Value.Exists(drum => drum.ElementType == elementType && ((int)drum.OutputMidiNumber == number || (int)drum.Id == number));

    /// <summary>The number of drums in alphaTab's standard list (for the check that it was found).</summary>
    public static int StandardKitSize => StandardKit.Value.Count;

    public static IEnumerable<string> WarningsFor(Score score) => LeftOut.TryGetValue(score, out string? warning) ? [warning] : [];

    /// <param name="fileBytes">The file the song was read from; null for a song that needs no repair of a file kind.</param>
    public static void Fix(Score score, byte[]? fileBytes = null)
    {
        // Before a kit is given, while the notes still hold the drum numbers.
        if (fileBytes is not null && (FileSignatures.IsPackedGpx(fileBytes) || FileSignatures.StartsWith(fileBytes, "BCFS")))
        {
            GiveRideBellsTheirNumber(score);
        }

        foreach (var track in score.Tracks.Where(IsUnmarkedDrumTrack))
        {
            MakeDrumTrack(track);
        }

        bool isGuitarPro6To8 = fileBytes is not null && FileSignatures.IsGuitarPro6To8(fileBytes);
        int leftOut = 0;
        foreach (var track in score.Tracks.Where(track => track.IsPercussion))
        {
            if (track.PercussionArticulations.Count == 0)
            {
                GiveStandardKit(track);
            }
            else
            {
                GiveMissingHeads(track);
                if (isGuitarPro6To8)
                {
                    leftOut += TakeOutSoundlessNotes(track);
                }
                else
                {
                    PointSoundlessNotesAtFirstDrum(track);
                }
            }

            TieHitsToTheirOwnDrum(track);
        }

        if (leftOut > 0)
        {
            string notes = leftOut == 1 ? "1 drum note that names no drum was" : $"{leftOut} drum notes that name no drum were";
            LeftOut.AddOrUpdate(score, $"{notes} left out; such a note makes no sound.");
        }

        if (fileBytes is not null)
        {
            ReadTheFirstDrumMark(score, fileBytes);
        }
    }

    /// <summary>The standard kit as the track's sound and as its first sound mark, so no other number reaches the drum channel.</summary>
    internal static void UseStandardKit(Track track)
    {
        track.PlaybackInfo.Program = 0;
        foreach (var mark in SetInstrumentCommand.FirstSounds(track))
        {
            mark.Value = 0;
        }
    }

    // A first sound 25 is either the TR-808 kit or alphaTab's mark, which earlier versions saved with a drum song. The path of that sound
    // tells them apart: the mark still names the standard kit. A real TR-808 kit is given back to the track, so the next save names it too.
    private static void ReadTheFirstDrumMark(Score score, byte[] fileBytes)
    {
        bool mayHoldTheMark = score.Tracks.Any(track => track.IsPercussion
            && SetInstrumentCommand.FirstSounds(track).Any(mark => (int)mark.Value == UnnamedDrumMark));
        if (!mayHoldTheMark || ScoreText.Of(fileBytes) is not { } scoreText)
        {
            return;
        }

        // The file has one Track element for each track of the song, in the same order.
        var elements = GpifPlayingTimesFixer.RootOf(scoreText)?.Element("Tracks")?.Elements("Track").ToList() ?? [];
        foreach (var (track, element) in score.Tracks.Zip(elements))
        {
            var first = element.Element("Sounds")?.Element("Sound");
            if (!track.IsPercussion || first?.Element("MIDI")?.Element("Program")?.Value != UnnamedDrumMarkText)
            {
                continue;
            }

            if (first.Element("Path")?.Value == StandardKitPath)
            {
                UseStandardKit(track);
            }
            else
            {
                track.PlaybackInfo.Program = UnnamedDrumMark;
            }
        }
    }

    // alphaTab's table for Guitar Pro 6 gives the bell of its one ride cymbal the number of the second ride cymbal's bell.
    private static void GiveRideBellsTheirNumber(Score score)
    {
        var hits = score.Tracks.Where(track => track.PercussionArticulations.Count == 0)
            .SelectMany(DrumStaffBeats).SelectMany(beat => beat.Notes)
            .Where(note => note.PercussionArticulation == SecondRideBell);
        foreach (var note in hits)
        {
            note.PercussionArticulation = RideBell;
        }
    }

    internal static bool IsUnmarkedDrumTrack(Track track)
    {
        var info = track.PlaybackInfo;
        bool isOldChannelTen = (int)info.SecondaryChannel == DrumChannel && info.PrimaryChannel >= FirstChannelOfOldChannelTen;
        return !track.IsPercussion && ((int)info.PrimaryChannel == DrumChannel || isOldChannelTen);
    }

    /// <summary>Turns the track into what alphaTab makes of a marked drum track.</summary>
    private static void MakeDrumTrack(Track track)
    {
        foreach (var staff in track.Staves)
        {
            staff.IsPercussion = true;
        }

        // Before the tuning goes, because the sounding number of a string note needs it.
        GiveStandardKit(track);
        foreach (var staff in track.Staves)
        {
            staff.StringTuning = new Tuning("", new List<double>(), false);
            staff.ShowTablature = false;
            staff.ShowStandardNotation = true;
            staff.DisplayTranspositionPitch = 0;
            foreach (var bar in staff.Bars)
            {
                bar.Clef = Clef.Neutral;
            }
        }

        UseStandardKit(track);
        track.PlaybackInfo.PrimaryChannel = DrumChannel;
        track.PlaybackInfo.SecondaryChannel = DrumChannel;
    }

    /// <summary>
    /// The drum list of a MusicXML file holds only sound numbers and places: its drums have no note head, so nothing would
    /// be drawn. Such a drum becomes the standard drum for its sound, on the file's own staff line.
    /// </summary>
    private static void GiveMissingHeads(Track track)
    {
        foreach (var drum in track.PercussionArticulations.Where(drum => drum.NoteHeadDefault == MusicFontSymbol.None))
        {
            var standard = StandardDrumPlaying((int)drum.OutputMidiNumber);
            if (standard is null)
            {
                KitMap.SetHead(drum, KitHead.Normal);
                continue;
            }

            (drum.NoteHeadDefault, drum.NoteHeadHalf, drum.NoteHeadWhole) = (standard.NoteHeadDefault, standard.NoteHeadHalf, standard.NoteHeadWhole);
            (drum.TechniqueSymbol, drum.TechniqueSymbolPlacement) = (standard.TechniqueSymbol, standard.TechniqueSymbolPlacement);
            (drum.ElementType, drum.Id) = (standard.ElementType, standard.Id);
        }
    }

    /// <summary>
    /// A drum note of a Guitar Pro 6 to 8 file that names no drum is silent: it goes, and a beat without another note is a rest.
    /// alphaTab's writer would store it as the list's first drum, a snare. Returns how many notes went.
    /// </summary>
    private static int TakeOutSoundlessNotes(Track track)
    {
        var soundless = SoundlessNotes(track).ToList();
        if (soundless.Count == 0)
        {
            return 0;
        }

        var beats = soundless.Select(note => note.Beat).Distinct().ToList();
        var bars = beats.Select(beat => beat.Voice.Bar).Distinct().ToList();
        foreach (var note in soundless)
        {
            Untie(note);
            note.Beat.RemoveNote(note);
        }

        EmptyGraceBeats.Drop(beats);
        BarRules.Finish(bars);
        return soundless.Count;
    }

    private static void Untie(Note note)
    {
        if (note.TieOrigin is { } origin)
        {
            origin.TieDestination = null;
        }

        if (note.TieDestination is { } destination)
        {
            destination.TieOrigin = null;
            destination.IsTieDestination = false;
        }
    }

    private static IEnumerable<Note> SoundlessNotes(Track track) => DrumStaffBeats(track).SelectMany(beat => beat.Notes)
        .Where(note => !note.IsPercussion && !note.IsStringed);

    /// <summary>
    /// A drum note without a sound in a file that has its own drum list is saved pointing at the list's first drum
    /// (that is how the Guitar Pro 7 writer stores it), so it gets that drum now and every output plays the same.
    /// </summary>
    private static void PointSoundlessNotesAtFirstDrum(Track track)
    {
        foreach (var note in SoundlessNotes(track))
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

        foreach (var beat in DrumStaffBeats(track))
        {
            foreach (var note in beat.Notes.ToList())
            {
                MakeDrumNote(beat, note, PlaceInKit(note, kit, positionById));
            }
        }

        foreach (var articulation in kit)
        {
            track.PercussionArticulations.Add(articulation);
        }
    }

    /// <summary>
    /// A held hit goes on from the hit of its own drum, where the beat before it (or the one it is tied to) has one: alphaTab links drums by the place in the
    /// chord, in every kind of file, and that can be another drum or a beat further back. Every later change of the bar links by the drum, so the song would
    /// not come back exactly after an undo.
    /// </summary>
    private static void TieHitsToTheirOwnDrum(Track track)
    {
        var heldHits = DrumStaffBeats(track).SelectMany(beat => beat.Notes).Where(note => note.IsTieDestination).ToList();
        foreach (var note in heldHits)
        {
            var start = note.TieOrigin;
            var ownDrum = HitOf(note.PercussionArticulation, BarRules.BeatBefore(note.Beat)) ?? HitOf(note.PercussionArticulation, start?.Beat);
            if (ownDrum is null || ownDrum == start)
            {
                continue;
            }

            if (start is not null && start.TieDestination == note)
            {
                start.TieDestination = null;
            }

            note.TieOrigin = ownDrum;
            ownDrum.TieDestination = note;
        }

        // Two held hits can have had the same start: where one of them got its own, the start still goes on to the other.
        foreach (var note in heldHits.Where(note => note.TieOrigin is not null))
        {
            note.TieOrigin!.TieDestination ??= note;
            OpenedDrumTies.Remember(note, note.TieOrigin);
        }
    }

    private static Note? HitOf(double drum, Beat? beat) => beat?.Notes.FirstOrDefault(hit => hit.PercussionArticulation == drum);

    /// <summary>The place in the drum list of the drum this note plays.</summary>
    private static int PlaceInKit(Note note, List<InstrumentArticulation> kit, Dictionary<int, int> positionById)
    {
        int id = SoundId(note);
        // Guitar Pro 3 to 5 store a held hit with the drum number 0, so it takes the drum of the hit it is tied to, which has its place
        // already (the beats are walked in song order). alphaTab links the two by their place in the chord, because the string is no
        // longer known after reading: in a chord that can be another drum of the same beat. A held hit with a number keeps its own.
        if (id == 0 && note.IsTieDestination && note.TieOrigin is { } start)
        {
            return (int)start.PercussionArticulation;
        }

        if (positionById.TryGetValue(id, out int position))
        {
            return position;
        }

        // A sound outside the standard list gets its own entry at the end of the list.
        var unlisted = new InstrumentArticulation { Id = id, OutputMidiNumber = id, StaffLine = kit[0].StaffLine };
        KitMap.SetHead(unlisted, KitHead.Normal);
        kit.Add(unlisted);
        positionById[id] = kit.Count - 1;
        return kit.Count - 1;
    }

    /// <summary>The beats of the drum staves: a part can have a normal staff beside them, whose notes keep their pitches.</summary>
    private static IEnumerable<Beat> DrumStaffBeats(Track track) => track.Staves.Where(staff => staff.IsPercussion)
        .SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);

    /// <summary>
    /// The drum sound a note plays: its stored sound id, or for a drum note saved like a guitar note (some Guitar Pro 5
    /// files) the fret, which holds the sound number there. A drum note with neither (some Guitar Pro 3 files) has no
    /// sound (0); it keeps that, instead of the snare the Guitar Pro 7 writer would give it.
    /// </summary>
    private static int SoundId(Note note)
    {
        if (note.IsPercussion)
        {
            return (int)note.PercussionArticulation;
        }

        int number = (int)note.RealValue;
        return note.IsStringed ? OldDrumNumbers.GetValueOrDefault(number, number) : number;
    }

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
