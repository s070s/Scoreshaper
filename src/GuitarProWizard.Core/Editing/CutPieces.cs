using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The marks of a beat that a command cut into several beats: one rule for every score tool that cuts (the piano roll styles its own
/// pieces). The first piece keeps what stands or is played once; a piece tied to the one before is not struck, so it also loses the
/// marks of a stroke, while a piece struck again keeps them. What leads into the next note goes to the last piece.
/// </summary>
internal static class CutPieces
{
    /// <summary>Shares the marks of every beat that has more than one piece. A source of null is a new rest.</summary>
    public static void ShareBySource(IEnumerable<(Beat? Source, Beat Piece)> pieces)
    {
        foreach (var cut in pieces.Where(entry => entry.Source is not null).GroupBy(entry => entry.Source, entry => entry.Piece))
        {
            Share(cut.ToList());
        }
    }

    /// <summary>The pieces of one beat in the order they play, the beat itself among them; each must be in a voice and have its ties set.</summary>
    public static void Share(IReadOnlyList<Beat> pieces)
    {
        if (pieces.Count < 2)
        {
            return;
        }

        var fade = pieces[0].Fade;
        // A break or join says something about the note after it, so it stands on the last piece only.
        var beaming = pieces[0].BeamingMode;
        for (int index = 0; index < pieces.Count; index++)
        {
            if (index > 0)
            {
                LeaveToTheFirstPiece(pieces[index]);
            }

            pieces[index].Fade = FadeOfPiece(fade, index == 0, index == pieces.Count - 1);
            pieces[index].BeamingMode = index == pieces.Count - 1 ? beaming : BeatBeamingMode.Auto;
        }

        BeamTool.AfterNewLength(pieces[^1]);

        // A chord's notes may go to different pieces (an arpeggio), so "first" and "last" are asked of each note.
        ForEachRepeatedNote(pieces, LeaveAttackToTheFirst);
        ForEachRepeatedNote(pieces.Reverse(), LeaveLeadingToTheLast);
    }

    /// <summary>Calls <paramref name="clear"/> for every note that an earlier piece of this order holds already.</summary>
    private static void ForEachRepeatedNote(IEnumerable<Beat> pieces, Action<Note> clear)
    {
        var held = new HashSet<int>();
        foreach (var note in pieces.SelectMany(piece => piece.Notes))
        {
            if (!held.Add(Selection.NoteKey(note)))
            {
                clear(note);
            }
        }
    }

    private static void LeaveToTheFirstPiece(Beat piece)
    {
        piece.Text = null;
        piece.ChordId = null;
        piece.Lyrics = null;
        piece.Automations.Clear();
        WhammyCommand.Clear(piece);
        piece.BrushType = BrushType.None;
        piece.BrushDuration = 0;
        if (!piece.Notes.Any(note => note.IsTieDestination))
        {
            return;
        }

        piece.PickStroke = PickStroke.None;
        piece.Slap = false;
        piece.Pop = false;
        piece.Tap = false;
        piece.Golpe = GolpeType.None;
        piece.Rasgueado = Rasgueado.None;
        piece.ShowTimer = false;
        piece.Timer = null;
    }

    /// <summary>A fade stands on one piece: a fade-out on the last, a fade-in and a volume swell on the first.</summary>
    private static FadeType FadeOfPiece(FadeType fade, bool isFirst, bool isLast)
    {
        bool isKept = fade == FadeType.FadeOut ? isLast : isFirst;
        return isKept ? fade : FadeType.None;
    }

    private static void LeaveAttackToTheFirst(Note note)
    {
        note.SlideInType = SlideInType.None;
        if (!note.IsTieDestination)
        {
            return;
        }

        note.BendType = BendType.None;
        note.BendStyle = BendStyle.Default;
        note.BendPoints?.Clear();
        note.MaxBendPoint = null;
        note.BendOrigin = null;
        note.IsContinuedBend = false;
        // alphaTab strikes a turn or mordent again also on a tied note.
        note.Ornament = NoteOrnament.None;
        note.LeftHandFinger = Fingers.Unknown;
        note.RightHandFinger = Fingers.Unknown;
        note.IsLeftHandTapped = false;
    }

    private static void LeaveLeadingToTheLast(Note note)
    {
        note.IsHammerPullOrigin = false;
        note.SlideOutType = SlideOutType.None;
    }
}
