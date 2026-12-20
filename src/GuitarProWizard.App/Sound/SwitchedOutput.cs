using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// The one output the playback engine knows: it hands every message to Windows' sound or to the sampled sound, whichever is in use now. The engine is made once,
/// so the choice can change without making it again. Windows' sound is in use until the sampled one is ready.
/// </summary>
internal sealed class SwitchedOutput : ISoundOutput
{
    /// <summary>Added to <see cref="Opened"/> for each switch, so the engine sees that the device changed and sends the settings of every channel again.</summary>
    private const int OpenedPerSwitch = 1_000_000;

    private readonly ISoundOutput windows;
    private volatile ISoundOutput current;
    private volatile SampledSynth? sampled;
    private int switches;

    public SwitchedOutput(ISoundOutput windows)
    {
        this.windows = windows;
        current = windows;
    }

    /// <summary>True while the sampled sound is in use.</summary>
    public bool IsSampled => sampled is not null;

    /// <summary>The sampled sound's synth while it is in use (to stop it), else null.</summary>
    public SampledSynth? Synth => sampled;

    public bool IsOpen => current.IsOpen;

    public bool IsAvailable => current.IsAvailable;

    public int Opened => (switches * OpenedPerSwitch) + current.Opened;

    public void Send(int message) => current.Send(message);

    public bool HasSetting(int message) => current.HasSetting(message);

    /// <summary>Windows' sound is used from now on; notes still sounding on the sampled one are cut.</summary>
    public void UseWindows() => Switch(windows, null);

    /// <summary>The sampled sound is used from now on; notes still sounding on Windows' are ended.</summary>
    public void UseSampled(SampledSynth synth) => Switch(synth, synth);

    private void Switch(ISoundOutput next, SampledSynth? nextSampled)
    {
        ISoundOutput previous = current;
        if (ReferenceEquals(previous, next))
        {
            return;
        }

        current = next;
        sampled = nextSampled;
        Interlocked.Increment(ref switches);
        if (previous.IsOpen)
        {
            foreach (int message in MidiLiveSound.StopEverything())
            {
                previous.Send(message);
            }
        }
    }
}
