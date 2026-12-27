using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Library;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A Guitar Pro 6 to 8 file keeps the time mark of a beat in seconds, alphaTab counts thousandths: without this the mark of 0:49 is drawn as 0:00.
/// <see cref="Export.GpifPlayingTimes"/> writes the seconds back.
/// </summary>
internal static class GpifTimerFixer
{
    public const double ThousandthsPerSecond = 1000;

    public static void Fix(Score score)
    {
        var timed = ScoreFacts.AllBeats(score).Where(beat => beat.ShowTimer && beat.Timer is not null).ToList();
        if (timed.Count == 0)
        {
            return;
        }

        double songSeconds = SongTiming.Read(score).PlayedSeconds;
        foreach (var beat in timed)
        {
            double number = beat.Timer!.Value;
            // Files that older versions saved hold thousandths already: a number of seconds past the end of the song. A small number past the end is
            // the mark of a part that was cut out of a longer song.
            bool isThousandths = number > songSeconds && number >= ThousandthsPerSecond;
            beat.Timer = isThousandths ? number : number * ThousandthsPerSecond;
        }
    }
}
