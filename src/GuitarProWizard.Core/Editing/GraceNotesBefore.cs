using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>The grace notes that lead to notes: a tool that moves the sound of a note moves them along, whether or not they are selected.</summary>
internal static class GraceNotesBefore
{
    /// <summary>The notes of the grace beats right before the beats of these notes, each once.</summary>
    public static List<Note> Of(IEnumerable<Note> notes) => notes.Select(note => note.Beat).Where(beat => beat.GraceType == GraceType.None).Distinct()
        .SelectMany(beat => beat.Voice.Beats.Take((int)beat.Index).Reverse().TakeWhile(grace => grace.GraceType != GraceType.None))
        .SelectMany(grace => grace.Notes)
        .ToList();
}
