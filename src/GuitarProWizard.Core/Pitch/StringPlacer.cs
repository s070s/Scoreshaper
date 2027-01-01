using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using ChordCost = (int HarmonicsLost, int Stretch, int HighestFret, int FretSum, int Distance);

namespace GuitarProWizard.Core.Pitch;

/// <summary>Where one note goes: string (1 = lowest), fret and harmonic.</summary>
public sealed record Placement(int String, int Fret, HarmonicType HarmonicType, double HarmonicValue);

/// <summary>
/// Finds strings and frets for every note of one guitar or bass staff after a pitch change, so each note sounds at its
/// new pitch exactly. Notes joined by a tie, slide or hammer-on/pull-off must stay on one string, so such a group
/// ("chain") always moves as a whole. A tie, slide or hammer-on joins a note to the next note on its string in the same
/// voice, so a chain keeps its string to itself from its first to its last note: no other note of that voice may land on
/// the string in between. Nor may a note of another voice that sounds at the same time, unless the song already had the
/// two on one string. Each note stays on its own string when it fits there; otherwise its chain moves to the free
/// string with the lowest frets. Where a note has to move, or a chord the hand could hold (frets at most four apart) gets
/// wider, the chains that start on that beat are placed again together: natural harmonics stay natural where they can, then
/// the smallest stretch between the fretted notes, then the lowest frets. When a note finds no free string, the chains that
/// overlap with it are placed again together; when that fails too, a PitchException names the note and bar. At the end, a
/// natural harmonic that would be artificial on its string moves to another free string that has it as a natural one.
/// </summary>
internal sealed class StringPlacer
{
    /// <summary>The notes of one chain that found no place; <paramref name="IsStringHeld"/>: a string would fit them, but other notes hold it.</summary>
    public sealed record StuckNotes(IReadOnlyList<Note> Notes, bool IsStringHeld);

    private readonly Staff staff;
    private readonly string trackName;
    private readonly int semitones;
    private readonly int[] newOpenPitches;
    private readonly int fretLimit;
    private readonly int stringShift;
    private readonly int transposition;
    private readonly List<Chain> chains = [];
    private readonly List<Beat> beatsInOrder = [];
    /// <summary>The chain of every note and the note's place in it.</summary>
    private readonly Dictionary<Note, (Chain Chain, int Index)> chainPlaces = [];
    private readonly Dictionary<Beat, Dictionary<int, Chain>> stringsInUse = [];
    /// <summary>The beats of each voice in time order, across all bars, and each beat's voice and place in that order.</summary>
    private readonly Dictionary<int, List<Beat>> beatsByVoice = [];
    private readonly Dictionary<Beat, (int Voice, int Position)> beatPlaces = [];
    /// <summary>The beats of the other voices that sound during a beat; found once for each bar.</summary>
    private readonly Dictionary<Beat, List<Beat>> overlappingBeats = [];

    private sealed class NoteSpot
    {
        public required Note Note { get; init; }
        public required int Target { get; init; }
        public required int BarNumber { get; init; }
    }

    private sealed class Chain
    {
        public List<NoteSpot> Spots { get; } = [];
        public int OriginalString { get; set; }
        public int AssignedString { get; set; } = NoString;
        public List<Placement> Placements { get; set; } = [];

        /// <summary>The beats where the chain holds its string: from its first to its last note in its voice.</summary>
        public List<Beat> HeldBeats { get; set; } = [];
    }

    private const int NoString = -1;
    // The search for strings stops here, so no song hangs.
    private const int MostSearchedChains = 200;

    /// <param name="newOpenPitches">Open string pitches with the capo, lowest string first (index 0 = string 1).</param>
    /// <param name="stringShift">Strings added at the low end (minus = taken off): a note's own string now has that many more in its number.</param>
    /// <param name="newTransposition">The transposition of the staff the notes go to, when that is not the staff they are read from.</param>
    public StringPlacer(Staff staff, string trackName, int semitones, int[] newOpenPitches, int fretLimit, int stringShift = 0, int? newTransposition = null)
    {
        this.staff = staff;
        this.trackName = trackName;
        this.semitones = semitones;
        this.newOpenPitches = newOpenPitches;
        this.fretLimit = fretLimit;
        this.stringShift = stringShift;
        transposition = newTransposition ?? (int)staff.TranspositionPitch;
    }

    /// <summary>The new place of every note of the staff.</summary>
    public Dictionary<Note, Placement> PlaceAll()
    {
        foreach (var chain in PlaceChains())
        {
            var stuck = FirstStuckSpot(chain);
            throw new PitchException(Problem(chain, stuck, StringsByPreference(chain).Count > 0), stuck.BarNumber, stuck.Target);
        }

        KeepChordsInTheHand();
        KeepHarmonicsNatural();
        KeepFingeredNotesFretted();
        var result = new Dictionary<Note, Placement>();
        foreach (var chain in chains)
        {
            for (int index = 0; index < chain.Spots.Count; index++)
            {
                result[chain.Spots[index].Note] = chain.Placements[index];
            }
        }

        return result;
    }

    /// <summary>Every chain that finds no place, where <see cref="PlaceAll"/> stops at the first one. Use one or the other on a placer.</summary>
    public List<StuckNotes> FindStuckNotes() =>
        [.. PlaceChains().Select(chain => new StuckNotes([.. chain.Spots.Select(spot => spot.Note)], StringsByPreference(chain).Count > 0))];

    /// <summary>Gives every chain a string; returns the chains that found none, in the order they were tried.</summary>
    private IEnumerable<Chain> PlaceChains()
    {
        BuildChains();
        var waiting = chains.Where(chain => !TryAssign(chain, chain.OriginalString)).ToList();
        foreach (var chain in waiting)
        {
            // Placing one waiting chain together with its neighbours may have placed this one already.
            if (chain.AssignedString == NoString && !TryPlaceMovedChain(chain))
            {
                yield return chain;
            }
        }
    }

    // ----- Chains -----

    private void BuildChains()
    {
        var chainOf = new Dictionary<Note, Chain>();
        foreach (var bar in staff.Bars)
        {
            RememberOverlaps(bar);
            foreach (var beat in bar.Voices.SelectMany(voice => voice.Beats))
            {
                RememberBeatPlace(beat);
                foreach (var note in beat.Notes.Where(note => note.IsStringed))
                {
                    // A tied note sounds at its tie's first note, so it gets that note's new pitch (and fret).
                    int target = (int)MusicReader.TieStart(note).RealValue + semitones;
                    var spot = new NoteSpot { Note = note, Target = target, BarNumber = (int)bar.Index + 1 };
                    var chain = LinkedChain(note, chainOf) ?? NewChain(note);
                    chain.Spots.Add(spot);
                    chainOf[note] = chain;
                }
            }
        }

        chains.ForEach(chain => chain.HeldBeats = HeldBeats(chain));
        foreach (var chain in chains)
        {
            for (int index = 0; index < chain.Spots.Count; index++)
            {
                chainPlaces[chain.Spots[index].Note] = (chain, index);
            }
        }
    }

    private void RememberBeatPlace(Beat beat)
    {
        int voice = (int)beat.Voice.Index;
        if (!beatsByVoice.TryGetValue(voice, out var beats))
        {
            beats = [];
            beatsByVoice[voice] = beats;
        }

        beatPlaces[beat] = (voice, beats.Count);
        beats.Add(beat);
        beatsInOrder.Add(beat);
    }

    private void RememberOverlaps(Bar bar)
    {
        foreach (var (first, second) in VoiceOverlaps.Of(bar))
        {
            AddOverlap(first, second);
            AddOverlap(second, first);
        }
    }

    private void AddOverlap(Beat beat, Beat other)
    {
        if (!overlappingBeats.TryGetValue(beat, out var others))
        {
            others = [];
            overlappingBeats[beat] = others;
        }

        others.Add(other);
    }

    private IEnumerable<Beat> Overlapping(Beat beat) => overlappingBeats.TryGetValue(beat, out var others) ? others : [];

    /// <summary>Every beat of the chain's voice from its first to its last note; just its own beats when it spans voices.</summary>
    private List<Beat> HeldBeats(Chain chain)
    {
        var places = chain.Spots.Select(spot => beatPlaces[spot.Note.Beat]).ToList();
        if (places.Select(place => place.Voice).Distinct().Count() != 1)
        {
            return chain.Spots.Select(spot => spot.Note.Beat).Distinct().ToList();
        }

        int first = places.Min(place => place.Position);
        int last = places.Max(place => place.Position);
        return beatsByVoice[places[0].Voice].GetRange(first, last - first + 1);
    }

    private Chain NewChain(Note note)
    {
        var chain = new Chain { OriginalString = (int)note.String + stringShift };
        chains.Add(chain);
        return chain;
    }

    /// <summary>
    /// The chain of the notes this one is tied, slid or hammered from (they always come earlier). When those notes
    /// belong to different chains, the chains become one.
    /// </summary>
    private Chain? LinkedChain(Note note, Dictionary<Note, Chain> chainOf)
    {
        // Only links on the same string count; some files join notes on two strings, which no string could hold.
        Note?[] earlierNotes = [note.TieOrigin, note.SlideOrigin, note.HammerPullOrigin];
        var linked = earlierNotes
            .Where(earlier => earlier != null && earlier.String == note.String && chainOf.ContainsKey(earlier))
            .Select(earlier => chainOf[earlier!])
            .Distinct()
            .ToList();
        if (linked.Count == 0)
        {
            return null;
        }

        var kept = linked[0];
        foreach (var other in linked.Skip(1))
        {
            kept.Spots.AddRange(other.Spots);
            other.Spots.ForEach(spot => chainOf[spot.Note] = kept);
            chains.Remove(other);
        }

        return kept;
    }

    // ----- Choosing strings -----

    /// <summary>Gives the chain this string when every note fits on it and the string is free at each of its beats.</summary>
    private bool TryAssign(Chain chain, int stringNumber)
    {
        var placements = PlacementsOn(chain, stringNumber);
        if (placements == null || !IsFree(chain, stringNumber))
        {
            return false;
        }

        Take(chain, stringNumber, placements);
        return true;
    }

    private bool TryPlaceMovedChain(Chain chain)
    {
        var fittingStrings = StringsByPreference(chain);
        foreach (int stringNumber in fittingStrings)
        {
            if (TryAssign(chain, stringNumber))
            {
                return true;
            }
        }

        // A string is fitting but taken: move the one chain that holds it to another free string, if it can go.
        foreach (int stringNumber in fittingStrings)
        {
            if (TryMakeRoom(chain, stringNumber) && TryAssign(chain, stringNumber))
            {
                return true;
            }
        }

        return fittingStrings.Count > 0 && TryPlaceWithNeighbours(chain);
    }

    /// <summary>Strings where every note of the chain fits, the lowest highest-fret first, then the nearest to the old string.</summary>
    private List<int> StringsByPreference(Chain chain)
    {
        var fitting = new List<(int String, int HighestFret)>();
        for (int stringNumber = 1; stringNumber <= newOpenPitches.Length; stringNumber++)
        {
            var placements = PlacementsOn(chain, stringNumber);
            if (placements != null)
            {
                fitting.Add((stringNumber, placements.Max(placement => placement.Fret)));
            }
        }

        return fitting
            .OrderBy(candidate => candidate.HighestFret)
            .ThenBy(candidate => Math.Abs(candidate.String - chain.OriginalString))
            .Select(candidate => candidate.String)
            .ToList();
    }

    private bool TryMakeRoom(Chain chain, int stringNumber)
    {
        var blockers = Blockers(chain, stringNumber).Distinct().ToList();
        if (blockers.Count != 1)
        {
            return false;
        }

        var blocker = blockers[0];
        Release(blocker);
        // The blocker must not take the string the waiting chain needs.
        foreach (int otherString in StringsByPreference(blocker).Where(other => other != stringNumber))
        {
            if (TryAssign(blocker, otherString))
            {
                return true;
            }
        }

        // No other place: the blocker goes back where it was.
        TryAssign(blocker, stringNumber);
        return false;
    }

    private bool IsFree(Chain chain, int stringNumber) => !Blockers(chain, stringNumber).Any();

    /// <summary>The other chains that use this string while the chain would hold it, in its own voice or in another one.</summary>
    private IEnumerable<Chain> Blockers(Chain chain, int stringNumber)
    {
        var atItsBeats = chain.HeldBeats.Select(beat => HolderAt(beat, stringNumber));
        // Two voices the song already had on one string stay allowed to share one.
        var inOtherVoices = chain.HeldBeats.SelectMany(Overlapping)
            .Select(beat => HolderAt(beat, stringNumber))
            .Where(holder => holder?.OriginalString != chain.OriginalString);
        return atItsBeats.Concat(inOtherVoices).OfType<Chain>().Where(holder => holder != chain);
    }

    private Chain? HolderAt(Beat beat, int stringNumber) => stringsInUse.GetValueOrDefault(beat)?.GetValueOrDefault(stringNumber);

    private void Take(Chain chain, int stringNumber, List<Placement> placements)
    {
        chain.AssignedString = stringNumber;
        chain.Placements = placements;
        foreach (var beat in chain.HeldBeats)
        {
            if (!stringsInUse.TryGetValue(beat, out var used))
            {
                used = [];
                stringsInUse[beat] = used;
            }

            used[stringNumber] = chain;
        }
    }

    private void Release(Chain chain)
    {
        foreach (var beat in chain.HeldBeats)
        {
            stringsInUse[beat].Remove(chain.AssignedString);
        }

        chain.AssignedString = NoString;
        chain.Placements = [];
    }

    // ----- Choosing the strings of several chains together -----

    /// <summary>
    /// Places every chain that overlaps with this one, directly or through others, again; false leaves them as they were.
    /// The chains of its own voice are tried first, so the other voice only moves when it has to.
    /// </summary>
    private bool TryPlaceWithNeighbours(Chain waiting)
    {
        var ownVoice = ConnectedChains(waiting, chain => chain.HeldBeats);
        if (TryPlaceGroup(ownVoice))
        {
            return true;
        }

        var allVoices = ConnectedChains(waiting, BeatsInReach);
        // With no other voice in reach the second search would only repeat the first.
        return allVoices.Count > ownVoice.Count && TryPlaceGroup(allVoices);
    }

    private IEnumerable<Beat> BeatsInReach(Chain chain) => chain.HeldBeats.Concat(chain.HeldBeats.SelectMany(Overlapping));

    private bool TryPlaceGroup(List<Chain> group)
    {
        var present = group.Where(chain => chain.AssignedString != NoString).Select(chain => (Chain: chain, String: chain.AssignedString)).ToList();
        present.ForEach(entry => Release(entry.Chain));
        var beats = group.SelectMany(chain => chain.Spots.Select(spot => spot.Note.Beat)).Distinct().ToList();
        var best = BestStrings(group, beats);
        if (best is null)
        {
            present.ForEach(entry => TryAssign(entry.Chain, entry.String));
            return false;
        }

        AssignAll(group, best.Value.Strings);
        return true;
    }

    /// <summary>The chains held on a beat that this one or another of them reaches, the earliest first.</summary>
    private List<Chain> ConnectedChains(Chain start, Func<Chain, IEnumerable<Beat>> reach)
    {
        var group = new HashSet<Chain> { start };
        var covered = new HashSet<Beat>(reach(start));
        List<Chain> more;
        do
        {
            more = chains.Where(chain => !group.Contains(chain) && chain.HeldBeats.Any(covered.Contains)).ToList();
            group.UnionWith(more);
            more.ForEach(chain => covered.UnionWith(reach(chain)));
        }
        while (more.Count > 0);

        return group
            .OrderBy(chain => chain.HeldBeats[0].Voice.Bar.Index)
            .ThenBy(chain => chain.HeldBeats[0].PlaybackStart)
            .ThenBy(chain => beatPlaces[chain.HeldBeats[0]].Position)
            .ToList();
    }

    /// <summary>
    /// Beat by beat: a chord the chains starting there can hold closer to the hand is placed there. Chains held from earlier
    /// beats stay, and so does every beat where nothing moved and the chord is no wider than the hand or than it was.
    /// </summary>
    private void KeepChordsInTheHand()
    {
        var startingAt = chains.ToLookup(chain => chain.HeldBeats[0]);
        foreach (var beat in beatsInOrder)
        {
            var starting = startingAt[beat].ToList();
            if (starting.Count > 0)
            {
                PlaceChordAgain(beat, starting);
            }
        }
    }

    private void PlaceChordAgain(Beat beat, List<Chain> starting)
    {
        bool hasMoved = starting.Any(chain => chain.AssignedString != chain.OriginalString);
        var present = CostOf(starting, [beat]);
        bool grewTooWide = present.Stretch > ChordSearch.HandStretch
            && ChordSearch.StretchOf(beat.Notes.Where(note => !note.IsDead).Select(note => (int)note.Fret)) <= ChordSearch.HandStretch;
        if (!hasMoved && !grewTooWide)
        {
            return;
        }

        var presentStrings = starting.Select(chain => chain.AssignedString).ToArray();
        starting.ForEach(Release);
        var best = BestStrings(starting, [beat]);
        bool isBetter = best is { } found && (hasMoved
            ? Comparer<ChordCost>.Default.Compare(found.Cost, present) < 0
            : (found.Cost.HarmonicsLost, found.Cost.Stretch).CompareTo((present.HarmonicsLost, present.Stretch)) < 0);
        AssignAll(starting, isBetter ? best!.Value.Strings : presentStrings);
    }

    /// <summary>The best strings for these unplaced chains, judged on these beats; null when none were found. Leaves the chains unplaced.</summary>
    private (ChordCost Cost, int[] Strings)? BestStrings(IReadOnlyList<Chain> free, IReadOnlyList<Beat> beats)
    {
        if (free.Count > MostSearchedChains)
        {
            return null;
        }

        var choices = free.Select(chain => StringsByPreference(chain).Select(number => (Number: number, Placements: PlacementsOn(chain, number)!)).ToList()).ToList();
        var best = ChordSearch.Best(
            choices,
            (index, choice) =>
            {
                if (!IsFree(free[index], choice.Number))
                {
                    return false;
                }

                Take(free[index], choice.Number, choice.Placements);
                return true;
            },
            (index, _) => Release(free[index]),
            _ => CostOf(free, beats));
        return best is { } found ? (found.Cost, found.Chosen.Select(choice => choice.Number).ToArray()) : null;
    }

    private void AssignAll(IReadOnlyList<Chain> group, int[] strings)
    {
        for (int index = 0; index < group.Count; index++)
        {
            TryAssign(group[index], strings[index]);
        }
    }

    /// <summary>How good the present strings are, smaller first: natural harmonics lost, widest stretch, highest fret of the chosen chains, all frets, strings moved.</summary>
    private ChordCost CostOf(IReadOnlyList<Chain> chosen, IReadOnlyList<Beat> beats)
    {
        int harmonicsLost = 0;
        int stretch = 0;
        int fretSum = 0;
        foreach (var beat in beats)
        {
            var frets = new List<int>();
            foreach (var note in beat.Notes.Where(note => note.IsStringed))
            {
                var (chain, index) = chainPlaces[note];
                var placement = chain.Placements[index];
                harmonicsLost += note.HarmonicType == HarmonicType.Natural && placement.HarmonicType != HarmonicType.Natural ? 1 : 0;
                if (!note.IsDead)
                {
                    frets.Add(placement.Fret);
                }
            }

            stretch = Math.Max(stretch, ChordSearch.StretchOf(frets));
            fretSum += frets.Sum();
        }

        int highestFret = chosen.Max(chain => chain.Placements.Max(placement => placement.Fret));
        int distance = chosen.Sum(chain => Math.Abs(chain.AssignedString - chain.OriginalString));
        return (harmonicsLost, stretch, highestFret, fretSum, distance);
    }

    // ----- Natural harmonics -----

    /// <summary>The sentence about the natural harmonics that these places turn into artificial ones, or "". Call before the notes move.</summary>
    public static string ArtificialHarmonicsSentence(Dictionary<Note, Placement> placements)
    {
        int count = placements.Count(entry => !entry.Key.IsTieDestination && IsNaturalLost(entry.Key, entry.Value));
        return count switch
        {
            0 => "",
            1 => "1 natural harmonic became an artificial harmonic, because the new strings do not have it.",
            _ => $"{count} natural harmonics became artificial harmonics, because the new strings do not have them.",
        };
    }

    private static bool IsNaturalLost(Note note, Placement placement) =>
        note.HarmonicType == HarmonicType.Natural && placement.HarmonicType != HarmonicType.Natural;

    private static bool LosesNatural(Chain chain, List<Placement> placements) =>
        chain.Spots.Select((spot, index) => IsNaturalLost(spot.Note, placements[index])).Any(isLost => isLost);

    /// <summary>
    /// Runs after every note has its string, so no other note is pushed away. Only a chain that holds nothing but natural harmonics moves,
    /// so a note without a harmonic stays where it is.
    /// </summary>
    private void KeepHarmonicsNatural()
    {
        var turned = chains.Where(chain => chain.Spots.All(spot => MusicReader.TieStart(spot.Note).HarmonicType == HarmonicType.Natural)
            && LosesNatural(chain, chain.Placements));
        foreach (var chain in turned)
        {
            MoveToNaturalString(chain);
        }
    }

    /// <summary>The nearest free string that keeps every harmonic natural and the beat in the hand; else the chain stays.</summary>
    private void MoveToNaturalString(Chain chain) => MoveToAnotherString(chain, placements => !LosesNatural(chain, placements));

    // ----- Bent, shaken and slid notes -----

    /// <summary>
    /// Runs last: a chain with a note a finger has to hold leaves an open string when another free string frets it and the beat stays in the
    /// hand; else it stays.
    /// </summary>
    private void KeepFingeredNotesFretted()
    {
        foreach (var chain in chains.Where(chain => LeavesAFingeredNoteOpen(chain, chain.Placements)).ToList())
        {
            MoveToAnotherString(chain, placements => !LeavesAFingeredNoteOpen(chain, placements) && !LosesNatural(chain, placements));
        }
    }

    private static bool LeavesAFingeredNoteOpen(Chain chain, List<Placement> placements) =>
        chain.Spots.Select((spot, index) => placements[index].Fret == 0 && FingerNeed.Of(spot.Note)).Any(isOpen => isOpen);

    /// <summary>The nearest free string whose places are good and keep the beat in the hand; else the chain stays.</summary>
    private void MoveToAnotherString(Chain chain, Func<List<Placement>, bool> isGood)
    {
        var beats = chain.Spots.Select(spot => spot.Note.Beat).Distinct().ToList();
        var stretchesBefore = beats.Select(StretchAt).ToList();
        int presentString = chain.AssignedString;
        var presentPlacements = chain.Placements;
        Release(chain);
        var otherStrings = Enumerable.Range(1, newOpenPitches.Length)
            .Where(number => number != presentString)
            .OrderBy(number => Math.Abs(number - chain.OriginalString));
        foreach (int stringNumber in otherStrings)
        {
            var placements = PlacementsOn(chain, stringNumber);
            if (placements == null || !isGood(placements) || !IsFree(chain, stringNumber))
            {
                continue;
            }

            Take(chain, stringNumber, placements);
            if (StaysInTheHand(beats, stretchesBefore))
            {
                return;
            }

            Release(chain);
        }

        Take(chain, presentString, presentPlacements);
    }

    /// <summary>Every beat is no wider than the hand, or no wider than it was.</summary>
    private bool StaysInTheHand(List<Beat> beats, List<int> stretchesBefore) =>
        beats.Select((beat, index) => StretchAt(beat) <= Math.Max(ChordSearch.HandStretch, stretchesBefore[index])).All(stays => stays);

    private int StretchAt(Beat beat) =>
        ChordSearch.StretchOf(beat.Notes.Where(note => note.IsStringed && !note.IsDead).Select(PlacedFret));

    private int PlacedFret(Note note)
    {
        var (chain, index) = chainPlaces[note];
        return chain.Placements[index].Fret;
    }

    // ----- One note on one string -----

    /// <summary>Where each note of the chain goes on this string, or null when one of them does not fit there.</summary>
    private List<Placement>? PlacementsOn(Chain chain, int stringNumber)
    {
        if (stringNumber < 1 || stringNumber > newOpenPitches.Length)
        {
            return null;
        }

        var placements = new List<Placement>(chain.Spots.Count);
        foreach (var spot in chain.Spots)
        {
            var placement = PlacementOn(spot, stringNumber);
            if (placement == null)
            {
                return null;
            }

            placements.Add(placement);
        }

        return placements;
    }

    /// <summary>
    /// The fret (and harmonic) that sounds the target pitch on this string. alphaTab's sounding pitch is
    /// fret + open string + harmonic − staff transposition; a natural harmonic ignores the fret and sounds at
    /// open string + harmonic, so it moves to the harmonic place that gives the new pitch, or becomes an
    /// artificial harmonic (fretted note + the same harmonic) when the open string has no such place.
    /// </summary>
    private Placement? PlacementOn(NoteSpot spot, int stringNumber)
    {
        var note = spot.Note;
        var placement = WantedPlacement(spot, stringNumber);
        if (note.IsDead)
        {
            // A dead note has no pitch; it stays on its string (or the chain's string) at the nearest fret.
            return placement with { Fret = Math.Clamp(placement.Fret, 0, fretLimit) };
        }

        return FitsFrets(placement, note, newOpenPitches[stringNumber - 1]) ? placement : null;
    }

    /// <summary>The fret and harmonic the string would need, also when that is off its frets.</summary>
    private Placement WantedPlacement(NoteSpot spot, int stringNumber)
    {
        var note = spot.Note;
        // A tied note holds the note it is tied from (for example a harmonic), so that note decides its fret.
        var heldNote = MusicReader.TieStart(note);
        int open = newOpenPitches[stringNumber - 1];
        int written = spot.Target + transposition;
        int harmonicAbove = HarmonicPitches.Above(heldNote.HarmonicValue);
        Placement placement;
        if (heldNote.HarmonicType == HarmonicType.None)
        {
            placement = new Placement(stringNumber, written - open, HarmonicType.None, heldNote.HarmonicValue);
        }
        else if (heldNote.HarmonicType == HarmonicType.Natural)
        {
            placement = NaturalHarmonicPlacement(heldNote, stringNumber, written - open, harmonicAbove);
        }
        else
        {
            placement = new Placement(stringNumber, written - open - harmonicAbove, heldNote.HarmonicType, heldNote.HarmonicValue);
            placement = NaturalAgain(heldNote, placement, harmonicAbove);
        }

        bool hasTheHeldHarmonic = note.HarmonicType == heldNote.HarmonicType && note.HarmonicValue == heldNote.HarmonicValue;
        if (heldNote != note && !hasTheHeldHarmonic)
        {
            // A tied note with other harmonic marks than the held note keeps them; only its fret follows.
            placement = placement with { HarmonicType = note.HarmonicType, HarmonicValue = note.HarmonicValue };
        }

        return placement;
    }

    private static Placement NaturalHarmonicPlacement(Note note, int stringNumber, int aboveOpen, int harmonicAbove)
    {
        if (harmonicAbove == aboveOpen)
        {
            return new Placement(stringNumber, (int)note.Fret, HarmonicType.Natural, note.HarmonicValue);
        }

        if (HarmonicPitches.TryNaturalNode(aboveOpen, out int nodeFret))
        {
            return new Placement(stringNumber, nodeFret, HarmonicType.Natural, nodeFret);
        }

        return new Placement(stringNumber, aboveOpen - harmonicAbove, HarmonicType.Artificial, note.HarmonicValue);
    }

    /// <summary>
    /// An artificial harmonic that comes down to the open string would be fretted nowhere, so it is a natural one, touched at the fret its value
    /// names (3.2 gives 3). This is how a natural harmonic comes back when the old tuning is set again. One that stood on fret 0 already stays.
    /// </summary>
    private Placement NaturalAgain(Note note, Placement placement, int harmonicAbove)
    {
        bool comesToTheOpenString = note.HarmonicType == HarmonicType.Artificial && placement.Fret == 0 && note.Fret != 0 && harmonicAbove > 0;
        int touchedFret = (int)Math.Round(note.HarmonicValue, MidpointRounding.AwayFromZero);
        if (!comesToTheOpenString || !IsOnTheFrets(touchedFret))
        {
            return placement;
        }

        return placement with { Fret = touchedFret, HarmonicType = HarmonicType.Natural };
    }

    private bool FitsFrets(Placement placement, Note note, int open)
    {
        return IsOnTheFrets(placement.Fret) && (!note.IsTrill || IsOnTheFrets(TrillFret(note, open)));
    }

    private bool IsOnTheFrets(int fret) => fret >= 0 && fret <= fretLimit;

    // The trill's second note is stored as a pitch (fret + open string), so it moves with the note.
    private int TrillFret(Note note, int open) => (int)note.TrillValue + semitones + transposition - (int)staff.TranspositionPitch - open;

    // ----- Messages -----

    /// <summary>The note a message names: the first one of the chain that fits no string at all, else the chain's first.</summary>
    private NoteSpot FirstStuckSpot(Chain chain) => chain.Spots.FirstOrDefault(candidate => FirstFittingString(candidate) == NoString) ?? chain.Spots[0];

    private string Problem(Chain chain, NoteSpot spot, bool hasFittingString)
    {
        string where = $"Bar {spot.BarNumber}, track \"{trackName}\"";
        string noteName = NoteNames.ToName(spot.Target);
        if (hasFittingString)
        {
            return $"{where}: the note {noteName} has no free string (other notes at the same time use the strings where it fits).";
        }

        int lowestOpen = newOpenPitches.Min() - transposition;
        if (spot.Target < lowestOpen)
        {
            return $"{where}: the note {noteName} cannot be played after this change (it is lower than the lowest string).";
        }

        int highestPlayable = newOpenPitches.Max() - transposition + fretLimit;
        if (spot.Target > highestPlayable)
        {
            return $"{where}: the note {noteName} would be higher than fret {fretLimit}, the highest this track can play.";
        }

        if (FirstFittingString(spot) == NoString)
        {
            return $"{where}: the note {noteName} {WhyNoStringHolds(spot)}";
        }

        return $"{where}: the note {noteName} cannot be played after this change " +
            "(it belongs to tied or slid notes that must stay on one string, and no string holds them all).";
    }

    /// <summary>Why a note within the track's range fits no string: its trill's second note, or its harmonic.</summary>
    private string WhyNoStringHolds(NoteSpot spot)
    {
        // The trill's frets on the strings where the note itself would fit.
        var trillFrets = Enumerable.Range(1, newOpenPitches.Length)
            .Where(number => spot.Note.IsTrill && IsOnTheFrets(WantedPlacement(spot, number).Fret))
            .Select(number => TrillFret(spot.Note, newOpenPitches[number - 1]))
            .ToList();
        if (trillFrets.Any(fret => fret > fretLimit))
        {
            return $"cannot be played after this change (its trill would go above fret {fretLimit}).";
        }

        if (trillFrets.Any(fret => fret < 0))
        {
            return "cannot be played after this change (its trill would go below the open string).";
        }

        return MusicReader.TieStart(spot.Note).HarmonicType == HarmonicType.None
            ? "cannot be played after this change (no string of the tuning reaches it)."
            : "cannot be played: this harmonic has no place on any string after the change.";
    }

    private int FirstFittingString(NoteSpot spot)
    {
        for (int stringNumber = 1; stringNumber <= newOpenPitches.Length; stringNumber++)
        {
            if (PlacementOn(spot, stringNumber) != null)
            {
                return stringNumber;
            }
        }

        return NoString;
    }
}
