using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// Hands out bars for building parts. alphaTab has no clone, so each bar object can go into one part only;
/// the second use of a bar loads another fresh copy of the song.
/// Facts needed after bars are moved (bar info, markers, note counts) are read once at creation.
/// </summary>
public sealed class BarPool
{
    private readonly ScoreSource source;
    private readonly List<Score> copies = [];
    private readonly Dictionary<int, int> barUses = [];
    private readonly Dictionary<Voice, int> songBarOfVoice = [];

    public BarPool(ScoreSource source, Score? firstCopy = null)
    {
        this.source = source;
        Template = firstCopy ?? source.LoadFresh();
        copies.Add(Template);
        PrepareForMoving(Template);
        JumpPlaces = JumpFixer.ReadPlaces(Template.MasterBars);
        BarInfos = BarInfoReader.Read(Template);
        Sections = Template.MasterBars.Select(masterBar => masterBar.Section).ToList();
        NoteCounts = Template.Tracks.Select(CountNotesPerBar).ToList();
        SoundsAtBarStart = Template.Tracks.Select(SoundCarrier.ReadSoundsAtBarStarts).ToList();
        PlayedBars = Template.Tracks.Select(track => track.Staves.Select(SimileWriter.FindPlayedBars).ToArray()).ToList();
        PedalDownAtBarStarts = Template.Tracks.Select(track => track.Staves.Select(Editing.PedalCuts.DownAtBarStarts).ToArray()).ToList();
        PedalLiftsInBars = Template.Tracks.Select(track => track.Staves.Select(Editing.PedalCuts.LiftsInBars).ToArray()).ToList();
        RepeatStarts = Analysis.RepeatBlockFinder.FindStartOfEachEnd(BarInfos);
        ClosedRepeatStarts = RepeatStarts.Values.ToHashSet();
        PickupLengths = Template.MasterBars.Where(masterBar => masterBar.IsAnacrusis)
            .ToDictionary(masterBar => (int)masterBar.Index, Editing.BarRules.LengthOf);
        HasJumps = Template.MasterBars.Any(masterBar => masterBar.Directions != null && masterBar.Directions.Size > 0);
    }

    /// <summary>First copy: use it for song info and track settings, never for bars after building started.</summary>
    public Score Template { get; }

    public IReadOnlyList<BarInfo> BarInfos { get; }

    public IReadOnlyList<Section?> Sections { get; }

    /// <summary>NoteCounts[track][bar] = notes in that bar of that track (all staves and voices).</summary>
    public IReadOnlyList<int[]> NoteCounts { get; }

    /// <summary>SoundsAtBarStart[track][bar] = instrument, volume and pan changes in effect when the bar starts.</summary>
    public IReadOnlyList<Dictionary<AutomationType, double>[]> SoundsAtBarStart { get; }

    /// <summary>
    /// PlayedBars[track][staff][bar] = the bar whose notes are played there: the bar itself, or for a bar marked
    /// "repeat the previous bar" the bar it repeats.
    /// </summary>
    public IReadOnlyList<int[][]> PlayedBars { get; }

    /// <summary>PedalDownAtBarStarts[track][staff][bar] = the sustain pedal is down when the bar starts; one entry past the last bar is up.</summary>
    internal IReadOnlyList<bool[][]> PedalDownAtBarStarts { get; }

    /// <summary>PedalLiftsInBars[track][staff][bar] = the sustain pedal is lifted somewhere in the bar.</summary>
    internal IReadOnlyList<bool[][]> PedalLiftsInBars { get; }

    /// <summary>For each bar with a repeat end: the bar its repeat begins on.</summary>
    public IReadOnlyDictionary<int, int> RepeatStarts { get; }

    /// <summary>The bars on which a repeat begins that the song also closes.</summary>
    public IReadOnlySet<int> ClosedRepeatStarts { get; }

    /// <summary>The length in ticks of each pickup bar, by bar index.</summary>
    public IReadOnlyDictionary<int, double> PickupLengths { get; }

    /// <summary>True when the song has D.C./D.S./Coda style jumps.</summary>
    public bool HasJumps { get; }

    /// <summary>For each jump of the song: the first and last bar it plays between, or null when one of its signs is missing.</summary>
    internal IReadOnlyDictionary<(int Bar, Direction Jump), (int First, int Last)?> JumpPlaces { get; }

    /// <summary>The song bar a voice of one of the copies stood in; unknown voices count as past the end.</summary>
    internal int SongBarOf(Voice voice) => songBarOfVoice.GetValueOrDefault(voice, int.MaxValue);

    public int BarCount => BarInfos.Count;

    public int CopiesLoaded => copies.Count;

    /// <summary>Returns the song copy whose bar barIndex is still unused.</summary>
    public Score TakeCopyFor(int barIndex)
    {
        int use = barUses.GetValueOrDefault(barIndex);
        barUses[barIndex] = use + 1;
        while (copies.Count <= use)
        {
            var copy = source.LoadFresh();
            PrepareForMoving(copy);
            copies.Add(copy);
        }

        // Bars are about to be moved out, so this copy no longer equals its source bytes.
        ScoreCopier.ForgetSourceBytes(copies[use]);
        return copies[use];
    }

    /// <summary>True when one of the tracks has a "repeat the previous bar" sign, whose notes may be needed once more.</summary>
    public bool HasRepeatBarSigns(IEnumerable<int> trackIndexes) =>
        trackIndexes.Any(track => PlayedBars[track].Any(playedBars => playedBars.Where((played, bar) => played != bar).Any()));

    /// <summary>
    /// Makes the source of further copies now. It must be called before bars are moved when a second copy may be needed:
    /// a changed song has no bytes yet, and they must be made from the whole song.
    /// </summary>
    public void PrepareMoreCopies() => _ = source.Bytes;

    public int CountNotes(IReadOnlyList<int> bars, IReadOnlyList<int> trackIndexes)
    {
        int total = 0;
        foreach (int trackIndex in trackIndexes)
        {
            foreach (int barIndex in bars)
            {
                total += NoteCounts[trackIndex][barIndex];
            }
        }

        return total;
    }

    // Done before any bar moves: alphaTab keeps the beam groups only on the first bar of a passage.
    private void PrepareForMoving(Score copy)
    {
        Editing.BeamGroups.KeepOwnOnEveryBar(copy);
        // A part's MIDI file goes on with a crescendo where the song is, not from the start again.
        Export.HairpinSwell.RememberShares(copy);
        RememberSongBars(copy);
    }

    // Read before any bar moves: a moved bar takes the number of its place in the part.
    private void RememberSongBars(Score copy)
    {
        foreach (var bar in ScoreFacts.AllBars(copy))
        {
            foreach (var voice in bar.Voices)
            {
                songBarOfVoice[voice] = (int)bar.Index;
            }
        }
    }

    private static int[] CountNotesPerBar(Track track)
    {
        int barCount = track.Score.MasterBars.Count;
        var counts = new int[barCount];
        foreach (var staff in track.Staves)
        {
            for (int barIndex = 0; barIndex < barCount && barIndex < staff.Bars.Count; barIndex++)
            {
                counts[barIndex] += ScoreFacts.CountNotes(staff.Bars[barIndex]);
            }
        }

        return counts;
    }
}

/// <summary>Shared walks and changes over a score's tracks, bars, beats and notes (one place, so every step agrees).</summary>
public static class ScoreFacts
{
    public static IEnumerable<Bar> AllBars(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars);

    public static IEnumerable<Beat> AllBeats(Score score) =>
        AllBars(score).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);

    /// <summary>Every beat of every voice in the track.</summary>
    public static IEnumerable<Beat> AllBeats(Track track) =>
        track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);

    public static IEnumerable<Note> AllNotes(Score score) => AllBeats(score).SelectMany(beat => beat.Notes);

    public static int CountNotes(Bar bar) => bar.Voices.SelectMany(voice => voice.Beats).Sum(beat => beat.Notes.Count);

    public static int CountNotes(Score score) => AllNotes(score).Count();

    /// <summary>A placeholder beat for an empty voice (its length is not played; alphaTab only needs a beat).</summary>
    public static void AddEmptyBeat(Voice voice) => voice.AddBeat(new Beat { IsEmpty = true, Duration = Duration.Quarter });

    /// <summary>Adds a master bar taken from another score; its links to its old neighbours are cleared first.</summary>
    public static void MoveInto(Score score, MasterBar masterBar)
    {
        masterBar.PreviousMasterBar = null;
        masterBar.NextMasterBar = null;
        score.AddMasterBar(masterBar);
    }

    /// <summary>Adds a bar taken from another staff; its links to its old neighbours are cleared first.</summary>
    public static void MoveInto(Staff staff, Bar bar)
    {
        bar.PreviousBar = null;
        bar.NextBar = null;
        staff.AddBar(bar);
    }

    /// <summary>
    /// Every load of a Guitar Pro 3-5 song gives its chords new ids, so a bar from a later copy names chords the part's staff
    /// does not have yet. They are added; otherwise the bar's chord names and boxes would be lost.
    /// </summary>
    public static void CarryChords(Bar bar, Staff from, Staff to)
    {
        if (from.Chords == null)
        {
            return;
        }

        var chordIds = bar.Voices.SelectMany(voice => voice.Beats).Select(beat => beat.ChordId)
            .OfType<string>().Where(chordId => chordId.Length > 0).Distinct();
        foreach (string chordId in chordIds)
        {
            bool known = to.Chords != null && to.Chords.Has(chordId);
            var chord = from.Chords.Get(chordId);
            if (!known && chord != null)
            {
                to.AddChord(chordId, chord);
            }
        }
    }

    /// <summary>After bars or tracks moved: rebuild repeat groups, give fresh ids and let alphaTab finish the score.</summary>
    public static void FinishChanges(Score score)
    {
        score.RebuildRepeatGroups();
        Tracks.TrackListEditor.RenumberIds(score);
        ClearBeatLinksAtBarEdges(score);
        ClearNoteLinks(score);
        FinishWithinLimit(score, Export.TimeLimit.Limit);
    }

    /// <summary>
    /// Lets alphaTab finish the score. alphaTab can loop forever on rare content, so a finish that passes the limit
    /// fails the part or song with a clear reason instead of blocking the batch.
    /// </summary>
    public static void FinishWithinLimit(Score score, TimeSpan limit)
    {
        var settings = ScoreReader.CreateAlphaTabSettings();
        Export.TimeLimit.Run(
            () =>
            {
                score.Finish(settings);
                return true;
            },
            "The finishing step did not finish after bars or tracks moved",
            limit);
    }

    /// <summary>
    /// A moved bar or voice keeps the links of its first and last beats to its old neighbours in the song, which may sit in
    /// another score or later in this one. alphaTab's finish step links the beats of neighbouring bars again, but never
    /// clears the first bar's old link; two links of that kind can form a loop, and alphaTab's walk back over rests then
    /// never ends. Cleared first, every beat links only to beats of this score, in its own order.
    /// </summary>
    private static void ClearBeatLinksAtBarEdges(Score score)
    {
        foreach (var voice in AllBars(score).SelectMany(bar => bar.Voices))
        {
            if (voice.Beats.Count == 0)
            {
                continue;
            }

            voice.Beats[0].PreviousBeat = null;
            voice.Beats[voice.Beats.Count - 1].NextBeat = null;
        }
    }

    /// <summary>
    /// A note keeps its tie, hammer-on and slide links to notes of the song, which may now sit in another copy of the
    /// song or elsewhere in this score (the first pass of a written-out repeat), and alphaTab's finish step keeps such
    /// a link. A legato slide from a note that is not there even keeps the note out of the MIDI file. Cleared first,
    /// alphaTab finds every link's note in this score's own beat order, as when the saved file is opened; the marks
    /// themselves stay.
    /// </summary>
    private static void ClearNoteLinks(Score score)
    {
        foreach (var note in AllBeats(score).SelectMany(beat => beat.Notes))
        {
            note.TieOrigin = null;
            note.TieDestination = null;
            note.HammerPullOrigin = null;
            note.HammerPullDestination = null;
            note.SlideOrigin = null;
            note.SlideTarget = null;
        }
    }
}
