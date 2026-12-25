using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The notes held over a bar line into a bar. A command that only adds rests before them takes their tie off (finishing the bars finds a rest before
/// them), so its Undo needs the marks back and the result says how many notes are struck again.
/// </summary>
internal static class HeldNotes
{
    /// <summary>The held notes of the first beat of every voice of the bars.</summary>
    public static List<Note> At(IEnumerable<Bar> bars) =>
        [.. bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats.Take(1)).SelectMany(beat => beat.Notes).Where(note => note.IsTieDestination)];

    /// <summary>"" when no note is struck again, else the sentence that says how many are.</summary>
    public static string StruckSentence(int count) => count switch
    {
        0 => "",
        1 => "1 held note is struck again after the new rests.",
        _ => $"{count} held notes are struck again after the new rests.",
    };
}
