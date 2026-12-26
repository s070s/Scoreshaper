using System.Reflection;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Empty space is the editor's own state: a file holds rests there. alphaTab writes each empty beat of a gap inside a voice as a rest of its note value, dots and tuplet (BeatLengthFixer gives the gaps of a loaded file such values), but a voice that is
/// empty from end to end (a bar whose only rest was deleted) as a voice with no beats, which reopens as empty space. For the write such a first voice is marked as
/// one that has beats (its empty beats are then written as rests of their own lengths) and put back after, so the song in the editor never changes.
/// The mark is alphaTab's private flag of the voice (its public property only reads it); only that flag changes, never a beat, because a backup is
/// written on a pool thread while the musician may edit: a beat changed there could be overwritten.
/// </summary>
internal static class EmptySpaceFile
{
    private const double SameLengthTicks = 1;
    private static readonly FieldInfo? VoiceIsEmpty = typeof(Voice).GetField("_isEmpty", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>Runs <paramref name="write"/> (it writes the song) while the whole-bar empty space of the first voice shows as rests.</summary>
    public static byte[] Write(Score score, Func<byte[]> write)
    {
        var voices = VoiceIsEmpty is null ? [] : WholeBarGaps(score);
        voices.ForEach(voice => VoiceIsEmpty!.SetValue(voice, false));
        try
        {
            return write();
        }
        finally
        {
            // Worked out again, not remembered: an edit that filled the bar meanwhile (a backup is written on a pool thread) must stay filled.
            voices.ForEach(voice => VoiceIsEmpty!.SetValue(voice, voice.Beats.All(beat => beat.IsEmpty)));
        }
    }

    /// <summary>Sets the voice's mark of holding nothing, for a command that gives a bar its unused voice back.</summary>
    internal static void MarkEmpty(Voice voice, bool isEmpty) => VoiceIsEmpty?.SetValue(voice, isEmpty);

    /// <summary>The first voices that are one gap from the bar's start to its end. An empty voice 2 to 4 holds nothing, so it stays unused in the file, however long its empty beats are.</summary>
    private static List<Voice> WholeBarGaps(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).Where(voice => voice.Index == 0 && IsWholeBarGap(voice)).ToList();

    /// <summary>True when the voice is empty space from the bar's start to its end.</summary>
    internal static bool IsWholeBarGap(Voice voice) =>
        voice.IsEmpty && voice.Beats.Count > 0
        && Math.Abs(voice.Beats.Sum(beat => RhythmCommand.Ticks(beat.Duration, (int)beat.Dots)) - voice.Bar.MasterBar.CalculateDuration()) < SameLengthTicks;
}
