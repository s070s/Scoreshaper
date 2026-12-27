using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Analysis;

/// <summary>Result of comparing two blocks: same music or not, and the shift in semitones from block A to block B.</summary>
public readonly record struct BlockMatch(bool IsSame, int Shift);

/// <summary>OWNER: module B. Spec 6.1. Implements matching under the match settings.</summary>
public sealed class PatternMatcher : IMusicComparer
{
    /// <summary>Track position meaning "all tracks of the music compared together, track by track".</summary>
    public const int AllTracks = -1;

    private const int FullSimilarityPercent = 100;

    // Bar keys are built on first use; they are a cheap "can these bars match at all?" filter.
    private int[][]? barKeysByTrack;
    private int[]? allTracksBarKeys;

    public PatternMatcher(SongMusic music, MatchSettings settings)
    {
        Music = music;
        Settings = settings;
    }

    public SongMusic Music { get; }
    public MatchSettings Settings { get; }

    /// <summary>True when bar keys can be used to skip comparisons (only exact matching keeps keys equal).</summary>
    public bool CanUseBarKeys => Settings.SimilarityPercent >= FullSimilarityPercent;

    private bool TranspositionAllowed => Settings.TransposedCopiesMatch || Settings.OctaveCopiesMatch;

    public bool SameMusic(IReadOnlyList<int> barsA, IReadOnlyList<int> barsB) =>
        Compare(AllTracks, barsA, AllTracks, barsB).IsSame;

    /// <summary>
    /// Compares block A on one track with block B on another track (track positions inside Music.Tracks).
    /// Pass AllTracks for both to compare every track with itself.
    /// </summary>
    public BlockMatch Compare(int trackPositionA, IReadOnlyList<int> barsA, int trackPositionB, IReadOnlyList<int> barsB)
    {
        if (barsA.Count != barsB.Count || !HaveSameMeters(barsA, barsB))
        {
            return new BlockMatch(false, 0);
        }

        if (trackPositionA == AllTracks || trackPositionB == AllTracks)
        {
            return CompareAllTracks(barsA, barsB);
        }

        var trackA = Music.Tracks[trackPositionA];
        var trackB = Music.Tracks[trackPositionB];
        // A drum "pitch" is a drum sound, so drums never match notes of a pitched track.
        bool mixesDrumsAndNotes = trackA.IsDrums != trackB.IsDrums;
        if (mixesDrumsAndNotes || !NoteCountsCanMatch(NoteCountBounds(trackA, barsA, trackB, barsB)))
        {
            return new BlockMatch(false, 0);
        }

        (TrackMusic A, TrackMusic B)[] trackPair = [(trackA, trackB)];
        int shift = ChooseShift(trackPair, barsA, barsB);
        return new BlockMatch(EveryBarPairIsSimilar(trackPair, barsA, barsB, shift), shift);
    }

    /// <summary>
    /// Key of one bar (AllTracks = all tracks together). Bars that match at 100% always have equal keys;
    /// equal keys still need a real comparison.
    /// </summary>
    public int BarKey(int trackPosition, int barIndex)
    {
        barKeysByTrack ??= BuildTrackBarKeys();
        if (trackPosition != AllTracks)
        {
            return barKeysByTrack[trackPosition][barIndex];
        }

        allTracksBarKeys ??= BuildAllTracksBarKeys(barKeysByTrack);
        return allTracksBarKeys[barIndex];
    }

    /// <summary>
    /// Cheap check before a real comparison: two blocks can only match at 100% when every bar key is equal. The blocks
    /// are barsA[startA..] and barsB[startB..]; when keys cannot be used, any blocks may match.
    /// </summary>
    public bool KeysCanMatch(
        int trackA, IReadOnlyList<int> barsA, int startA, int trackB, IReadOnlyList<int> barsB, int startB, int length)
    {
        if (!CanUseBarKeys)
        {
            return true;
        }

        for (int offset = 0; offset < length; offset++)
        {
            if (BarKey(trackA, barsA[startA + offset]) != BarKey(trackB, barsB[startB + offset]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Each pair of bars has the same time signature, so a 3/4 bar is no repeat of a 4/4 bar, also when both are silent.</summary>
    private bool HaveSameMeters(IReadOnlyList<int> barsA, IReadOnlyList<int> barsB)
    {
        for (int offset = 0; offset < barsA.Count; offset++)
        {
            if (Music.Meters[barsA[offset]] != Music.Meters[barsB[offset]])
            {
                return false;
            }
        }

        return true;
    }

    private BlockMatch CompareAllTracks(IReadOnlyList<int> barsA, IReadOnlyList<int> barsB)
    {
        var bounds = (Smaller: 0, Larger: 0);
        foreach (var track in Music.Tracks)
        {
            var trackBounds = NoteCountBounds(track, barsA, track, barsB);
            bounds = (bounds.Smaller + trackBounds.Smaller, bounds.Larger + trackBounds.Larger);
        }

        if (!NoteCountsCanMatch(bounds))
        {
            return new BlockMatch(false, 0);
        }

        // Copies are moved as a whole: every pitched track gets the same shift, so a bass moved by 7 and a guitar
        // moved by 2 are different music.
        var trackPairs = Music.Tracks.Select(track => (A: track, B: track)).ToList();
        int shift = ChooseShift(trackPairs, barsA, barsB);
        return new BlockMatch(EveryBarPairIsSimilar(trackPairs, barsA, barsB, shift), shift);
    }

    /// <summary>
    /// Each pair of bars reaches the share by itself, all tracks of the pair together: a bar with other music is not
    /// carried along by equal bars beside it.
    /// </summary>
    private bool EveryBarPairIsSimilar(
        IReadOnlyList<(TrackMusic A, TrackMusic B)> trackPairs, IReadOnlyList<int> barsA, IReadOnlyList<int> barsB, int shift)
    {
        for (int offset = 0; offset < barsA.Count; offset++)
        {
            int matched = 0;
            int total = 0;
            foreach (var (trackA, trackB) in trackPairs)
            {
                var notesA = trackA.Bars[barsA[offset]].Notes;
                var notesB = trackB.Bars[barsB[offset]].Notes;
                total += Math.Max(notesA.Count, notesB.Count);
                matched += CountMatchingNotes(notesA, notesB, trackA.IsDrums ? 0 : shift);
            }

            if (!IsSimilarEnough(matched, total))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Matched notes can never exceed the smaller note count, so this rules out most blocks cheaply.</summary>
    private static (int Smaller, int Larger) NoteCountBounds(
        TrackMusic trackA, IReadOnlyList<int> barsA, TrackMusic trackB, IReadOnlyList<int> barsB)
    {
        int smaller = 0;
        int larger = 0;
        for (int offset = 0; offset < barsA.Count; offset++)
        {
            int countA = trackA.Bars[barsA[offset]].Notes.Count;
            int countB = trackB.Bars[barsB[offset]].Notes.Count;
            smaller += Math.Min(countA, countB);
            larger += Math.Max(countA, countB);
        }

        return (smaller, larger);
    }

    private bool NoteCountsCanMatch((int Smaller, int Larger) bounds) => IsSimilarEnough(bounds.Smaller, bounds.Larger);

    /// <summary>Empty against empty counts as the same.</summary>
    private bool IsSimilarEnough(int matched, int total)
    {
        if (total == 0)
        {
            return true;
        }

        return matched * FullSimilarityPercent >= Settings.SimilarityPercent * total;
    }

    /// <summary>
    /// Notes are sorted by Start then Pitch, and adding one shift keeps that order, so one walk through both lists
    /// finds every pair with the same start and pitch.
    /// </summary>
    private static int CountMatchingNotes(IReadOnlyList<NoteEvent> notesA, IReadOnlyList<NoteEvent> notesB, int shift)
    {
        int indexA = 0;
        int indexB = 0;
        int matched = 0;
        while (indexA < notesA.Count && indexB < notesB.Count)
        {
            var noteA = notesA[indexA];
            var noteB = notesB[indexB];
            int order = noteA.Start != noteB.Start
                ? noteA.Start.CompareTo(noteB.Start)
                : ShiftedPitch(noteA, shift).CompareTo(noteB.Pitch);
            if (order < 0)
            {
                indexA++;
                continue;
            }

            if (order > 0)
            {
                indexB++;
                continue;
            }

            bool sameNote = noteA.Duration == noteB.Duration && noteA.Technique == noteB.Technique;
            matched += sameNote ? 1 : 0;
            indexA++;
            indexB++;
        }

        return matched;
    }

    /// <summary>A muted hit has no pitch, so no shift moves it.</summary>
    private static int ShiftedPitch(NoteEvent note, int shift) => note.IsMuted ? note.Pitch : note.Pitch + shift;

    /// <summary>
    /// One shift for the whole block: the most common pitch difference between notes that start together, over all
    /// given track pairs. Drum tracks are never moved (their "pitch" is the drum sound).
    /// </summary>
    private int ChooseShift(IReadOnlyList<(TrackMusic A, TrackMusic B)> trackPairs, IReadOnlyList<int> barsA, IReadOnlyList<int> barsB)
    {
        if (!TranspositionAllowed)
        {
            return 0;
        }

        var votesByShift = new Dictionary<int, int>();
        foreach (var (trackA, trackB) in trackPairs.Where(pair => !pair.A.IsDrums && !pair.B.IsDrums))
        {
            for (int offset = 0; offset < barsA.Count; offset++)
            {
                AddShiftVotes(trackA.Bars[barsA[offset]].Notes, trackB.Bars[barsB[offset]].Notes, votesByShift);
            }
        }

        int bestShift = 0;
        int bestVotes = 0;
        foreach (var (shift, votes) in votesByShift)
        {
            bool better = votes > bestVotes || (votes == bestVotes && Math.Abs(shift) < Math.Abs(bestShift));
            if (IsAllowedShift(shift) && better)
            {
                bestShift = shift;
                bestVotes = votes;
            }
        }

        return bestShift;
    }

    private static void AddShiftVotes(
        IReadOnlyList<NoteEvent> notesA, IReadOnlyList<NoteEvent> notesB, Dictionary<int, int> votesByShift)
    {
        int indexA = 0;
        int indexB = 0;
        while (indexA < notesA.Count && indexB < notesB.Count)
        {
            // A muted hit casts no vote and takes no partner from a note that has a pitch.
            if (notesA[indexA].IsMuted || notesB[indexB].IsMuted)
            {
                indexA += notesA[indexA].IsMuted ? 1 : 0;
                indexB += notesB[indexB].IsMuted ? 1 : 0;
                continue;
            }

            int startA = notesA[indexA].Start;
            int startB = notesB[indexB].Start;
            if (startA != startB)
            {
                indexA += startA < startB ? 1 : 0;
                indexB += startB < startA ? 1 : 0;
                continue;
            }

            int shift = notesB[indexB].Pitch - notesA[indexA].Pitch;
            votesByShift[shift] = votesByShift.GetValueOrDefault(shift) + 1;
            indexA++;
            indexB++;
        }
    }

    private bool IsAllowedShift(int shift)
    {
        if (Settings.TransposedCopiesMatch)
        {
            return true;
        }

        return Settings.OctaveCopiesMatch && shift % MusicLimits.SemitonesPerOctave == 0;
    }

    private int[][] BuildTrackBarKeys()
    {
        var keys = new int[Music.Tracks.Count][];
        for (int trackPosition = 0; trackPosition < Music.Tracks.Count; trackPosition++)
        {
            var track = Music.Tracks[trackPosition];
            keys[trackPosition] = new int[Music.BarCount];
            for (int barIndex = 0; barIndex < Music.BarCount; barIndex++)
            {
                keys[trackPosition][barIndex] = ComputeBarKey(track, barIndex);
            }
        }

        return keys;
    }

    private int[] BuildAllTracksBarKeys(int[][] trackKeys)
    {
        var keys = new int[Music.BarCount];
        for (int barIndex = 0; barIndex < Music.BarCount; barIndex++)
        {
            var hash = new HashCode();
            foreach (var oneTrackKeys in trackKeys)
            {
                hash.Add(oneTrackKeys[barIndex]);
            }

            keys[barIndex] = hash.ToHashCode();
        }

        return keys;
    }

    /// <summary>
    /// When copies may be moved, pitches are stored relative to the bar's first note so that moved copies get the
    /// same key; octave-only matching also keeps the first note's pitch class.
    /// </summary>
    private int ComputeBarKey(TrackMusic track, int barIndex)
    {
        var notes = track.Bars[barIndex].Notes;
        if (notes.Count == 0)
        {
            return Music.Meters[barIndex].GetHashCode();
        }

        bool relativePitches = TranspositionAllowed && !track.IsDrums;
        int firstPitch = notes.FirstOrDefault(note => !note.IsMuted).Pitch;
        int basePitch = relativePitches ? firstPitch : 0;
        var hash = new HashCode();
        hash.Add(Music.Meters[barIndex]);
        if (relativePitches && !Settings.TransposedCopiesMatch)
        {
            hash.Add(((firstPitch % MusicLimits.SemitonesPerOctave) + MusicLimits.SemitonesPerOctave) % MusicLimits.SemitonesPerOctave);
        }

        foreach (var note in notes)
        {
            hash.Add(note.Start);
            hash.Add(note.Duration);
            hash.Add(note.IsMuted ? note.Pitch : note.Pitch - basePitch);
            hash.Add(note.Technique);
        }

        return hash.ToHashCode();
    }
}
