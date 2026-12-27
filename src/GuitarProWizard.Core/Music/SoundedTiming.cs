using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>
/// The start and length a beat sounds with inside its bar, for comparing music. alphaTab works the swing sign of a bar in
/// only when it plays, and takes the time of a grace note before a bar from the last beat of the bar before it.
/// </summary>
public static class SoundedTiming
{
    private const int EighthTicks = 480;
    private const int SixteenthTicks = 240;

    public static (int Start, int Duration) Of(Beat beat) => Swung(beat, (int)beat.PlaybackStart, WrittenLength(beat));

    /// <summary>The beat's length; the last beat of a bar gets back what grace notes before the next bar took from it.</summary>
    private static int WrittenLength(Beat beat)
    {
        int length = (int)beat.PlaybackDuration;
        var voice = beat.Voice;
        var nextBar = voice.Bar.NextBar;
        bool isLastBeat = (int)beat.Index == voice.Beats.Count - 1;
        if (!isLastBeat || nextBar == null || (int)voice.Index >= nextBar.Voices.Count)
        {
            return length;
        }

        var graceNotes = nextBar.Voices[(int)voice.Index].Beats.TakeWhile(next => next.GraceType == GraceType.BeforeBeat);
        return length + graceNotes.Sum(next => (int)next.PlaybackDuration);
    }

    /// <summary>
    /// alphaTab's rule: two neighbour beats of the sign's note value, the first on an even place of the pair, share the
    /// pair's time unevenly. Every other beat keeps its start and length.
    /// </summary>
    private static (int Start, int Duration) Swung(Beat beat, int start, int length)
    {
        var feel = beat.Voice.Bar.MasterBar.TripletFeel;
        if (feel == TripletFeel.NoTripletFeel)
        {
            return (start, length);
        }

        int noteTicks = NoteTicksOf(feel);
        if (length != noteTicks || start % noteTicks != 0)
        {
            return (start, length);
        }

        int pairTicks = noteTicks * 2;
        bool isFirst = start % pairTicks == 0;
        var partner = isFirst ? beat.NextBeat : beat.PreviousBeat;
        if (partner == null || partner.Voice != beat.Voice || WrittenLength(partner) != noteTicks)
        {
            return (start, length);
        }

        int firstTicks = FirstNoteTicks(feel, pairTicks);
        return isFirst ? (start, firstTicks) : (start - noteTicks + firstTicks, pairTicks - firstTicks);
    }

    /// <summary>The note value the swing sign pairs up.</summary>
    internal static int NoteTicksOf(TripletFeel feel) =>
        feel is TripletFeel.Triplet8th or TripletFeel.Dotted8th or TripletFeel.Scottish8th ? EighthTicks : SixteenthTicks;

    /// <summary>How long the first note of a swung pair lasts.</summary>
    internal static int FirstNoteTicks(TripletFeel feel, int pairTicks) => feel switch
    {
        TripletFeel.Triplet8th or TripletFeel.Triplet16th => pairTicks * 2 / 3,
        TripletFeel.Dotted8th or TripletFeel.Dotted16th => pairTicks * 3 / 4,
        _ => pairTicks / 4,
    };
}
