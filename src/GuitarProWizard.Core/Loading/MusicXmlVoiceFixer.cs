using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// MusicXML numbers the voices through a whole part (the second staff has 5 to 8), but alphaTab's reader takes the number as the
/// place in the staff, so a left hand in voice 5 sits behind four empty voices, where no editor tool and no writer looks. On each
/// staff the voices that are empty in every bar are left out and the used ones move down, in the same order in all bars.
/// Only MusicXML files are changed: in other files an empty first voice is on purpose.
/// </summary>
public static class MusicXmlVoiceFixer
{
    public static void Fix(Score score, byte[] fileBytes)
    {
        if (!FileSignatures.IsMusicXml(fileBytes))
        {
            return;
        }

        bool isMoved = false;
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            isMoved |= LeaveOutUnusedVoices(staff);
        }

        if (isMoved)
        {
            // The links between beats and the bars' notes of their used voices are made new.
            score.Finish(ScoreReader.CreateAlphaTabSettings());
        }
    }

    /// <summary>True when a voice of the staff moved down.</summary>
    private static bool LeaveOutUnusedVoices(Staff staff)
    {
        int voiceCount = staff.Bars.Select(bar => bar.Voices.Count).DefaultIfEmpty().Max();
        var used = Enumerable.Range(0, voiceCount)
            .Where(index => staff.Bars.Any(bar => index < bar.Voices.Count && !bar.Voices[index].IsEmpty))
            .ToList();
        if (used.SequenceEqual(Enumerable.Range(0, used.Count)))
        {
            return false;
        }

        foreach (var bar in staff.Bars)
        {
            var kept = used.Where(index => index < bar.Voices.Count).Select(index => bar.Voices[index]).ToList();
            bar.Voices.Clear();
            kept.ForEach(bar.AddVoice);
        }

        // alphaTab only adds to this list, so the old voice numbers would stay.
        staff.FilledVoices.Clear();
        return true;
    }
}
