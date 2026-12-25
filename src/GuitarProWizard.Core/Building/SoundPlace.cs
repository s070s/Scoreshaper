using AlphaTab.Model;

namespace GuitarProWizard.Core.Building;

/// <summary>Where a sound, volume or pan change of a bar is heard.</summary>
public static class SoundPlace
{
    /// <summary>
    /// The first beat of the first voice of the bar that is not empty, because a change on an unused voice is never played; the first beat of voice 1
    /// when every voice is empty.
    /// </summary>
    public static Beat? HeardBeat(Bar bar) => (bar.Voices.FirstOrDefault(voice => !voice.IsEmpty) ?? bar.Voices.FirstOrDefault())?.Beats.FirstOrDefault();
}
