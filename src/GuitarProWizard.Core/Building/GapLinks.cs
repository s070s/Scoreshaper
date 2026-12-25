using AlphaTab.Model;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// A hammer-on, slide or slur leads to a later note. When that note stays behind (a gap after the bar, or the part's end), the mark would reach into whatever
/// comes there instead, so it is taken off. The links that lead back are cleared for every part when it is finished (<see cref="ScoreFacts.FinishChanges"/>).
/// </summary>
internal static class GapLinks
{
    public static void TakeOff(Score part, IReadOnlyList<int> sourceBars, BarPool pool)
    {
        foreach (var staff in part.Tracks.SelectMany(track => track.Staves))
        {
            int lastSongBar = 0;
            // Backwards, so each bar knows the last song bar of the unbroken run it belongs to.
            for (int position = sourceBars.Count - 1; position >= 0; position--)
            {
                bool endsItsRun = position == sourceBars.Count - 1 || PartFixer.StartsAfterGap(sourceBars, position + 1);
                lastSongBar = endsItsRun ? sourceBars[position] : lastSongBar;
                TakeOffBar(staff.Bars[position], endsItsRun, lastSongBar, pool);
            }
        }
    }

    private static void TakeOffBar(Bar bar, bool endsItsRun, int lastSongBar, BarPool pool)
    {
        bool LeadsOut(Note? next) =>
            next is not null && next.Beat.Voice.Bar != bar && (endsItsRun || pool.SongBarOf(next.Beat.Voice) > lastSongBar);

        foreach (var note in bar.Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes))
        {
            if (LeadsOut(note.HammerPullDestination))
            {
                note.IsHammerPullOrigin = false;
                note.HammerPullDestination = null;
            }

            if (LeadsOut(note.SlideTarget))
            {
                note.SlideOutType = SlideOutType.None;
                note.SlideTarget = null;
            }

            if (LeadsOut(note.SlurDestination))
            {
                note.SlurDestination!.IsSlurDestination = false;
                note.SlurDestination = null;
            }
        }
    }
}
