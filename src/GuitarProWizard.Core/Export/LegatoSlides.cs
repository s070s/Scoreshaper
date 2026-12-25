using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// The second note of a legato slide is heard as the first one with the pitch wheel moved. Where the wheel cannot say what is written (the second note or
/// the first one does something of its own, or the way is too far), the second note is struck as a note of its own, as after a shift slide.
/// </summary>
internal static class LegatoSlides
{
    /// <summary>The semitones the pitch wheel reaches up and down.</summary>
    private const int WheelRange = 16;

    /// <summary>
    /// What has been answered already. Every answer needs those of the chain of slides before it, so without this the time doubled with each further slide.
    /// Kept for one walk only, because the song can be edited.
    /// </summary>
    public sealed class Answers
    {
        public Dictionary<Note, bool> StartsOwnNote { get; } = [];

        public Dictionary<Note, Note> SoundingNote { get; } = [];
    }

    public static bool IsTarget(Note note) => note.SlideOrigin?.SlideOutType == SlideOutType.Legato;

    /// <summary>The note that is struck and still sounds when the slide reaches this one.</summary>
    public static Note SoundingNoteOf(Note target, Answers? answers = null)
    {
        answers ??= new Answers();
        if (answers.SoundingNote.TryGetValue(target, out var known))
        {
            return known;
        }

        var note = target.SlideOrigin!;
        while (true)
        {
            if (note.IsTieDestination && note.TieOrigin is { } held)
            {
                note = held;
            }
            else if (IsTarget(note) && !StartsOwnNote(note, answers))
            {
                // What sounds there still sounds here.
                note = SoundingNoteOf(note, answers);
                break;
            }
            else
            {
                break;
            }
        }

        answers.SoundingNote[target] = note;
        return note;
    }

    /// <summary>The semitones from the note that really sounds to this one.</summary>
    public static int DistanceOf(Note target, Answers? answers = null) =>
        (int)(NotePerformanceMidi.KeyOf(target) - NotePerformanceMidi.KeyOf(SoundingNoteOf(target, answers)));

    /// <summary>True for the second note of a legato slide that gets a note-on of its own.</summary>
    public static bool StartsOwnNote(Note note, Answers? answers = null)
    {
        if (!IsTarget(note) || note.IsPercussion)
        {
            return false;
        }

        answers ??= new Answers();
        if (answers.StartsOwnNote.TryGetValue(note, out bool known))
        {
            return known;
        }

        // The notes of one beat share one wheel: a note picked beside this one, or another slide of another width, would be moved with it.
        bool startsOwnNote = NeedsOwnStart(note, answers) || note.Beat.Notes.Any(other => other != note && !other.IsTieDestination
            && (!IsTarget(other) || NeedsOwnStart(other, answers) || DistanceOf(other, answers) != DistanceOf(note, answers)));
        answers.StartsOwnNote[note] = startsOwnNote;
        return startsOwnNote;
    }

    /// <summary>The song as the writer plays it: a view where the slides to notes of their own are shift slides; the song itself when there are none.</summary>
    public static Score AsPlayed(Score score)
    {
        var answers = new Answers();
        var targets = score.Tracks.SelectMany(track => track.Staves)
            .SelectMany(staff => staff.Bars)
            .SelectMany(bar => bar.Voices)
            .SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Notes)
            .Where(note => StartsOwnNote(note, answers))
            .ToList();
        return targets.Count == 0 ? score : ShiftSlideView.Of(score, targets);
    }

    /// <summary>What the second note or the one that sounds does, which the wheel alone cannot give.</summary>
    private static bool NeedsOwnStart(Note target, Answers answers)
    {
        var sounding = SoundingNoteOf(target, answers);
        bool movesByItself = TiedPieces(target).Any(piece => piece.HasBend || piece.Beat.HasWhammyBar || piece.Beat.Vibrato != VibratoType.None);
        bool soundIsMoved = sounding.HasBend || sounding.Beat.HasWhammyBar;
        bool soundEndsEarly = sounding.IsPalmMute || sounding.IsDead || sounding.IsStaccato || NotePerformances.Get(sounding)?.LengthTicks is not null;
        bool isPlayedInStrokes = NoteStrokes.IsPlayedInStrokes(target) || NoteStrokes.IsPlayedInStrokes(sounding);
        bool isTooFar = Math.Abs(NotePerformanceMidi.KeyOf(target) - NotePerformanceMidi.KeyOf(sounding)) > WheelRange;
        return movesByItself || soundIsMoved || soundEndsEarly || isPlayedInStrokes || isTooFar;
    }

    /// <summary>The note and the notes tied to it.</summary>
    public static List<Note> TiedPieces(Note first)
    {
        var pieces = new List<Note> { first };
        for (var next = first.TieDestination; next is not null && !pieces.Contains(next); next = next.TieDestination)
        {
            pieces.Add(next);
        }

        return pieces;
    }
}
