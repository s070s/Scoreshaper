using AlphaTab.Model;

namespace GuitarProWizard.Core.Pitch;

/// <summary>The beats of one bar that sound at the same time in two voices of a staff, by their start and end times.</summary>
internal static class VoiceOverlaps
{
    /// <summary>Every such pair once, the beat of the earlier voice first.</summary>
    public static IEnumerable<(Beat First, Beat Second)> Of(Bar bar)
    {
        // Most bars have one voice only.
        if (bar.Voices.Count(voice => !voice.IsEmpty) < 2)
        {
            return [];
        }

        var beats = bar.Voices.Where(voice => !voice.IsEmpty).SelectMany(voice => voice.Beats).ToList();
        return beats.SelectMany(first => beats
            .Where(second => second.Voice.Index > first.Voice.Index && SoundTogether(first, second))
            .Select(second => (first, second)));
    }

    private static bool SoundTogether(Beat first, Beat second) =>
        first.PlaybackStart < second.PlaybackStart + second.PlaybackDuration && second.PlaybackStart < first.PlaybackStart + first.PlaybackDuration;
}
