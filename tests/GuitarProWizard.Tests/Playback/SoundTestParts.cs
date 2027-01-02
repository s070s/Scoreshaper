using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

/// <summary>The sustain pedal of a keyboard on channel 0, as the device code makes its events.</summary>
internal static class PedalEvents
{
    public static MidiInputEvent Down(double milliseconds) => new(MidiInputKind.Sustain, 0, 0, 0, true, "", milliseconds);

    public static MidiInputEvent Up(double milliseconds) => new(MidiInputKind.Sustain, 0, 0, 0, false, "", milliseconds);
}

/// <summary>What the sound tests read from the program's parts.</summary>
internal static class SoundTestParts
{
    private const double MillisecondsPerSecond = 1000.0;

    /// <summary>The names of the keyboards that are on, in list order.</summary>
    public static IEnumerable<string> OnNames(this MidiInputDeviceList list) => list.Devices.Where(device => device.IsOn).Select(device => device.Name);

    /// <summary>Plays a whole song into arrays: each message is sent at its time, then <paramref name="tailMilliseconds"/> more are rendered so the last notes ring out.</summary>
    public static RenderedSound RenderSong(this SampledSynth synth, SoundTimeline timeline, int tailMilliseconds)
    {
        int total = SamplesAt(synth, timeline.LengthMilliseconds + tailMilliseconds);
        var left = new float[total];
        var right = new float[total];
        int done = 0;
        foreach (SoundEvent message in timeline.Events)
        {
            int due = Math.Min(total, SamplesAt(synth, message.Milliseconds));
            if (due > done)
            {
                synth.Render(left.AsSpan(done, due - done), right.AsSpan(done, due - done));
                done = due;
            }

            synth.Send(message.Packed);
        }

        synth.Render(left.AsSpan(done), right.AsSpan(done));
        return new RenderedSound(left, right, synth.SampleRate);
    }

    private static int SamplesAt(SampledSynth synth, double milliseconds) => (int)Math.Ceiling(milliseconds * synth.SampleRate / MillisecondsPerSecond);
}
