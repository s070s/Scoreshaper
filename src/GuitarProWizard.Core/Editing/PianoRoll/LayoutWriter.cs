using AlphaTab.Model;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Makes the new beats of one bar from the planned <see cref="LayoutBeat"/>s: each beat cut at the bar line and into written values, tied pieces,
/// rests in the gaps (<see cref="RestGrouping"/>), and the beat-level things of the old beat that started at the same tick. The things bound to a
/// tick (dynamics, text, chord, lyrics, automations) stay at their tick: a rest or tied piece is split there when no beat starts there any more.
/// The effects bound to a note (<see cref="BeatEffects"/>) go with the note. Makes beats only; <see cref="VoiceLayout"/> puts them in the song.
/// </summary>
internal sealed class LayoutWriter(Staff staff, IReadOnlyList<LayoutBeat> beats, double firstBeatId)
{
    private const int NoTuplet = -1; // alphaTab's value for a beat that is not in a tuplet

    private double nextBeatId = firstBeatId;
    private long[]? latestEndUpTo;

    /// <summary>One written beat: where it starts, its value, the beat it belongs to (null = a rest), and whether it opens or closes that beat's tie chain.</summary>
    private sealed record Piece(long Start, Duration Duration, int Dots, LayoutBeat? Beat, bool IsFirst, bool IsLast, TupletCell? InCell = null);

    /// <summary>The new beats of the bar, in order. <paramref name="oldBeats"/> are the bar's beats now, by their start tick.</summary>
    public List<Beat> BuildBar(BarSpan bar, Voice voice, IReadOnlyDictionary<long, Beat> oldBeats)
    {
        var pieces = PiecesOf(bar, TickMarkOffsets(bar, oldBeats));
        bool hasNotes = pieces.Any(piece => piece.Beat is not null);
        if (!hasNotes && voice.Index > 0)
        {
            // A voice after the first with no notes is an empty voice, as alphaTab and the Editor make it.
            return [NewBeat(voice, new Beat { IsEmpty = true }, Duration.Quarter, 0)];
        }

        var made = new List<Beat>();
        Beat? continuationStyle = null;
        foreach (var piece in pieces)
        {
            oldBeats.TryGetValue(piece.Start, out var old);
            var style = StyleFor(piece, old, ref continuationStyle);
            BeatEffects.Apply(style, EffectsOf(piece));
            var beat = NewBeat(voice, style, piece.Duration, piece.Dots);
            AddNotes(beat, piece);
            // The style is a copy of the old beat at this tick, so a plain piece must not keep the tuplet the old beat had.
            beat.TupletNumerator = piece.InCell?.Notes ?? NoTuplet;
            beat.TupletDenominator = piece.InCell?.InTimeOf ?? NoTuplet;

            made.Add(beat);
        }

        return made;
    }

    // ----- Pieces -----

    private List<Piece> PiecesOf(BarSpan bar, IReadOnlyList<int> splits)
    {
        var pieces = new List<Piece>();
        int cursor = 0;
        foreach (var beat in BeatsInBar(bar))
        {
            int from = (int)(Math.Max(beat.Start, bar.Start) - bar.Start);
            int to = (int)(Math.Min(beat.End, bar.End) - bar.Start);
            AddRests(pieces, bar, cursor, from, splits);
            if (beat.Cell is not null)
            {
                AddTuplet(pieces, beat);
            }
            else
            {
                AddNotePieces(pieces, bar, beat, from, to, splits);
            }

            cursor = to;
        }

        AddRests(pieces, bar, cursor, bar.Length, splits);
        return pieces;
    }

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

    private static void AddRests(List<Piece> pieces, BarSpan bar, int from, int to, IReadOnlyList<int> splits)
    {
        foreach (var part in Parts(from, to, splits))
        {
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
        foreach (var part in Parts(from, to, splits))
        {
            int position = part.From;
            foreach (var value in LayoutPieces.Cut(part.From, part.To - part.From))
            {
                long start = bar.Start + position;
                pieces.Add(new Piece(start, value.Duration, value.Dots, beat, start == beat.Start, start + value.Ticks == beat.End));
                position += value.Ticks;
            }
        }
    }

    /// <summary>
    /// Where the old beats of the bar had marks that belong to their tick (text, chord name, lyrics, automations, a change of dynamics), as offsets from
    /// the bar start: the pieces are split there, so the marks have a beat to stay on even when no note starts there any more (BR-GB47).
    /// </summary>
    private static List<int> TickMarkOffsets(BarSpan bar, IReadOnlyDictionary<long, Beat> oldBeats)
    {
        var offsets = new List<int>();
        DynamicValue? previous = null;
        foreach (var (start, old) in oldBeats.OrderBy(entry => entry.Key))
        {
            bool dynamicsChanged = old.Notes.Count > 0 && previous is not null && old.Dynamics != previous;
            previous = old.Notes.Count > 0 ? old.Dynamics : previous;
            bool isInside = start > bar.Start && start < bar.End && (start - bar.Start) % LayoutPlanner.GridTicks == 0;
            if (isInside && (HasTickMarks(old) || dynamicsChanged))
            {
                offsets.Add((int)(start - bar.Start));
            }
        }

        return offsets;
    }

    private static bool HasTickMarks(Beat old) =>
        !string.IsNullOrEmpty(old.Text) || !string.IsNullOrEmpty(old.ChordId) || old.Lyrics is { Count: > 0 } || old.Automations.Count > 0;

    /// <summary>
    /// A beat of a tuplet group is its places written as the note values of the group (the places times the place value, tied when no one value shows it:
    /// five sixteenths of a 7:4 group are a quarter tied to a sixteenth), and a beat without notes is a tuplet rest.
    /// </summary>
    private static void AddTuplet(List<Piece> pieces, LayoutBeat beat)
    {
        var cell = beat.Cell!;
        var holder = beat.Notes.Count > 0 ? beat : null;
        int done = 0;
        while (done < beat.Places)
        {
            var written = LayoutPieces.Cut(0, (beat.Places - done) * cell.PlaceTicks)[0];
            int places = written.Ticks / cell.PlaceTicks;
            pieces.Add(new Piece(cell.PlaceStart(beat.FirstPlace + done), written.Duration, written.Dots, holder, IsFirst: done == 0, IsLast: done + places == beat.Places, cell));
            done += places;
        }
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

    /// <summary>The effects the beat of the piece gets from its notes: those of the first note that brings some; none for a rest or a note without any.</summary>
    private static BeatEffects? EffectsOf(Piece piece)
    {
        foreach (var planned in piece.Beat?.Notes ?? [])
        {
            bool opensChain = piece.IsFirst && !planned.IsContinuation;
            // A tied piece with no original piece (a note now written as tied values) goes on with the effects of the first beat, without their attack.
            var effects = opensChain ? planned.Note.BeatEffects : PieceOf(planned, piece, ClosesChain(planned, piece))?.Effects ?? planned.Note.BeatEffects?.WithoutAttack();
            if (effects is not null)
            {
                return effects;
            }
        }

        return null;
    }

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
            beat.AddNote(MakeNote(planned, piece));
        }

        NoteCommand.NumberNotes(beat);
    }

    /// <summary>
    /// A note of the template: tied from the piece before unless it opens the chain, no slide in on a tied piece, no slide or hammer out
    /// unless it closes the chain (a piece that goes on tied does not slide into the next beat), its place and its MIDI values. The first piece
    /// is a copy of the chain's first note; a tied piece is a copy of the original piece it stands for (the last one keeps its own release), else
    /// of the first note without its attack (bend, accent, staccato, harmonic, slide in).
    /// </summary>
    private Note MakeNote(BeatNote planned, Piece piece)
    {
        bool opensChain = piece.IsFirst && !planned.IsContinuation;
        bool closesChain = ClosesChain(planned, piece);
        var template = opensChain ? planned.Note.Template : PieceOf(planned, piece, closesChain)?.Template ?? NoteCopies.TiedPiece(planned.Note.Template);
        var note = NoteCopies.Clone(template);
        note.IsTieDestination = !opensChain;
        note.TieOrigin = null;
        note.TieDestination = null;
        if (!opensChain)
        {
            note.SlideInType = SlideInType.None;
        }

        if (!closesChain)
        {
            note.SlideOutType = SlideOutType.None;
            note.IsHammerPullOrigin = false;
        }

        PlaceNote(note, planned);
        NotePerformances.Set(note, opensChain ? planned.FirstPerformance : planned.TiedPerformance);
        return note;
    }

    /// <summary>Gives the note its string and fret (or written pitch). A note that moved loses a harmonic: its sound would no longer be the pitch asked for.</summary>
    private void PlaceNote(Note note, BeatNote planned)
    {
        var placed = planned.Note;
        // The same string number in a staff with another tuning may need another fret for the same pitch, so a different fret counts as a move too.
        bool moved = placed.TemplatePitch != placed.Pitch || (staff.IsStringed && ((int)placed.Template.String != planned.StringNumber || (int)placed.Template.Fret != planned.Fret));
        if (!moved)
        {
            return;
        }

        if (staff.IsStringed)
        {
            note.String = planned.StringNumber;
            note.Fret = planned.Fret;
        }
        else if (staff.IsPercussion)
        {
            note.PercussionArticulation = DrumKit.IndexOf(staff, placed.Pitch);
        }
        else
        {
            StaffPitch.SetWrittenPitch(note, staff, placed.Pitch);
        }

        note.HarmonicType = HarmonicType.None;
        note.HarmonicValue = 0;
    }
}
