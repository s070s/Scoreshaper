using System.Reflection;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>Detached copies of alphaTab notes, with their per-note MIDI values (<see cref="NotePerformances"/>) copied along.</summary>
internal static class NoteCopies
{
    // alphaTab 1.8.4 has no public Note.Clone; its own copy code (used by its beat copy) is an internal class, as for beats in BeatSnapshot.
    private const string NoteClonerType = "AlphaTab.Generated.Model.NoteCloner, AlphaTab";

    private static readonly MethodInfo CloneMethod = FindCloneMethod();

    /// <summary>A copy of the note with no beat and no tie links; its tie flag is as the note's.</summary>
    internal static Note Clone(Note note)
    {
        var copy = (Note)CloneMethod.Invoke(null, [note])!;
        NotePerformances.Copy(note, copy);
        return copy;
    }

    /// <summary>
    /// The template of a tie chain: a copy of its first note, without tie flags, that slides out as the last note of the chain that slides does and
    /// hammers on as the last note does (the chain's last piece will be written with both).
    /// </summary>
    internal static Note Detach(IReadOnlyList<Note> chain)
    {
        var template = Clone(chain[0]);
        template.IsTieDestination = false;
        template.SlideOutType = chain.LastOrDefault(note => note.SlideOutType != SlideOutType.None)?.SlideOutType ?? SlideOutType.None;
        template.IsHammerPullOrigin = chain[^1].IsHammerPullOrigin;
        return template;
    }

    /// <summary>
    /// A copy for a tied piece that has no piece of its own to copy: the attack of the first note (bend, accent, staccato, harmonic, slide in) is
    /// not repeated; what goes on through the tie (palm mute, let ring, ghost, dead) and the end (slide out, hammer-on) stays.
    /// </summary>
    internal static Note TiedPiece(Note template)
    {
        var copy = Clone(template);
        copy.BendType = BendType.None;
        copy.BendPoints = null;
        copy.BendOrigin = null;
        copy.IsContinuedBend = false;
        copy.MaxBendPoint = null;
        copy.Accentuated = AccentuationType.None;
        copy.IsStaccato = false;
        copy.HarmonicType = HarmonicType.None;
        copy.HarmonicValue = 0;
        copy.SlideInType = SlideInType.None;
        return copy;
    }

    /// <summary>Takes from the template what belongs to the other pieces of a cut note: no slide in or bend unless first, no slide out or hammer-on unless last.</summary>
    internal static void KeepPartOnly(Note template, bool isFirst, bool isLast)
    {
        if (!isFirst)
        {
            template.SlideInType = SlideInType.None;
            template.BendType = BendType.None;
            template.BendPoints = null;
            template.BendOrigin = null;
            template.IsContinuedBend = false;
            template.MaxBendPoint = null;
        }

        if (!isLast)
        {
            template.SlideOutType = SlideOutType.None;
            template.IsHammerPullOrigin = false;
        }
    }

    /// <summary>The written piece of a note, as a detached copy (no tie links); <paramref name="cell"/> is the tuplet group of its beat.</summary>
    internal static ChainPiece Piece(Note piece, long chainStart, TupletCell? cell)
    {
        var beat = piece.Beat;
        return new ChainPiece((int)(StartOf(beat) - chainStart), Clone(piece), BeatEffects.Of(beat), beat.Duration, (int)beat.Dots, cell);
    }

    /// <summary>The tick the beat starts at in the song.</summary>
    internal static long StartOf(Beat beat) => (long)Math.Round(beat.Voice.Bar.MasterBar.Start + TupletTime.StartInBar(beat));

    private static MethodInfo FindCloneMethod()
    {
        var method = Type.GetType(NoteClonerType)?.GetMethod("Clone", BindingFlags.Public | BindingFlags.Static);
        return method ?? throw new InvalidOperationException("alphaTab's note copy was not found; the editor needs alphaTab 1.8.4.");
    }
}
