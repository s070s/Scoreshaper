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
    /// The template of a tie chain: a copy of its first note, without tie flags, that slides or hammers out as the last note of the chain does
    /// (that is where the chain's last piece will be written).
    /// </summary>
    internal static Note Detach(Note first, Note last)
    {
        var template = Clone(first);
        template.IsTieDestination = false;
        template.SlideOutType = last.SlideOutType;
        template.IsHammerPullOrigin = last.IsHammerPullOrigin;
        return template;
    }

    private static MethodInfo FindCloneMethod()
    {
        var method = Type.GetType(NoteClonerType)?.GetMethod("Clone", BindingFlags.Public | BindingFlags.Static);
        return method ?? throw new InvalidOperationException("alphaTab's note copy was not found; the editor needs alphaTab 1.8.4.");
    }
}
