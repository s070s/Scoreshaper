using AlphaTab.Model;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Makes the new beats of one bar from the planned <see cref="LayoutBeat"/>s: each beat cut at the bar line and into written values, tied pieces,
/// rests in the gaps (<see cref="RestGrouping"/>), and the beat-level things (dynamics, text, chord, lyrics, marks) of the old beat that started
/// at the same tick. Makes beats only; <see cref="VoiceLayout"/> puts them in the song.
/// </summary>
internal sealed class LayoutWriter(Staff staff, IReadOnlyList<LayoutBeat> beats, double firstBeatId)
{
    private const int TupletNotes = 3; // a triplet is 3 notes in the time of 2
    private const int TupletInTimeOf = 2;

    private double nextBeatId = firstBeatId;

    /// <summary>One written beat: where it starts, its value, the beat it belongs to (null = a rest), and whether it opens or closes that beat's tie chain.</summary>
    private sealed record Piece(long Start, Duration Duration, int Dots, LayoutBeat? Beat, bool IsFirst, bool IsLast, bool InTuplet = false);

    /// <summary>The new beats of the bar, in order. <paramref name="oldBeats"/> are the bar's beats now, by their start tick.</summary>
    public List<Beat> BuildBar(BarSpan bar, Voice voice, IReadOnlyDictionary<long, Beat> oldBeats)
    {
        var pieces = PiecesOf(bar);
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
            var beat = NewBeat(voice, StyleFor(piece, old, ref continuationStyle), piece.Duration, piece.Dots);
            AddNotes(beat, piece);
            if (piece.InTuplet)
            {
                beat.TupletNumerator = TupletNotes;
                beat.TupletDenominator = TupletInTimeOf;
            }

            made.Add(beat);
        }

        return made;
    }

    // ----- Pieces -----

    private List<Piece> PiecesOf(BarSpan bar)
    {
        var pieces = new List<Piece>();
        int cursor = 0;
        foreach (var beat in beats.Where(beat => beat.Start < bar.End && beat.End > bar.Start))
        {
            int from = (int)(Math.Max(beat.Start, bar.Start) - bar.Start);
            int to = (int)(Math.Min(beat.End, bar.End) - bar.Start);
            AddRests(pieces, bar, cursor, from);
            if (beat.TupletUnit > 0)
            {
                AddTupletPiece(pieces, beat);
            }
            else
            {
                AddNotePieces(pieces, bar, beat, from, to);
            }

            cursor = to;
        }

        AddRests(pieces, bar, cursor, bar.Length);
        return pieces;
    }

    private static void AddRests(List<Piece> pieces, BarSpan bar, int from, int to)
    {
        int position = from;
        foreach (var (duration, dots) in RestGrouping.Pieces(bar.Master, from, to - from))
        {
            pieces.Add(new Piece(bar.Start + position, duration, dots, null, IsFirst: true, IsLast: true));
            position += RhythmCommand.Ticks(duration, dots);
        }
    }

    private static void AddNotePieces(List<Piece> pieces, BarSpan bar, LayoutBeat beat, int from, int to)
    {
        int position = from;
        foreach (var value in LayoutPieces.Cut(from, to - from))
        {
            long start = bar.Start + position;
            pieces.Add(new Piece(start, value.Duration, value.Dots, beat, start == beat.Start, start + value.Ticks == beat.End));
            position += value.Ticks;
        }
    }

    /// <summary>A beat of a 3:2 tuplet is one beat (never tied): its written value is its length times 3/2, and a beat without notes is a tuplet rest.</summary>
    private static void AddTupletPiece(List<Piece> pieces, LayoutBeat beat)
    {
        var written = MeterGrid.LengthOf(beat.Span * TupletNotes / TupletInTimeOf)!;
        var holder = beat.Notes.Count > 0 ? beat : null;
        pieces.Add(new Piece(beat.Start, written.Duration, written.Dots, holder, IsFirst: true, IsLast: true, InTuplet: true));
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
    /// unless it closes the chain (a piece that goes on tied does not slide into the next beat), its place and its MIDI values.
    /// </summary>
    private Note MakeNote(BeatNote planned, Piece piece)
    {
        var note = NoteCopies.Clone(planned.Note.Template);
        note.IsTieDestination = !piece.IsFirst;
        note.TieOrigin = null;
        note.TieDestination = null;
        if (!piece.IsFirst)
        {
            note.SlideInType = SlideInType.None;
        }

        if (!piece.IsLast)
        {
            note.SlideOutType = SlideOutType.None;
            note.IsHammerPullOrigin = false;
        }

        PlaceNote(note, planned);
        NotePerformances.Set(note, piece.IsFirst ? planned.FirstPerformance : planned.TiedPerformance);
        return note;
    }

    /// <summary>Gives the note its string and fret (or written pitch). A note that moved loses a harmonic: its sound would no longer be the pitch asked for.</summary>
    private void PlaceNote(Note note, BeatNote planned)
    {
        var placed = planned.Note;
        bool moved = placed.TemplatePitch != placed.Pitch || (staff.IsStringed && (int)placed.Template.String != planned.StringNumber);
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
