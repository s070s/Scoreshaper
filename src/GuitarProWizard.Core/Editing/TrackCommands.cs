using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The steps the track commands share. A track is found by its index, which is also its place in the list (and the
/// track index of a BeatPosition), so every change of the list numbers the tracks again. Delete and reorder keep the
/// same Track objects, so undo puts back exactly what was there.
/// </summary>
internal static class TrackLayout
{
    private const string NoSuchTrack = "There is no such track in this song.";
    private const string DrumTrack = "A drum track has no strings, tuning or sound to change.";
    internal const int PercussionChannel = 9;
    private const int GuitarStrings = 6;
    private const int BassStrings = 4;
    internal const int LastChannel = 15;
    private const int OctaveSemitones = MusicLimits.SemitonesPerOctave;

    public static string CheckTrack(Score score, int index) => index >= 0 && index < score.Tracks.Count ? "" : NoSuchTrack;

    /// <summary>"" for a track whose pitches and strings can be changed; a drum track has none, though its hits can be edited.</summary>
    public static string CheckPitched(Score score, int index)
    {
        string problem = CheckTrack(score, index);
        if (problem.Length == 0 && score.Tracks[index].Staves.Any(staff => staff.IsPercussion))
        {
            return DrumTrack;
        }

        return problem;
    }

    /// <summary>Makes these tracks, in this order, the song's track list (alphaTab's AddTrack numbers them).</summary>
    public static void SetOrder(Score score, IEnumerable<Track> tracks)
    {
        var ordered = tracks.ToList();
        score.Tracks.Clear();
        ordered.ForEach(score.AddTrack);
    }

    /// <summary>"" when the sound is a General MIDI program of the family, else why not.</summary>
    public static string CheckSound(InstrumentFamily family, int program)
    {
        if (family == InstrumentFamily.Drums)
        {
            return "";
        }

        bool inFamily = program >= MusicLimits.LowestMidiNumber && program <= MusicLimits.HighestMidiNumber
            && InstrumentFamilies.OfProgram(program) == family;
        return inFamily ? "" : $"Sound {program} is not a {family} sound.";
    }

    /// <summary>"" when every note of the track is inside the range, else the first note that is not.</summary>
    public static string CheckRange(Track track, PitchRange range)
    {
        var note = FirstOutside(track, range);
        return note is null
            ? ""
            : $"Bar {note.Beat.Voice.Bar.Index + 1}: {NoteNames.ToName((int)note.RealValue)} is outside the range of the new sound ({range.Words}).";
    }

    /// <summary>The first note of the track that is outside the range; null when every note is inside.</summary>
    public static Note? FirstOutside(Track track, PitchRange range) =>
        // A muted hit has no pitch, so no range can refuse it (the red range marks leave it out too).
        ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes).FirstOrDefault(note => !note.IsDead && !range.Contains((int)note.RealValue));

    /// <summary>The display shift for standard notation: guitar and bass are written an octave above they sound (as Guitar Pro files hold it).</summary>
    public static double DisplayShift(int program) =>
        InstrumentFamilies.OfProgram(program) is InstrumentFamily.Guitars or InstrumentFamily.Bass ? -OctaveSemitones : 0;

    /// <summary>
    /// True when the staff is written as the hand's shapes at the capo: the capo is on fret 1 to 11 and the written shift is that fret and whole octaves (Written
    /// pitch 9 on a guitar with the capo on fret 3).
    /// </summary>
    public static bool ShowsShapes(Staff staff) =>
        staff.Capo > 0 && staff.Capo < OctaveSemitones && (staff.DisplayTranspositionPitch - staff.Capo) % OctaveSemitones == 0;

    /// <summary>
    /// The written shift of the staff under another sound. It follows the sound only while it is the usual one of the old sound (also with the capo on top, for a
    /// staff that shows the shapes of the hand); an octave chosen for the instrument or with Written pitch stays.
    /// </summary>
    public static double ShiftUnder(Staff staff, int oldProgram, int newProgram)
    {
        double overUsual = staff.DisplayTranspositionPitch - DisplayShift(oldProgram);
        // Without a capo only the first case can be true: capo 0 is the usual writing, not shapes.
        bool isUsual = overUsual == 0 || (ShowsShapes(staff) && overUsual == staff.Capo);
        return isUsual ? DisplayShift(newProgram) + overUsual : staff.DisplayTranspositionPitch;
    }

    /// <summary>
    /// A tuning's name depends on the instrument ("Standard" for a guitar is another set of strings than for a bass) and is stored with the strings. Call after a
    /// change of sound: a name the app itself gives these strings for the old sound is worked out again, any other name stays. Returns the old tunings, for Undo.
    /// </summary>
    public static List<(Staff Staff, Tuning Tuning)> RenameTunings(Track track, bool wasBass)
    {
        var renamed = new List<(Staff Staff, Tuning Tuning)>();
        foreach (var staff in track.Staves.Where(staff => staff.IsStringed))
        {
            var old = staff.StringTuning;
            var lowToHigh = Tunings.LowToHigh(staff);
            string name = Tunings.NameOf(lowToHigh, Tunings.IsBass(track));
            if (old.Name != Tunings.NameOf(lowToHigh, wasBass) || old.Name == name)
            {
                continue;
            }

            renamed.Add((staff, old));
            staff.StringTuning = new Tuning(name, [.. old.Tunings], name == "Standard");
        }

        return renamed;
    }

    /// <summary>The first two MIDI channels no track uses (never the drum channel), the one channel twice when only one is left, or null when none is.</summary>
    public static (int Primary, int Secondary)? FreeChannels(Score score)
    {
        var used = score.Tracks.SelectMany(track => new[] { (int)track.PlaybackInfo.PrimaryChannel, (int)track.PlaybackInfo.SecondaryChannel }).ToHashSet();
        var free = Enumerable.Range(0, LastChannel + 1).Where(channel => channel != PercussionChannel && !used.Contains(channel)).Take(2).ToList();
        return free.Count == 0 ? null : (free[0], free[^1]);
    }

    /// <summary>Six guitar strings in standard tuning, or four bass strings.</summary>
    public static Tuning UsualTuning(InstrumentFamily family) => Tuning.GetDefaultTuningFor(family == InstrumentFamily.Bass ? BassStrings : GuitarStrings)!;

    /// <summary>The MIDI channels of a new track: a drum track plays on the drum channel, any other on free channels (see <see cref="FreeChannels"/>).</summary>
    public static (int Primary, int Secondary)? ChannelsFor(Score score, InstrumentFamily family) =>
        family == InstrumentFamily.Drums ? (PercussionChannel, PercussionChannel) : FreeChannels(score);

    /// <summary>A new track with whole-bar places in every bar; <paramref name="lowToHigh"/> tunes a guitar or bass (its usual tuning when null) and gives strings to any other family.</summary>
    public static Track NewTrack(Score score, InstrumentFamily family, int program, string name, (int Primary, int Secondary) channels, IReadOnlyList<int>? lowToHigh = null)
    {
        bool isDrums = family == InstrumentFamily.Drums;
        var track = new Track { Name = name, ShortName = ShortNameOf(name) };
        // All drum tracks share one channel, where the last sound number wins: a new one takes the kit the song has.
        track.PlaybackInfo.Program = isDrums ? score.Tracks.FirstOrDefault(other => other.IsPercussion)?.PlaybackInfo.Program ?? 0 : program;
        track.PlaybackInfo.PrimaryChannel = channels.Primary;
        track.PlaybackInfo.SecondaryChannel = channels.Secondary;
        var staff = new Staff { DisplayTranspositionPitch = isDrums ? 0 : DisplayShift(program), IsPercussion = isDrums };
        staff.ShowTablature = false;
        // A tuning that is handed over gives strings to another family too (a banjo from a template).
        if (family is InstrumentFamily.Guitars or InstrumentFamily.Bass || lowToHigh is { Count: > 0 })
        {
            staff.StringTuning = lowToHigh is null
                ? UsualTuning(family)
                : new Tuning(Tunings.NameOf(lowToHigh, family == InstrumentFamily.Bass), lowToHigh.Reverse().Select(pitch => (double)pitch).ToList(), false);
            staff.ShowTablature = true;
        }

        track.AddStaff(staff);
        AddBars(score, staff, family);

        if (isDrums)
        {
            Loading.DrumKitFixer.GiveStandardKit(track);
        }

        return track;
    }

    /// <summary>Gives a staff without bars one new bar for every bar of the song.</summary>
    internal static void AddBars(Score score, Staff staff, InstrumentFamily family)
    {
        // The new bars are not in the song yet, so each takes the next id after the song's highest and the bars before it.
        var allBars = ScoreFacts.AllBars(score).ToList();
        double firstBarId = allBars.Select(bar => bar.Id).DefaultIfEmpty(-1).Max() + 1;
        double firstVoiceId = allBars.SelectMany(bar => bar.Voices).Select(voice => voice.Id).DefaultIfEmpty(-1).Max() + 1;
        for (int barIndex = 0; barIndex < score.MasterBars.Count; barIndex++)
        {
            staff.AddBar(NewBar(score, barIndex, family, firstBarId + barIndex, firstVoiceId + barIndex));
        }
    }

    /// <summary>The short name drawn at the start of the line: a name of up to 10 letters stays as it is, a longer one is cut on purpose and ends with "..." ("Lead Gu..."); the full name is in the track list and the side panel.</summary>
    public static string ShortNameOf(string name) => name.Length > MostShortNameLetters ? TextCut.At(name, MostShortNameLetters - Ellipsis.Length).TrimEnd() + Ellipsis : name;

    private const int MostShortNameLetters = 10;
    private const string Ellipsis = "...";

    /// <summary>A track is renamed with both names: the short one is what stands in front of the staves.</summary>
    public static void SetName(Track track, string name)
    {
        track.Name = name;
        track.ShortName = ShortNameOf(name);
    }

    /// <summary>
    /// Gives the tracks that one change made short names that differ: where two would look the same, or one like that of another
    /// track, they become the start of the name and a number ("Electric 1", "Electric 2"), counted in track order.
    /// </summary>
    public static void TellShortNamesApart(IReadOnlyList<Track> made, IEnumerable<Track> allTracks)
    {
        var otherNames = allTracks.Except(made).Select(track => track.ShortName).ToHashSet();
        var alike = made.GroupBy(track => track.ShortName)
            .Where(group => group.Count() > 1 || otherNames.Contains(group.Key))
            .SelectMany(group => group)
            .ToHashSet();
        var takenNames = made.Where(track => !alike.Contains(track)).Select(track => track.ShortName).Concat(otherNames).ToHashSet();
        foreach (var track in made.Where(alike.Contains))
        {
            int number = 1;
            while (!takenNames.Add(NumberedShortName(track.Name, number)))
            {
                number++;
            }

            track.ShortName = NumberedShortName(track.Name, number);
        }
    }

    private static string NumberedShortName(string name, int number)
    {
        // What the change added in brackets and an old number at the end go: the new number takes their place.
        string start = name.Split(" (")[0].TrimEnd("0123456789 ".ToCharArray());
        string ending = $" {number}";
        int room = MostShortNameLetters - ending.Length;
        return (start.Length > room ? start[..room].TrimEnd() : start) + ending;
    }

    /// <summary>An empty bar with the key of the same bar in the first track and one voice (rests are added by the caller), with these ids.</summary>
    internal static Bar NewBar(Score score, int barIndex, InstrumentFamily family, double barId, double voiceId)
    {
        var reference = score.Tracks[0].Staves[0].Bars[barIndex];
        var bar = new Bar
        {
            Id = barId,
            Clef = family switch
            {
                InstrumentFamily.Bass => Clef.F4,
                InstrumentFamily.Drums => Clef.Neutral,
                _ => Clef.G2,
            },
            KeySignature = reference.KeySignature,
            KeySignatureType = reference.KeySignatureType,
        };
        bar.AddVoice(new Voice { Id = voiceId });
        return bar;
    }
}

/// <summary>
/// Adds a track at the end of the song, with whole-bar rests in every bar. Guitar and bass get a standard staff and a tab together, tuned as
/// <paramref name="lowToHigh"/> says (the usual tuning when null); a drum track gets a drum staff with the standard drum kit, on the drum channel.
/// </summary>
public sealed class AddTrackCommand(InstrumentFamily family, int program, string name, IReadOnlyList<int>? lowToHigh = null) : IEditCommand
{
    private Track? added;
    private IReadOnlyList<(SongPart Part, List<Track> Tracks)> partsBefore = [];

    public string Description => $"Add track {name}";

    public EditResult Apply(Score score)
    {
        if (added is not null)
        {
            return AddAgain(score, added);
        }

        string problem = TrackLayout.CheckSound(family, program);
        if (problem.Length == 0 && string.IsNullOrWhiteSpace(name))
        {
            problem = "Give the track a name.";
        }

        var channels = TrackLayout.ChannelsFor(score, family);
        if (problem.Length == 0 && channels is null)
        {
            problem = "There is no free sound channel left for another track with notes; drum tracks can still be added.";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        added = TrackLayout.NewTrack(score, family, program, name.Trim(), channels!.Value, lowToHigh);
        score.AddTrack(added);
        var bars = added.Staves[0].Bars;
        InsertBarsCommand.FillWithRests(bars.ToList());
        BarRules.Finish(bars);
        return EditResult.Done(Enumerable.Range(0, bars.Count).ToList());
    }

    public void Undo(Score score)
    {
        partsBefore = SongParts.Snapshot(score);
        TrackLayout.SetOrder(score, score.Tracks.Where(track => track != added));
    }

    /// <summary>Redo gives back the same track object: its colour and its parts belong to the object.</summary>
    private EditResult AddAgain(Score score, Track track)
    {
        TrackLayout.SetOrder(score, score.Tracks.Append(track));
        SongParts.Restore(score, partsBefore, [track]);
        return EditResult.Done(Enumerable.Range(0, score.MasterBars.Count).ToList());
    }
}

/// <summary>Deletes a track with its music; the last track of a song cannot be deleted.</summary>
public sealed class DeleteTrackCommand(int trackIndex) : IEditCommand, ICarriesMarks
{
    private Track? removed;
    private IReadOnlyList<(SongPart Part, List<Track> Tracks)> partsBefore = [];
    private MapScaleKeeper? scales;

    public string Description => "Delete track";

    /// <summary>"" when the track can be deleted, else the sentence that says why not: the Editor asks this before its question.</summary>
    public static string Problem(Score score, int trackIndex)
    {
        string problem = TrackLayout.CheckTrack(score, trackIndex);
        if (problem.Length == 0 && score.Tracks.Count == 1)
        {
            problem = "A song needs at least one track: the last track cannot be deleted.";
        }

        return problem;
    }

    public EditResult Apply(Score score)
    {
        string problem = Problem(score, trackIndex);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        removed = score.Tracks[trackIndex];
        partsBefore = SongParts.Snapshot(score);
        // The scales are the song's, not the track's: the next track carries their texts from now on.
        scales = new MapScaleKeeper(score, removed);
        TrackLayout.SetOrder(score, score.Tracks.Where(track => track != removed));
        return EditResult.Done(scales.PutBack());
    }

    public void Undo(Score score)
    {
        scales?.Undo();
        var tracks = score.Tracks.ToList();
        tracks.Insert(trackIndex, removed!);
        TrackLayout.SetOrder(score, tracks);
        // The window dropped the track from its parts (and deleted a part left empty): they come back with the track.
        SongParts.Restore(score, partsBefore, [removed!]);
    }
}

/// <summary>Moves a track up (steps -1) or down (+1) in the track list.</summary>
public sealed class MoveTrackCommand(int trackIndex, int steps) : IEditCommand, ICarriesMarks
{
    public string Description => steps < 0 ? "Move track up" : "Move track down";

    public EditResult Apply(Score score)
    {
        string problem = TrackLayout.CheckTrack(score, trackIndex);
        int target = trackIndex + steps;
        if (problem.Length == 0 && (target < 0 || target >= score.Tracks.Count))
        {
            problem = steps < 0 ? "This is the first track already." : "This is the last track already.";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        Swap(score);
        return EditResult.Done([]);
    }

    public void Undo(Score score) => Swap(score);

    /// <summary>Swaps the track with its neighbour; the move and its undo are the same swap.</summary>
    private void Swap(Score score)
    {
        var tracks = score.Tracks.ToList();
        (tracks[trackIndex], tracks[trackIndex + steps]) = (tracks[trackIndex + steps], tracks[trackIndex]);
        TrackLayout.SetOrder(score, tracks);
    }
}

/// <summary>Sets the full and the short name of a track; an empty short name is made from the name as <c>TrackLayout.ShortNameOf</c> makes it.</summary>
public sealed class SetTrackNameCommand(int trackIndex, string name, string shortName) : IEditCommand
{
    private string oldName = "";
    private string oldShortName = "";

    public string Description => "Rename track";

    public EditResult Apply(Score score)
    {
        string problem = TrackLayout.CheckTrack(score, trackIndex);
        if (problem.Length == 0 && string.IsNullOrWhiteSpace(name))
        {
            problem = "Give the track a name.";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var track = score.Tracks[trackIndex];
        (oldName, oldShortName) = (track.Name, track.ShortName);
        TrackLayout.SetName(track, name.Trim());
        if (!string.IsNullOrWhiteSpace(shortName))
        {
            track.ShortName = shortName.Trim();
        }

        return EditResult.Done([]);
    }

    public void Undo(Score score)
    {
        var track = score.Tracks[trackIndex];
        (track.Name, track.ShortName) = (oldName, oldShortName);
    }
}

/// <summary>
/// Changes the instrument (General MIDI program) of a track and keeps its notes. Refused when a note is outside the range
/// of the new instrument. A sound set on the first beat of the song (some files store it there) is changed with it, and so are
/// the marks that repeat it later (<see cref="SetInstrumentCommand.OwnSoundMarks"/>); later changes of sound in the song stay.
/// </summary>
public sealed class SetInstrumentCommand(int trackIndex, int program) : IEditCommand
{
    private double oldProgram;
    private double oldShift;
    private List<(Automation Automation, double Value)> oldOwnSounds = [];
    private StaffLook? oldLook;
    private List<(Note Note, NoteAccidentalMode Sign)> signsBefore = [];
    private List<Staff> takenStaves = [];
    private List<(Staff Staff, Tuning Tuning)> renamed = [];

    /// <summary>What an empty track changes with its instrument: its strings, capo, staves shown and the clef of every bar.</summary>
    private sealed record StaffLook(Tuning Tuning, double Capo, bool ShowsTab, bool ShowsStandard, List<(Clef Clef, Ottavia Ottava)> Clefs);

    public string Description => "Change sound";

    public EditResult Apply(Score score)
    {
        string problem = TrackLayout.CheckPitched(score, trackIndex);
        if (problem.Length == 0)
        {
            var family = InstrumentFamilies.OfProgram(program);
            problem = TrackLayout.CheckSound(family, program);
            problem = problem.Length > 0 ? problem : TrackLayout.CheckRange(score.Tracks[trackIndex], TrackRanges.OfFamily(family));
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var track = score.Tracks[trackIndex];
        (oldProgram, oldShift) = (track.PlaybackInfo.Program, track.Staves[0].DisplayTranspositionPitch);
        oldOwnSounds = OwnSoundMarks(track, StartingSound(track)).Select(sound => (sound, sound.Value)).ToList();
        // A staff that keeps its strings keeps an octave of its own; one that gets other strings, or none, takes that of the new sound.
        double shift = KeepsStrings(track, program) ? TrackLayout.ShiftUnder(track.Staves[0], (int)oldProgram, program) : TrackLayout.DisplayShift(program);
        signsBefore = StaffPitch.DropSigns(track, (int)oldShift - (int)shift);
        bool wasBass = Tunings.IsBass(track);
        Set(track, program, shift);
        oldOwnSounds.ForEach(old => old.Automation.Value = program);
        // A piano's two staves stay as they are under another keyboard sound.
        bool keepsStaves = track.Staves.Count > 1 && SetStavesCommand.IsKeyboard(track);
        oldLook = HasNotes(track) || keepsStaves ? null : LookOf(track.Staves[0]);
        takenStaves = [];
        // An empty track gets the new instrument's strings below; one with notes keeps them, so only their name may change.
        renamed = oldLook is null ? TrackLayout.RenameTunings(track, wasBass) : [];
        if (oldLook is not null)
        {
            takenStaves = [.. track.Staves.Skip(1)];
            takenStaves.ForEach(staff => track.Staves.Remove(staff));
            Restring(track.Staves[0], InstrumentFamilies.OfProgram((int)oldProgram), InstrumentFamilies.OfProgram(program));
        }

        return EditResult.Done(oldLook is null ? [] : [.. Enumerable.Range(0, track.Staves[0].Bars.Count)]);
    }

    public void Undo(Score score)
    {
        var track = score.Tracks[trackIndex];
        takenStaves.ForEach(track.AddStaff);
        renamed.ForEach(old => old.Staff.StringTuning = old.Tuning);
        Set(track, oldProgram, oldShift);
        StaffPitch.GiveSignsBack(signsBefore);
        oldOwnSounds.ForEach(old => old.Automation.Value = old.Value);
        if (oldLook is not null)
        {
            SetLook(track.Staves[0], oldLook);
        }
    }

    /// <summary>True when the strings of the track stay under the new sound: it has notes, or it is empty and the sound is of the same kind of strings.</summary>
    private static bool KeepsStrings(Track track, int newProgram)
    {
        if (HasNotes(track))
        {
            return true;
        }

        var family = InstrumentFamilies.OfProgram(newProgram);
        bool isSameKind = family is InstrumentFamily.Guitars or InstrumentFamily.Bass && family == InstrumentFamilies.OfProgram((int)track.PlaybackInfo.Program);
        return isSameKind && track.Staves[0].IsStringed;
    }

    /// <summary>The track has a note somewhere: then only its sound changes, the strings and staves stay.</summary>
    public static bool HasNotes(Track track) => ScoreFacts.AllBeats(track).Any(beat => beat.Notes.Count > 0);

    private static StaffLook LookOf(Staff staff) =>
        new(staff.StringTuning, staff.Capo, staff.ShowTablature, staff.ShowStandardNotation, [.. staff.Bars.Select(bar => (bar.Clef, bar.ClefOttava))]);

    /// <summary>An empty track takes the new instrument's staff: a guitar or bass gets its usual strings (a track of the same kind keeps its own) and the tab, any other instrument loses its strings; bass reads the bass clef.</summary>
    private static void Restring(Staff staff, InstrumentFamily oldFamily, InstrumentFamily family)
    {
        bool hasStrings = family is InstrumentFamily.Guitars or InstrumentFamily.Bass;
        bool keepsStrings = hasStrings && staff.IsStringed && oldFamily == family;
        var tuning = !hasStrings ? new Tuning(string.Empty, [], false) : keepsStrings ? staff.StringTuning : TrackLayout.UsualTuning(family);
        var clef = family == InstrumentFamily.Bass ? Clef.F4 : Clef.G2;
        // An octave sign belongs to the clef and the strings it was set for: with both as they were, it stays.
        bool keepsTuning = tuning.Tunings.SequenceEqual(staff.StringTuning.Tunings);
        var clefs = staff.Bars.Select(bar => (clef, keepsTuning && bar.Clef == clef ? bar.ClefOttava : Ottavia.Regular)).ToList();
        SetLook(staff, new StaffLook(tuning, hasStrings ? staff.Capo : 0, hasStrings, true, clefs));
    }

    private static void SetLook(Staff staff, StaffLook look)
    {
        staff.StringTuning = look.Tuning;
        staff.Capo = look.Capo;
        staff.ShowTablature = look.ShowsTab;
        staff.ShowStandardNotation = look.ShowsStandard;
        for (int index = 0; index < staff.Bars.Count; index++)
        {
            (staff.Bars[index].Clef, staff.Bars[index].ClefOttava) = look.Clefs[index];
        }
    }

    /// <summary>The sound the track starts with: the sound change on its first beat when there is one (a file can list another sound first), else the number kept with the track.</summary>
    internal static int StartingSound(Track track)
    {
        int listed = (int)track.PlaybackInfo.Program;
        // A drum track has no sound to choose, and the stand-in track of a preview has no bars.
        if (track.Staves.Count == 0 || track.Staves[0].Bars.Count == 0 || track.Staves[0].IsPercussion)
        {
            return listed;
        }

        // Old files mark "keep the sound" with a number that is no sound.
        var sounds = FirstSounds(track).Where(sound => !SoundCarrier.IsEmptyInstrumentChange(sound));
        return sounds.Select(sound => (int)sound.Value).DefaultIfEmpty(listed).Last();
    }

    internal static IEnumerable<Automation> FirstSounds(Track track) =>
        track.Staves[0].Bars[0].Voices.Select(voice => voice.Beats.FirstOrDefault()).OfType<Beat>()
            .SelectMany(beat => beat.Automations).Where(automation => automation.Type == AutomationType.Instrument);

    /// <summary>
    /// The sound changes that are the track's own sound, which a new sound replaces: those on the first beat of the song, then, in the order of time over
    /// every staff and voice, the ones that only repeat <paramref name="startingSound"/> (read it before the track's number changes). The list ends at
    /// another sound and at a sound the musician set with Sound change.
    /// </summary>
    internal static List<Automation> OwnSoundMarks(Track track, int startingSound)
    {
        var marks = FirstSounds(track).ToList();
        var later = SoundChangeSpot.InOrder(track).Where(entry => !marks.Contains(entry.Mark));
        marks.AddRange(SoundChangeSpot.RepeatsOf(later, startingSound).Select(entry => entry.Mark).ToList());
        return marks;
    }

    internal static void Set(Track track, double newProgram, double shift)
    {
        track.PlaybackInfo.Program = newProgram;
        foreach (var staff in track.Staves)
        {
            staff.DisplayTranspositionPitch = shift;
        }
    }
}

/// <summary>
/// Changes only the sound (General MIDI program, any of the 128) of a pitched track, as the Sound list does; the notes, strings, tuning and staff stay, and so do the
/// sound changes at later bars. The sound on the first beat of the song (the one a Guitar Pro file keeps) follows, and so do the marks
/// that only repeat it. Drum tracks are refused.
/// </summary>
public sealed class ChangeSoundCommand(int trackIndex, int program) : IEditCommand
{
    private double oldProgram;
    private double oldShift;
    private List<(Automation Automation, double Value)> oldOwnSounds = [];
    private Beat? firstBeat;
    private Automation? addedFirstSound;
    private List<(Staff Staff, Tuning Tuning)> renamed = [];

    public string Description => "Change sound";

    public EditResult Apply(Score score)
    {
        string problem = TrackLayout.CheckPitched(score, trackIndex);
        if (problem.Length == 0 && (program < MusicLimits.LowestMidiNumber || program > MusicLimits.HighestMidiNumber))
        {
            problem = $"Sound {program} is not one of the {MusicLimits.HighestMidiNumber + 1} General MIDI sounds.";
        }

        if (problem.Length == 0 && SetInstrumentCommand.StartingSound(score.Tracks[trackIndex]) == program)
        {
            problem = "This track has this sound already.";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var track = score.Tracks[trackIndex];
        (oldProgram, oldShift) = (track.PlaybackInfo.Program, track.Staves[0].DisplayTranspositionPitch);
        bool hasFirstSound = SetInstrumentCommand.FirstSounds(track).Any();
        oldOwnSounds = SetInstrumentCommand.OwnSoundMarks(track, SetInstrumentCommand.StartingSound(track)).Select(sound => (sound, sound.Value)).ToList();
        // Guitar and bass are written an octave above they sound: a track that changes between those and the other sounds moves its staff by that octave.
        double shift = TrackLayout.ShiftUnder(track.Staves[0], (int)oldProgram, program);
        bool wasBass = Tunings.IsBass(track);
        SetInstrumentCommand.Set(track, program, shift);
        renamed = TrackLayout.RenameTunings(track, wasBass);
        oldOwnSounds.ForEach(old => old.Automation.Value = program);
        // A Guitar Pro file keeps a track's sound only as the instrument change on its first beat (the writer ignores the track's own program number when one is there),
        // so a track that has none gets one; without it a Guitar Pro save would bring the old sound back.
        (firstBeat, addedFirstSound) = (track.Staves[0].Bars[0].Voices[0].Beats.FirstOrDefault(), null);
        if (!hasFirstSound && firstBeat is not null)
        {
            addedFirstSound = Automation.BuildInstrumentAutomation(false, 0, program);
            firstBeat.Automations.Add(addedFirstSound);
        }

        return EditResult.Done([]);
    }

    public void Undo(Score score)
    {
        SetInstrumentCommand.Set(score.Tracks[trackIndex], oldProgram, oldShift);
        renamed.ForEach(old => old.Staff.StringTuning = old.Tuning);
        oldOwnSounds.ForEach(old => old.Automation.Value = old.Value);
        if (addedFirstSound is not null)
        {
            firstBeat!.Automations.Remove(addedFirstSound);
        }
    }
}

/// <summary>Where the sound changes of a track sit, as instrument automations on any beat, and which of them only repeat another; the shared steps of the sound commands.</summary>
internal static class SoundChangeSpot
{
    public const string FirstBarProblem = "The first bar has the track's own sound: change it with Sound in the track's menu.";

    /// <summary>
    /// "" when the track can have sound changes at the bar, else why not; <paramref name="changes"/> are all sound changes of the bar, of every staff
    /// and voice, in order of time. The one at the start of the song is the track's own sound and not among them.
    /// </summary>
    public static string Find(Score score, int trackIndex, int barIndex, out List<(Beat Beat, Automation Mark)> changes)
    {
        changes = [];
        string problem = TrackLayout.CheckPitched(score, trackIndex);
        if (problem.Length > 0)
        {
            return problem;
        }

        var bars = score.Tracks[trackIndex].Staves[0].Bars;
        if (barIndex < 0 || barIndex >= bars.Count)
        {
            return "There is no such bar in this song.";
        }

        if (SoundPlace.HeardBeat(bars[barIndex]) is null)
        {
            return "This bar has no beat to hold a sound change.";
        }

        changes = [.. InOrder(score.Tracks[trackIndex]).Where(entry => BarOf(entry.Beat) == barIndex && !(barIndex == 0 && IsAtStart(entry.Beat)))];
        return "";
    }

    /// <summary>Every sound change of the track, of all staves and voices, in order of time.</summary>
    public static IEnumerable<(Beat Beat, Automation Mark)> InOrder(Track track) =>
        track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Automations.Where(IsSoundChange).Select(mark => (Beat: beat, Mark: mark)))
            .OrderBy(entry => BarOf(entry.Beat)).ThenBy(entry => entry.Beat.PlaybackStart);

    /// <summary>
    /// The first of the <paramref name="later"/> changes that only repeat <paramref name="sound"/>: the list ends at another sound and at a sound the
    /// musician set with Sound change.
    /// </summary>
    public static List<(Beat Beat, Automation Mark)> RepeatsOf(IEnumerable<(Beat Beat, Automation Mark)> later, int sound) =>
        [.. later.TakeWhile(entry => (int)entry.Mark.Value == sound && !IsNamed(entry.Beat, entry.Mark))];

    /// <summary>
    /// What a new sound at the start of the bar meets: the changes there, the later ones that only repeat the sound in force there, and the changes
    /// behind those.
    /// </summary>
    public static (List<(Beat Beat, Automation Mark)> AtStart, List<(Beat Beat, Automation Mark)> Repeats, List<(Beat Beat, Automation Mark)> Behind) AtBarStart(Track track, int barIndex)
    {
        var all = InOrder(track).ToList();
        var atStart = all.Where(entry => BarOf(entry.Beat) == barIndex && IsAtStart(entry.Beat)).ToList();
        var later = all.Where(entry => BarOf(entry.Beat) >= barIndex).Except(atStart).ToList();
        var soundsSoFar = all.Where(entry => BarOf(entry.Beat) < barIndex).Concat(atStart).Select(entry => (int)entry.Mark.Value);
        int inForce = soundsSoFar.DefaultIfEmpty(SetInstrumentCommand.StartingSound(track)).Last();
        var repeats = RepeatsOf(later, inForce);
        return (atStart, repeats, [.. later.Skip(repeats.Count)]);
    }

    /// <summary>True for an automation that changes the instrument.</summary>
    public static bool IsSoundChange(Automation automation) =>
        automation.Type == AutomationType.Instrument && !SoundCarrier.IsEmptyInstrumentChange(automation);

    /// <summary>The sound name above the bar is the beat's text; a text the musician wrote there is not ours and stays.</summary>
    public static bool IsOurText(Beat beat, Automation? change) =>
        string.IsNullOrEmpty(beat.Text) || (change is not null && beat.Text == InstrumentFamilies.SoundName((int)change.Value));

    /// <summary>The sound's own name stands above the beat, as Sound change writes it.</summary>
    public static bool IsNamed(Beat beat, Automation mark) => !string.IsNullOrEmpty(beat.Text) && IsOurText(beat, mark);

    private static int BarOf(Beat beat) => (int)beat.Voice.Bar.Index;

    private static bool IsAtStart(Beat beat) => beat.Index == 0 || beat.PlaybackStart <= 0;
}

/// <summary>
/// Puts a sound change at the start of a bar of a track: from there on the track plays the sound (an instrument change, which a Guitar Pro or MIDI save keeps),
/// and the sound's name is written above the bar, unless the bar's first beat has a text of the musician's own. A bar with a change at its start takes the new
/// sound in its place, and so do the later marks that only repeat the sound in force there; a change to another sound stays.
/// A bar with the repeat sign is written out first, because it would play the bar before and never its own change.
/// </summary>
public sealed class SetSoundChangeCommand(int trackIndex, int barIndex, int program) : IEditCommand
{
    private readonly WrittenRepeats writtenRepeats = new();
    private Beat? beat;
    private Automation? added;
    private List<(Automation Mark, double Value)> replaced = [];
    private List<(Beat Beat, string? Text)> oldTexts = [];

    public string Description => "Change sound at bar";

    public EditResult Apply(Score score)
    {
        string problem = SoundChangeSpot.Find(score, trackIndex, barIndex, out _);
        if (problem.Length == 0 && barIndex == 0)
        {
            problem = SoundChangeSpot.FirstBarProblem;
        }

        if (problem.Length == 0 && (program < MusicLimits.LowestMidiNumber || program > MusicLimits.HighestMidiNumber))
        {
            problem = $"Sound {program} is not one of the {MusicLimits.HighestMidiNumber + 1} General MIDI sounds.";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var track = score.Tracks[trackIndex];
        var bar = track.Staves[0].Bars[barIndex];
        writtenRepeats.Write([bar]);
        var (atStart, repeats, _) = SoundChangeSpot.AtBarStart(track, barIndex);
        // A change on a bar that had the repeat sign was never heard, so setting it again is no repeat of it.
        if (!writtenRepeats.HasWritten(bar) && atStart.Count > 0 && atStart.All(entry => (int)entry.Mark.Value == program))
        {
            return EditResult.Refused("This bar has this sound change already.");
        }

        beat = SoundPlace.HeardBeat(bar)!;
        Write(beat, atStart, repeats);
        return writtenRepeats.AddTo(EditResult.Done([]));
    }

    public void Undo(Score score)
    {
        if (added is not null)
        {
            beat!.Automations.Remove(added);
        }

        replaced.ForEach(entry => entry.Mark.Value = entry.Value);
        oldTexts.ForEach(entry => entry.Beat.Text = entry.Text);
        writtenRepeats.Undo();
    }

    private void Write(Beat heard, List<(Beat Beat, Automation Mark)> atStart, List<(Beat Beat, Automation Mark)> repeats)
    {
        var onHeard = atStart.LastOrDefault(entry => entry.Beat == heard).Mark;
        bool writesName = SoundChangeSpot.IsOurText(heard, onHeard);
        // A name of ours on another voice's change would name the old sound.
        var otherNames = atStart.Where(entry => entry.Beat != heard && SoundChangeSpot.IsNamed(entry.Beat, entry.Mark)).Select(entry => entry.Beat).ToList();
        oldTexts = [(heard, heard.Text), .. otherNames.Select(other => (other, (string?)other.Text))];
        otherNames.ForEach(other => other.Text = null);
        replaced = [.. atStart.Concat(repeats).Select(entry => (entry.Mark, entry.Mark.Value))];
        replaced.ForEach(entry => entry.Mark.Value = program);
        added = null;
        if (atStart.Count == 0)
        {
            added = Automation.BuildInstrumentAutomation(false, 0, program);
            heard.Automations.Add(added);
        }

        if (writesName)
        {
            heard.Text = InstrumentFamilies.SoundName(program);
        }
    }
}

/// <summary>
/// Takes the sound changes off a bar ("Back to the track's sound"), on whatever beat they stand, and the later marks that only repeat the last of them: the
/// track keeps the sound it had before the bar, and the sound names go with them; refused for a bar without a change.
/// </summary>
public sealed class RemoveSoundChangeCommand(int trackIndex, int barIndex) : IEditCommand
{
    private readonly List<(Beat Beat, int Place, Automation Mark)> removed = [];
    private readonly List<(Beat Beat, string? Text)> oldTexts = [];

    public string Description => "Back to the track's sound";

    public EditResult Apply(Score score)
    {
        removed.Clear();
        oldTexts.Clear();
        string problem = SoundChangeSpot.Find(score, trackIndex, barIndex, out var changes);
        if (problem.Length == 0 && changes.Count == 0)
        {
            problem = barIndex == 0 ? SoundChangeSpot.FirstBarProblem : "This bar has no sound change.";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var later = SoundChangeSpot.InOrder(score.Tracks[trackIndex]).Where(entry => entry.Beat.Voice.Bar.Index > barIndex);
        var repeats = SoundChangeSpot.RepeatsOf(later, (int)changes[^1].Mark.Value);
        foreach (var (beat, mark) in changes.Concat(repeats))
        {
            TakeOff(beat, mark);
        }

        return EditResult.Done([]);
    }

    public void Undo(Score score)
    {
        foreach (var (beat, place, mark) in Enumerable.Reverse(removed))
        {
            beat.Automations.Insert(place, mark);
        }

        oldTexts.ForEach(entry => entry.Beat.Text = entry.Text);
    }

    private void TakeOff(Beat beat, Automation mark)
    {
        if (SoundChangeSpot.IsNamed(beat, mark))
        {
            oldTexts.Add((beat, beat.Text));
            beat.Text = null;
        }

        removed.Add((beat, beat.Automations.IndexOf(mark), mark));
        beat.Automations.Remove(mark);
    }
}

/// <summary>
/// Shows a track as standard staff, tab or both. A guitar's staff and tab are one staff that draws the same notes
/// twice, so they stay linked; there is no way to unlink them.
/// </summary>
public sealed class SetStaffViewCommand(int trackIndex, bool showStandard, bool showTab) : IEditCommand
{
    private List<(bool Standard, bool Tab)> before = [];

    public string Description => "Change staff view";

    public EditResult Apply(Score score)
    {
        string problem = TrackLayout.CheckPitched(score, trackIndex);
        if (problem.Length == 0 && !showStandard && !showTab)
        {
            problem = "Show the standard staff, the tab or both.";
        }

        var staves = problem.Length == 0 ? score.Tracks[trackIndex].Staves : [];
        if (problem.Length == 0 && showTab && staves.Any(staff => !staff.IsStringed))
        {
            problem = "This track has no strings, so it has no tab.";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        before = staves.Select(staff => (staff.ShowStandardNotation, staff.ShowTablature)).ToList();
        Set(staves, Enumerable.Repeat((showStandard, showTab), staves.Count).ToList());
        return EditResult.Done([]);
    }

    public void Undo(Score score) => Set(score.Tracks[trackIndex].Staves, before);

    private static void Set(IList<Staff> staves, List<(bool Standard, bool Tab)> views)
    {
        for (int index = 0; index < staves.Count; index++)
        {
            (staves[index].ShowStandardNotation, staves[index].ShowTablature) = views[index];
        }
    }
}

/// <summary>
/// The shared steps of the mixer commands: the track and the values are checked, the song's levels are kept for Undo, and nothing but the
/// track's volume and balance changes. <paramref name="before"/> are the levels from before a drag began (the drag showed its values on the way, so one
/// step takes the whole drag back); null takes the levels the track has when the command is applied.
/// </summary>
public abstract class TrackMixCommand(TrackMixer mixer, int trackIndex, TrackLevels? before) : IEditCommand, IKeepsPlaying
{
    private TrackLevels undoLevels;

    public abstract string Description { get; }

    public EditResult Apply(Score score)
    {
        string problem = TrackLayout.CheckTrack(score, trackIndex);
        problem = problem.Length > 0 ? problem : Check(mixer, trackIndex);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var levelsNow = mixer.LevelsOf(trackIndex);
        undoLevels = before ?? levelsNow;
        Change(mixer, trackIndex);
        // A step that moved nothing (a value that snaps to the level the track has) is no undo step; a drag's end is judged by the window.
        bool isNoChange = before is null && mixer.LevelsOf(trackIndex) == levelsNow;
        return isNoChange ? EditResult.Refused("The track sounds like that already.") : EditResult.Done([]);
    }

    public void Undo(Score score) => mixer.Restore(trackIndex, undoLevels);

    /// <summary>"" when the change can be made, else why not.</summary>
    protected abstract string Check(TrackMixer mixer, int track);

    protected abstract void Change(TrackMixer mixer, int track);
}

/// <summary>Sets a track's volume to a percent of the song's own volume (0 to <see cref="TrackMixer.MaximumVolumePercent"/>); one step, also for a whole drag.</summary>
public sealed class SetTrackVolumeCommand(TrackMixer mixer, int trackIndex, int percent, TrackLevels? before = null) : TrackMixCommand(mixer, trackIndex, before)
{
    public override string Description => "Change track volume";

    protected override string Check(TrackMixer mixer, int track)
    {
        int highest = mixer.MaximumVolumePercent(track);
        return percent >= 0 && percent <= highest ? "" : $"The volume of this track runs from 0 to {highest} percent.";
    }

    protected override void Change(TrackMixer mixer, int track) => mixer.SetVolume(track, percent);
}

/// <summary>Sets a track's pan from Left 100 (-100) over Centre (0) to Right 100 (100); one step, also for a whole drag.</summary>
public sealed class SetTrackPanCommand(TrackMixer mixer, int trackIndex, int pan, TrackLevels? before = null) : TrackMixCommand(mixer, trackIndex, before)
{
    public override string Description => "Change track pan";

    protected override string Check(TrackMixer mixer, int track) =>
        pan >= TrackMixer.LeftPan && pan <= TrackMixer.RightPan ? "" : $"Pan runs from Left {-TrackMixer.LeftPan} to Right {TrackMixer.RightPan}.";

    protected override void Change(TrackMixer mixer, int track) => mixer.SetPan(track, pan);
}

/// <summary>Gives a track back the volume and pan the song had (the Reset line of the track's menu); refused when it has them already.</summary>
public sealed class ResetTrackMixCommand(TrackMixer mixer, int trackIndex) : TrackMixCommand(mixer, trackIndex, null)
{
    public override string Description => "Reset track volume and pan";

    protected override string Check(TrackMixer mixer, int track) =>
        mixer.LevelsOf(track) == mixer.OwnLevels(track) ? "This track has the song's own volume and pan already." : "";

    protected override void Change(TrackMixer mixer, int track) => mixer.Restore(track, mixer.OwnLevels(track));
}
