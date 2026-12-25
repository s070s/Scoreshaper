using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// The ties of the notes a bar plays, for the writers that write a bar marked "repeat the previous bar" as its notes. A
/// copied note keeps its ties inside the bar; at a bar line beside a sign the tie is looked up in what is played left and
/// right of the line. <c>bar</c> is the bar as written, <c>note</c> a note of <see cref="SimileWriter.PlayedBar"/> of it.
/// </summary>
internal static class PlayedTies
{
    public static bool IsHeldFromBefore(Bar bar, Note note)
    {
        var line = PartFixer.NoteLine(note);
        if (!IsBesideSign(bar.PreviousBar, bar) || NotesOnLine(note.Beat.Voice, line).First() != note)
        {
            return note.IsTieDestination;
        }

        return IsHeldOver(bar.PreviousBar!, bar, (int)note.Beat.Voice.Index, line);
    }

    public static bool IsHeldIntoNext(Bar bar, Note note)
    {
        var line = PartFixer.NoteLine(note);
        if (!IsBesideSign(bar, bar.NextBar) || NotesOnLine(note.Beat.Voice, line).Last() != note)
        {
            return note.IsTieOrigin;
        }

        return IsHeldOver(bar, bar.NextBar!, (int)note.Beat.Voice.Index, line);
    }

    private static bool IsBesideSign(Bar? left, Bar? right) =>
        left != null && right != null && (left.SimileMark != SimileMark.None || right.SimileMark != SimileMark.None);

    private static IEnumerable<Note> NotesOnLine(Voice voice, int line) =>
        voice.Beats.SelectMany(beat => beat.Notes).Where(note => PartFixer.NoteLine(note) == line);

    /// <summary>The left bar ends with a note on this line, and the right bar begins with a tied note of the same pitch there.</summary>
    private static bool IsHeldOver(Bar left, Bar right, int voiceIndex, int line)
    {
        var leftVoice = SimileWriter.PlayedBar(left).Voices.ElementAtOrDefault(voiceIndex);
        var rightVoice = SimileWriter.PlayedBar(right).Voices.ElementAtOrDefault(voiceIndex);
        if (leftVoice == null || rightVoice == null)
        {
            return false;
        }

        var end = leftVoice.Beats.LastOrDefault(beat => !beat.IsEmpty)?.Notes.FirstOrDefault(note => PartFixer.NoteLine(note) == line);
        var start = NotesOnLine(rightVoice, line).FirstOrDefault();
        return end != null && start != null && start.IsTieDestination && PitchOf(end) == PitchOf(start);
    }

    private static int PitchOf(Note note) => MusicReader.SoundingPitch(MusicReader.TieStart(note));
}
