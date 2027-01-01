using AlphaTab.Model;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Makes the new beats of one bar from the planned <see cref="LayoutBeat"/>s: each beat cut at the bar line and into written values, tied pieces,
/// rests in the gaps (<see cref="RestGrouping"/>), and the beat-level things of the old beat that started at the same tick. The things bound to a
/// tick (dynamics, text, chord, lyrics, automations) stay at their tick: a rest or tied piece is split there when no beat starts there any more.
/// A dead slap, a beat that sounds without notes, keeps its place and length until a note covers it.
/// The effects bound to a note (<see cref="BeatEffects"/>) go with the note. A note the edit left alone keeps its old tied parts. Makes beats only; <see cref="VoiceLayout"/> puts them in the song.
/// </summary>
internal sealed class LayoutWriter(Staff staff, IReadOnlyList<LayoutBeat> beats, double firstBeatId)
{
    private const int NoTuplet = -1; // alphaTab's value for a beat that is not in a tuplet

    private double nextBeatId = firstBeatId;
    private List<Beat> lastBuilt = [];

    /// <summary>The harmonics the written notes lost, for the notice line.</summary>
    public HarmonicLosses Harmonics { get; } = new();

    private long[]? latestEndUpTo;

    /// <summary>The written starts where a change of loudness still counts, because a note stays there; null = every old beat with notes.</summary>
    public IReadOnlySet<long>? KeptPlaces { get; init; }

    /// <summary>One written beat: where it starts, its value, the beat it belongs to (null = a rest), and whether it opens or closes that beat's tie chain.</summary>
    private sealed record Piece(long Start, Duration Duration, int Dots, LayoutBeat? Beat, bool IsFirst, bool IsLast, TupletCell? InCell = null);

    /// <summary>A dead slap of the bar: where it starts and ends (offsets from the bar start) and how it is written.</summary>
    private sealed record DeadSlap(int From, int To, Duration Duration, int Dots);

    /// <summary>The new beats of the bar, in order. <paramref name="beatsNow"/> are the bar's beats now, by their start tick.</summary>
    public List<Beat> BuildBar(BarSpan bar, Voice voice, IReadOnlyDictionary<long, Beat> beatsNow)
    {
        var oldBeats = AtNewTicks(bar, beatsNow);
        var slaps = DeadSlapsOf(bar, beatsNow);
        var pieces = PiecesOf(bar, TickMarkOffsets(bar, oldBeats), slaps);
        bool hasNotes = pieces.Any(piece => piece.Beat is not null);
        if (!hasNotes && slaps.Count == 0 && voice.Index > 0)
        {
            // A voice after the first with no notes (and no slaps) is an empty voice, as alphaTab and the Editor make it.
            return [NewBeat(voice, new Beat { IsEmpty = true }, Duration.Quarter, 0)];
        }

        var made = new List<Beat>();
        Beat? continuationStyle = null;
        for (int index = 0; index < pieces.Count; index++)
        {
            var piece = pieces[index];
            oldBeats.TryGetValue(piece.Start, out var old);
            var style = StyleFor(piece, old, ref continuationStyle);
            style.IsLegatoOrigin = SlurMarkBefore(index + 1 < pieces.Count ? pieces[index + 1].Start : bar.End, oldBeats);
            if (old is null)
            {
                TakeWhatGoesOn(style, SoundingAt(piece.Start, oldBeats), BeatBeforeNew(made, bar, voice));
            }

            // A rest keeps the marks it had (a golpe or dead slap on a rest); a rest where notes were gets none of theirs.
            var restEffects = old is { Notes.Count: 0 } ? BeatEffects.Of(old) : null;
            BeatEffects.Apply(style, EffectsOf(piece) ?? restEffects);
            // The notes are heard instead of a slap: a beat cannot play both.
            style.DeadSlapped &= piece.Beat is null;
            var beat = NewBeat(voice, style, piece.Duration, piece.Dots);
            AddNotes(beat, piece);
            // The style is a copy of the old beat at this tick, so a plain piece must not keep the tuplet the old beat had.
            beat.TupletNumerator = piece.InCell?.Notes ?? NoTuplet;
            beat.TupletDenominator = piece.InCell?.InTimeOf ?? NoTuplet;
            // A break or join stands on the last piece of a cut note only.
            if (!piece.IsLast && piece.Beat is not null)
            {
                beat.BeamingMode = BeatBeamingMode.Auto;
            }

            BeamTool.AfterNewLength(beat, made.LastOrDefault());
            made.Add(beat);
        }

        CarrySlurOverTies(pieces, made, bar, voice);
        lastBuilt = made;
        return made;
    }

    // ----- Old beats that are written at another tick -----

    /// <summary>
    /// The old beats by the tick they are written at now. It differs from the tick they were read at only off the 64th grid, on a place of a
    /// tuplet group that is not written any more: the beat of an untouched note goes with its note, any other beat with marks to the nearest 64th.
    /// </summary>
    private Dictionary<long, Beat> AtNewTicks(BarSpan bar, IReadOnlyDictionary<long, Beat> beatsNow)
    {
        var inBar = BeatsInBar(bar).ToList();
        var groups = inBar.Select(beat => beat.Cell).OfType<TupletCell>().Distinct().ToList();
        var noteTicks = NewTicksOfUntouched(inBar);
        var moved = new Dictionary<long, Beat>(beatsNow);
        foreach (var (tick, old) in beatsNow.OrderBy(entry => entry.Key))
        {
            long? wanted = NewTickOf(bar, tick, old, noteTicks);
            if (wanted is not { } newTick || newTick == tick || groups.Any(group => group.IsOnPlace(tick)))
            {
                continue;
            }

            bool isTaken = moved.TryGetValue(newTick, out var there) && HasTickMarks(there);
            if (!isTaken)
            {
                moved.Remove(tick);
                moved[newTick] = old;
            }
        }

        return moved;
    }

    /// <summary>Where the untouched notes of the bar were read from, and the tick their beat starts at now.</summary>
    private static Dictionary<long, long> NewTicksOfUntouched(IEnumerable<LayoutBeat> inBar)
    {
        var ticks = new Dictionary<long, long>();
        var untouched = inBar.SelectMany(beat => beat.Notes.Where(planned => planned.IsAsRead && !planned.IsContinuation).Select(planned => (planned.Note, beat.Start)));
        foreach (var (note, start) in untouched)
        {
            ticks.TryAdd(note.WrittenStart, start);
        }

        return ticks;
    }

    private static long? NewTickOf(BarSpan bar, long tick, Beat old, Dictionary<long, long> noteTicks)
    {
        if (noteTicks.TryGetValue(tick, out long noteTick))
        {
            return noteTick;
        }

        long steps = (long)Math.Round((tick - bar.Start) / (double)LayoutPlanner.GridTicks, MidpointRounding.AwayFromZero);
        return HasTickMarks(old) ? bar.Start + (steps * LayoutPlanner.GridTicks) : null;
    }

    private static List<DeadSlap> DeadSlapsOf(BarSpan bar, IReadOnlyDictionary<long, Beat> beatsNow) =>
        [.. beatsNow.Where(entry => entry.Value.DeadSlapped && entry.Value.Notes.Count == 0).OrderBy(entry => entry.Key).Select(entry =>
        {
            int from = (int)(entry.Key - bar.Start);
            int length = (int)Math.Round(TupletTime.ExactDuration(entry.Value));
            return new DeadSlap(from, from + length, entry.Value.Duration, (int)entry.Value.Dots);
        })];

    // ----- What goes on through time -----

    /// <summary>
    /// A beat that no old beat started is no blank beat: it keeps the loudness of the beat before it (else a stray mark is drawn, R3-D03-007),
    /// and the hairpin and octave line of the old beat that sounded at its start (else the line breaks in two, R4-E14-004).
    /// <see cref="RhythmCommand.GiveRunningMarks(Beat)"/> is not used: it wants the mark on both sides, so the last beat of a line would lose it.
    /// </summary>
    private static void TakeWhatGoesOn(Beat beat, Beat? sounding, Beat? before)
    {
        beat.Crescendo = sounding?.Crescendo ?? CrescendoType.None;
        beat.Ottava = sounding?.Ottava ?? Ottavia.Regular;
        if (before is not null)
        {
            beat.Dynamics = before.Dynamics;
        }
    }

    private static Beat? SoundingAt(long tick, IReadOnlyDictionary<long, Beat> oldBeats) =>
        oldBeats.Where(entry => entry.Key < tick).OrderByDescending(entry => entry.Key).Select(entry => entry.Value).FirstOrDefault();

    /// <summary>
    /// A new beat takes the slur mark of the last old beat that started before its end: a note drawn inside a slur does not cut it, and a beat that
    /// swallows the end of a slur ends it (R5-F01-002).
    /// </summary>
    private static bool SlurMarkBefore(long end, IReadOnlyDictionary<long, Beat> oldBeats) => SoundingAt(end, oldBeats)?.IsLegatoOrigin == true;

    /// <summary>The tied pieces before the last one of a note have the mark when a slur comes into the note or goes on out of it, so it reaches the end of the tie.</summary>
    private void CarrySlurOverTies(List<Piece> pieces, List<Beat> made, BarSpan bar, Voice voice)
    {
        var chains = Enumerable.Range(0, pieces.Count).Where(index => pieces[index].Beat is not null).GroupBy(index => pieces[index].Beat);
        foreach (var chain in chains.Where(chain => chain.Count() > 1))
        {
            int first = chain.First();
            var before = first > 0 ? made[first - 1] : BeatsOfBarBefore(bar, voice).LastOrDefault();
            bool hasSlur = made[chain.Last()].IsLegatoOrigin || before?.IsLegatoOrigin == true;
            foreach (int index in chain.SkipLast(1))
            {
                made[index].IsLegatoOrigin = hasSlur;
            }
        }
    }

    /// <summary>
    /// The beat whose loudness a new beat goes on with: the last one with notes before it, in the bar or the bar before (a rest may only hold the
    /// mark of a note that was moved away), else the rest before it.
    /// </summary>
    private Beat? BeatBeforeNew(List<Beat> made, BarSpan bar, Voice voice) =>
        made.LastOrDefault(HasNotes) ?? BeatsOfBarBefore(bar, voice).LastOrDefault(HasNotes) ?? made.LastOrDefault() ?? BeatsOfBarBefore(bar, voice).LastOrDefault();

    private static bool HasNotes(Beat beat) => beat.Notes.Count > 0;

    /// <summary>The beats of the bar before: those just made anew, else as they stand in the song.</summary>
    private IEnumerable<Beat> BeatsOfBarBefore(BarSpan bar, Voice voice)
    {
        if (bar.Index == 0)
        {
            return [];
        }

        var barBefore = staff.Bars[bar.Index - 1];
        if (lastBuilt.Count > 0 && lastBuilt[0].Voice.Bar == barBefore)
        {
            return lastBuilt;
        }

        return barBefore.Voices.ElementAtOrDefault((int)voice.Index)?.Beats.Where(beat => !beat.IsEmpty) ?? [];
    }

    // ----- Pieces -----

    private List<Piece> PiecesOf(BarSpan bar, IReadOnlyList<int> marks, IReadOnlyList<DeadSlap> slaps)
    {
        var pieces = new List<Piece>();
        // A plain beat can only be split on the 64th grid; a tuplet group is split at its own places.
        var splits = marks.Where(IsOnGrid).ToList();
        var placeMarks = marks.Concat(slaps.SelectMany(slap => new[] { slap.From, slap.To })).Select(offset => bar.Start + offset).ToList();
        int cursor = 0;
        foreach (var beat in BeatsInBar(bar))
        {
            int from = (int)(Math.Max(beat.Start, bar.Start) - bar.Start);
            int to = (int)(Math.Min(beat.End, bar.End) - bar.Start);
            AddRests(pieces, bar, cursor, from, splits, slaps);
            if (beat.Cell is not null)
            {
                AddTuplet(pieces, beat, beat.Cell, placeMarks);
            }
            else
            {
                AddNotePieces(pieces, bar, beat, from, to, splits);
            }

            cursor = to;
        }

        AddRests(pieces, bar, cursor, bar.Length, splits, slaps);
        return pieces;
    }

    private static bool IsOnGrid(int offset) => offset % LayoutPlanner.GridTicks == 0;

    /// <summary>
    /// The beats that overlap the bar, in the order of the list. The planner gives the beats by start tick, so the first and last candidates are found by
    /// a binary search (a pass over all the beats for each bar is slow for a whole song); a list in another order is searched whole.
    /// </summary>
    private IEnumerable<LayoutBeat> BeatsInBar(BarSpan bar)
    {
        latestEndUpTo ??= LatestEnds();
        int first = 0;
        int last = beats.Count;
        if (latestEndUpTo.Length > 0)
        {
            first = FirstIndexWhere(beats.Count, index => latestEndUpTo[index] > bar.Start);
            last = FirstIndexWhere(beats.Count, index => beats[index].Start >= bar.End);
        }

        return beats.Skip(first).Take(Math.Max(last - first, 0)).Where(beat => beat.Start < bar.End && beat.End > bar.Start);
    }

    /// <summary>For each beat the latest end of it and the beats before it; empty when the beats are not in order of their start (then every bar looks at all of them).</summary>
    private long[] LatestEnds()
    {
        var latest = new long[beats.Count];
        long latestEnd = long.MinValue;
        for (int index = 0; index < beats.Count; index++)
        {
            bool isOutOfOrder = index > 0 && beats[index].Start < beats[index - 1].Start;
            if (isOutOfOrder)
            {
                return [];
            }

            latestEnd = Math.Max(latestEnd, beats[index].End);
            latest[index] = latestEnd;
        }

        return latest;
    }

    /// <summary>The first index below <paramref name="count"/> where the test holds, for a test that is false up to some index and true from there on; <paramref name="count"/> when it never holds.</summary>
    private static int FirstIndexWhere(int count, Func<int, bool> test)
    {
        int low = 0;
        int high = count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (test(middle))
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return low;
    }

    /// <summary>The stretch cut into parts at the split offsets that fall inside it (a split at its start or end cuts nothing).</summary>
    private static IEnumerable<(int From, int To)> Parts(int from, int to, IReadOnlyList<int> splits)
    {
        int cursor = from;
        foreach (int split in splits.Where(split => split > from && split < to))
        {
            yield return (cursor, split);
            cursor = split;
        }

        yield return (cursor, to);
    }

    /// <summary>The free stretch as rests, cut where the marks are and where a dead slap starts or ends; a slap that stays whole keeps its written value.</summary>
    private static void AddRests(List<Piece> pieces, BarSpan bar, int from, int to, IReadOnlyList<int> splits, IReadOnlyList<DeadSlap> slaps)
    {
        var slapEnds = slaps.SelectMany(slap => new[] { slap.From, slap.To }).Where(IsOnGrid);
        foreach (var part in Parts(from, to, splits.Concat(slapEnds).Distinct().Order().ToList()))
        {
            var whole = slaps.FirstOrDefault(slap => slap.From == part.From && slap.To == part.To);
            if (whole is not null)
            {
                pieces.Add(new Piece(bar.Start + part.From, whole.Duration, whole.Dots, null, IsFirst: true, IsLast: true));
                continue;
            }

            int position = part.From;
            foreach (var (duration, dots) in RestGrouping.Pieces(bar.Master, part.From, part.To - part.From))
            {
                pieces.Add(new Piece(bar.Start + position, duration, dots, null, IsFirst: true, IsLast: true));
                position += RhythmCommand.Ticks(duration, dots);
            }
        }
    }

    private static void AddNotePieces(List<Piece> pieces, BarSpan bar, LayoutBeat beat, int from, int to, IReadOnlyList<int> splits)
    {
        var oldPartCuts = PartBoundaries(beat).Select(tick => (int)(tick - bar.Start));
        foreach (var part in Parts(from, to, splits.Concat(oldPartCuts).Distinct().Order().ToList()))
        {
            var whole = WholePart(beat, bar.Start + part.From, bar.Start + part.To);
            if (whole is not null)
            {
                // The old value and dots, also where Cut would write them otherwise (a double dot, a note of odd length).
                long start = bar.Start + part.From;
                pieces.Add(new Piece(start, whole.Duration, whole.Dots, beat, start == beat.Start, bar.Start + part.To == beat.End));
                continue;
            }

            AddCutPieces(pieces, bar, beat, part.From, part.To);
        }
    }

    private static void AddCutPieces(List<Piece> pieces, BarSpan bar, LayoutBeat beat, int from, int to)
    {
        int position = from;
        foreach (var value in LayoutPieces.Cut(from, to - from))
        {
            long start = bar.Start + position;
            pieces.Add(new Piece(start, value.Duration, value.Dots, beat, start == beat.Start, start + value.Ticks == beat.End));
            position += value.Ticks;
        }
    }

    // ----- The old parts of untouched notes -----

    private static IEnumerable<BeatNote> KeptNotes(LayoutBeat beat) => beat.Notes.Where(planned => planned.KeepsParts);

    private static long PartStart(BeatNote planned, ChainPiece part) => planned.ChainStart + part.RelativeStart;

    private static bool IsNear(long first, long second) => Math.Abs(first - second) <= LayoutPlanner.OnPlaceTolerance;

    /// <summary>The ticks where an old part of an untouched note starts or ends, of the parts written as the beat is (plain, or in its tuplet group).</summary>
    private static IEnumerable<long> PartBoundaries(LayoutBeat beat) =>
        KeptNotes(beat).SelectMany(planned => planned.Note.Pieces!
            .Where(part => part.Cell == beat.Cell)
            .SelectMany(part => new[] { PartStart(planned, part), PartStart(planned, part) + part.SoundingTicks }));

    /// <summary>The old part of an untouched note of the beat that is exactly the stretch; null when there is none.</summary>
    private static ChainPiece? WholePart(LayoutBeat beat, long from, long to) =>
        KeptNotes(beat).SelectMany(planned => planned.Note.Pieces!
            .Where(part => part.Cell == beat.Cell && IsNear(PartStart(planned, part), from) && IsNear(PartStart(planned, part) + part.SoundingTicks, to)))
            .FirstOrDefault();

    /// <summary>The old part an untouched note is in at the tick; null for a note that changed.</summary>
    private static ChainPiece? KeptPartAt(BeatNote planned, long tick) =>
        planned.KeepsParts ? planned.Note.Pieces!.Last(part => PartStart(planned, part) <= tick + LayoutPlanner.OnPlaceTolerance) : null;

    /// <summary>
    /// Where the old beats of the bar had marks that belong to their tick (text, chord name, lyrics, automations, a change of dynamics), as offsets from
    /// the bar start: the pieces are split there, so the marks have a beat to stay on even when no note starts there any more (BR-GB47).
    /// </summary>
    private List<int> TickMarkOffsets(BarSpan bar, IReadOnlyDictionary<long, Beat> oldBeats)
    {
        var offsets = new List<int>();
        DynamicValue? previous = null;
        foreach (var (start, old) in oldBeats.OrderBy(entry => entry.Key))
        {
            bool dynamicsChanged = old.Notes.Count > 0 && previous is not null && old.Dynamics != previous;
            previous = old.Notes.Count > 0 ? old.Dynamics : previous;
            // Where the note moves away its loudness goes with it, so a note written across this place is not cut in two.
            dynamicsChanged &= KeptPlaces?.Contains(start) != false;
            bool isInside = start > bar.Start && start < bar.End;
            if (isInside && (HasTickMarks(old) || dynamicsChanged))
            {
                offsets.Add((int)(start - bar.Start));
            }
        }

        return offsets;
    }

    /// <summary>True when the beat carries something that belongs to its tick (text, chord name, lyrics or an automation).</summary>
    internal static bool HasTickMarks(Beat old) =>
        !string.IsNullOrEmpty(old.Text) || !string.IsNullOrEmpty(old.ChordId) || old.Lyrics is { Count: > 0 } || old.Automations.Count > 0;

    /// <summary>
    /// A beat of a tuplet group is its places written as the note values of the group (the places times the place value, tied when no one value shows it:
    /// five sixteenths of a 7:4 group are a quarter tied to a sixteenth), and a beat without notes is a tuplet rest.
    /// </summary>
    private static void AddTuplet(List<Piece> pieces, LayoutBeat beat, TupletCell cell, IReadOnlyList<long> markTicks)
    {
        int endPlace = beat.FirstPlace + beat.Places;
        var cuts = PartBoundaries(beat).Concat(markTicks.Where(cell.IsOnPlace)).Select(cell.PlaceAt).Distinct().Order().ToList();
        foreach (var part in Parts(beat.FirstPlace, endPlace, cuts))
        {
            var whole = WholePart(beat, cell.PlaceStart(part.From), cell.PlaceStart(part.To));
            if (whole is not null)
            {
                pieces.Add(TupletPiece(beat, cell, part.From, part.To, whole.Duration, whole.Dots));
                continue;
            }

            AddCutTuplet(pieces, beat, cell, part.From, part.To);
        }
    }

    private static void AddCutTuplet(List<Piece> pieces, LayoutBeat beat, TupletCell cell, int fromPlace, int toPlace)
    {
        int place = fromPlace;
        while (place < toPlace)
        {
            var written = LayoutPieces.Cut(0, (toPlace - place) * cell.PlaceTicks)[0];
            int places = written.Ticks / cell.PlaceTicks;
            pieces.Add(TupletPiece(beat, cell, place, place + places, written.Duration, written.Dots));
            place += places;
        }
    }

    private static Piece TupletPiece(LayoutBeat beat, TupletCell cell, int fromPlace, int toPlace, Duration duration, int dots)
    {
        var holder = beat.Notes.Count > 0 ? beat : null;
        bool isFirst = fromPlace == beat.FirstPlace;
        bool isLast = toPlace == beat.FirstPlace + beat.Places;
        return new Piece(cell.PlaceStart(fromPlace), duration, dots, holder, isFirst, isLast, cell);
    }

    // ----- Beats -----

    private Beat NewBeat(Voice voice, Beat beat, Duration duration, int dots)
    {
        beat.Voice = voice;
        beat.Duration = duration;
        beat.Dots = dots;
        beat.Id = nextBeatId++;
        return beat;
    }

    /// <summary>
    /// The beat to start from: a copy of the old beat that started at this tick (without its notes), else a plain new one. A tied piece without
    /// an old beat of its own takes the style of the first piece, without the marks that belong to one place only (text, chord, lyrics, automations).
    /// </summary>
    private static Beat StyleFor(Piece piece, Beat? old, ref Beat? continuationStyle)
    {
        bool startsBeat = piece.Beat is null || piece.IsFirst;
        if (startsBeat)
        {
            continuationStyle = piece.Beat is not null && old is not null ? ForTiedPiece(old) : null;
        }

        if (old is not null)
        {
            return WithoutNotes(BeatSnapshot.Copy(old));
        }

        bool continuesStyle = !startsBeat && continuationStyle is not null;
        return continuesStyle ? BeatSnapshot.Copy(continuationStyle!) : new Beat();
    }

    private static Beat WithoutNotes(Beat copy)
    {
        foreach (var note in copy.Notes.ToList())
        {
            copy.RemoveNote(note);
        }

        copy.IsEmpty = false;
        return copy;
    }

    private static Beat ForTiedPiece(Beat old)
    {
        var copy = WithoutNotes(BeatSnapshot.Copy(old));
        copy.Automations.Clear();
        copy.Text = null;
        copy.ChordId = null;
        copy.Lyrics = null;
        return copy;
    }

    // ----- Notes -----

    /// <summary>
    /// The effects the beat of the piece gets from its notes: those of the first note that brings a mark (else of the first note), with the barre
    /// line of any note that has one; none for a rest or a new note.
    /// </summary>
    private static BeatEffects? EffectsOf(Piece piece)
    {
        var brought = (piece.Beat?.Notes ?? []).Select(planned => EffectsOf(planned, piece)).OfType<BeatEffects>().ToList();
        var chosen = brought.FirstOrDefault(effects => !effects.IsEmpty) ?? brought.FirstOrDefault();
        var barre = brought.FirstOrDefault(effects => effects.HasBarre);
        return barre is null ? chosen : chosen!.WithBarreOf(barre);
    }

    private static BeatEffects? EffectsOf(BeatNote planned, Piece piece)
    {
        var part = KeptPartAt(planned, piece.Start);
        return part is null ? CutChainEffects(planned, piece) : KeptPartEffects(planned, piece, part);
    }

    private static BeatEffects? CutChainEffects(BeatNote planned, Piece piece)
    {
        bool opensChain = piece.IsFirst && !planned.IsContinuation;
        // A tied piece with no original piece (a note now written as tied values) goes on with the effects of the first beat, without their attack.
        return opensChain ? planned.Note.BeatEffects : PieceOf(planned, piece, ClosesChain(planned, piece))?.Effects ?? planned.Note.BeatEffects?.WithoutAttack();
    }

    private static BeatEffects KeptPartEffects(BeatNote planned, Piece piece, ChainPiece part) =>
        IsNear(PartStart(planned, part), piece.Start) ? part.Effects : part.Effects.WithoutAttack();

    private static bool ClosesChain(BeatNote planned, Piece piece) => piece.IsLast && !planned.Continues;

    /// <summary>The original piece of the note's tie chain that a tied piece stands for: the last piece for the last, else the one that started at the same place; null for none.</summary>
    private static ChainPiece? PieceOf(BeatNote planned, Piece piece, bool closesChain)
    {
        var originals = planned.Note.Pieces;
        // A note of one part has no tied piece to stand for: the pieces it is now cut into are made from its first note.
        if (originals is null || originals.Count < 2)
        {
            return null;
        }

        if (closesChain)
        {
            return originals[^1];
        }

        int relativeStart = (int)(piece.Start - planned.ChainStart);
        return originals.Skip(1).FirstOrDefault(original => original.RelativeStart == relativeStart);
    }

    private void AddNotes(Beat beat, Piece piece)
    {
        if (piece.Beat is null)
        {
            return;
        }

        foreach (var planned in piece.Beat.Notes)
        {
            var note = MakeNote(planned, piece);
            // The head is the sign of the length the note was read with; a note that keeps that length keeps its head.
            var readLength = (KeptPartAt(planned, piece.Start) ?? planned.Note.Pieces?[0])?.Duration;
            if (readLength != beat.Duration)
            {
                NoteHeads.Renew(note, beat.Duration);
            }

            beat.AddNote(note);
        }

        NoteCommand.NumberNotes(beat);
    }

    /// <summary>
    /// A note of an untouched note's old part, else of the template: tied from the piece before unless it opens the chain, with its place and its
    /// MIDI values. A piece that starts an old part keeps the values it was read with.
    /// </summary>
    private Note MakeNote(BeatNote planned, Piece piece)
    {
        bool opensChain = piece.IsFirst && !planned.IsContinuation;
        var part = KeptPartAt(planned, piece.Start);
        var note = part is null ? CutChainNote(planned, piece) : KeptPartNote(planned, piece, part);
        note.IsTieDestination = !opensChain;
        note.TieOrigin = null;
        note.TieDestination = null;
        if (PlaceNote(staff, note, planned))
        {
            Harmonics.Count(planned.Note);
        }

        // A note that something cut short keeps the start of its bend; the bend of a changed note is cut where the change is made.
        bool isCutShort = opensChain && planned.IsAsRead && planned.Note.Pieces!.Count == 1 && planned.Note.SoundTicks < planned.ReadSoundTicks;
        if (isCutShort)
        {
            RollCurves.CutBend(note, planned.Note.SoundTicks, planned.ReadSoundTicks);
        }

        bool keepsOwnValues = !opensChain && part is not null && IsNear(PartStart(planned, part), piece.Start);
        if (!keepsOwnValues)
        {
            NotePerformances.Set(note, opensChain ? planned.FirstPerformance : planned.TiedPerformance);
        }

        return note;
    }

    /// <summary>
    /// A note of a changed note: no slide in on a tied piece, no slide or hammer out unless it closes the chain (a piece that goes on tied does not
    /// slide into the next beat). The first piece is a copy of the chain's first note; a tied piece is a copy of the original piece it stands for
    /// (the last one keeps its own release), else of the first note without its attack (bend, accent, staccato, slide in).
    /// </summary>
    private static Note CutChainNote(BeatNote planned, Piece piece)
    {
        bool opensChain = piece.IsFirst && !planned.IsContinuation;
        bool closesChain = ClosesChain(planned, piece);
        var template = opensChain ? planned.Note.Template : PieceOf(planned, piece, closesChain)?.Template ?? NoteCopies.TiedPiece(planned.Note.Template);
        var note = NoteCopies.Clone(template);
        if (!opensChain)
        {
            note.SlideInType = SlideInType.None;
        }

        // The template has the chain's slide out and hammer-on; the slide out may come from a part before the last one.
        note.SlideOutType = closesChain ? planned.Note.Template.SlideOutType : SlideOutType.None;
        note.IsHammerPullOrigin = closesChain && planned.Note.Template.IsHammerPullOrigin;
        return note;
    }

    /// <summary>
    /// The piece that starts an old part is an exact copy of it. When the part has to be cut again its marks stay on that first piece, except a
    /// shift or legato slide or a hammer-on of the last part: those lead to the next note, so they go on the piece that closes the chain.
    /// </summary>
    private static Note KeptPartNote(BeatNote planned, Piece piece, ChainPiece part)
    {
        bool startsPart = IsNear(PartStart(planned, part), piece.Start);
        var note = startsPart ? NoteCopies.Clone(part.Template) : NoteCopies.TiedPiece(part.Template);
        if (!startsPart)
        {
            note.SlideOutType = SlideOutType.None;
            note.IsHammerPullOrigin = false;
        }

        if (ReferenceEquals(part, planned.Note.Pieces![^1]))
        {
            MoveLeadingMarks(note, part.Template, ClosesChain(planned, piece));
        }

        return note;
    }

    private static void MoveLeadingMarks(Note note, Note oldPart, bool closesChain)
    {
        if (oldPart.SlideOutType is SlideOutType.Shift or SlideOutType.Legato)
        {
            note.SlideOutType = closesChain ? oldPart.SlideOutType : SlideOutType.None;
        }

        note.IsHammerPullOrigin = closesChain && oldPart.IsHammerPullOrigin;
    }

    /// <summary>
    /// The place in the kit of a hit's drum: a copied hit that kept its number is looked for by its drum first (<see cref="PasteCommand.TargetPlace"/>),
    /// every other note by the number; -1 when the kit has none.
    /// </summary>
    internal static int DrumPlace(Staff staff, PlacedNote placed) =>
        placed.CopiedFrom?.Drum is { } drum && drum.Sound == placed.Pitch ? PasteCommand.TargetPlace(staff, drum) : DrumKit.IndexOf(staff, placed.Pitch);

    /// <summary>
    /// Gives the note its string and fret (or written pitch, or drum). A note that moved loses a harmonic: its sound would no longer be the pitch asked
    /// for. A copy from a track of another kind counts as moved, and so does every copy into a track without strings: its kit or transposition may differ.
    /// True when a harmonic was taken off.
    /// </summary>
    internal static bool PlaceNote(Staff staff, Note note, BeatNote planned)
    {
        var placed = planned.Note;
        // The same string number in a staff with another tuning may need another fret for the same pitch, so a different fret counts as a move too.
        bool isCopyToRewrite = placed.CopiedFrom is { } source && (!staff.IsStringed || source.Writing != NoteWriting.Strings);
        bool moved = isCopyToRewrite || placed.TemplatePitch != placed.Pitch
            || (staff.IsStringed && ((int)placed.Template.String != planned.StringNumber || (int)placed.Template.Fret != planned.Fret));
        if (!moved)
        {
            return false;
        }

        StaffPitch.ShiftTrill(note, placed.Pitch - (placed.TemplatePitch ?? placed.Pitch));
        if (staff.IsStringed)
        {
            StaffPitch.ClearPlace(note);
            note.String = planned.StringNumber;
            note.Fret = planned.Fret;
        }
        else if (staff.IsPercussion)
        {
            StaffPitch.ClearPlace(note);
            note.PercussionArticulation = DrumPlace(staff, placed);
        }
        else
        {
            StaffPitch.SetUnstringedPitch(note, staff, placed.Pitch);
        }

        bool hadHarmonic = note.HarmonicType != HarmonicType.None;
        note.HarmonicType = HarmonicType.None;
        note.HarmonicValue = 0;
        return hadHarmonic;
    }
}
