using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A Guitar Pro 3 to 5 file can hold a bar without a single beat, and alphaTab gives such a bar no voice. All code after loading takes a voice for granted,
/// so the bar gets as many voices as the staff's other bars have, each with one empty beat, as alphaTab does for an empty voice.
/// </summary>
internal static class VoicelessBarFixer
{
    public static void Fix(Score score)
    {
        bool hasChanged = false;
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            hasChanged |= GiveVoices(staff);
        }

        if (hasChanged)
        {
            score.Finish(ScoreReader.CreateAlphaTabSettings());
        }
    }

    private static bool GiveVoices(Staff staff)
    {
        var bare = staff.Bars.Where(bar => bar.Voices.Count == 0).ToList();
        if (bare.Count == 0)
        {
            return false;
        }

        int voiceCount = Math.Max(1, staff.Bars.Max(bar => bar.Voices.Count));
        foreach (var bar in bare)
        {
            AddEmptyVoices(bar, voiceCount);
        }

        return true;
    }

    internal static void AddEmptyVoices(Bar bar, int voiceCount)
    {
        for (int number = 0; number < voiceCount; number++)
        {
            var voice = new Voice();
            bar.AddVoice(voice);
            ScoreFacts.AddEmptyBeat(voice);
        }
    }
}
