namespace GuitarProWizard.Core.Playback;

/// <summary>
/// What the app does with a MIDI keyboard event once Windows has handed it over: the messages that sound it go straight to the output, beside a song
/// that may be playing. The app's input hub uses it with Windows' sound; the tests and the speed probe use it with an output that makes no sound.
/// Safe to call from several driver threads.
/// </summary>
public sealed class LiveKeyPlayer(ISoundOutput output, Func<bool> songPlays)
{
    private readonly MidiLiveSound live = new();

    /// <summary>
    /// Sounds the event with the active track's instrument (<paramref name="voice"/>; null: no track shows, so nothing new sounds). A key or the pedal let go
    /// still ends what it started. True when the event was handled here (it had a voice, or it ended something), so the caller can time it.
    /// </summary>
    public bool Play(MidiInputEvent played, LiveVoice? voice)
    {
        bool endsSomething = played.Kind == MidiInputKind.NoteOff || (played.Kind == MidiInputKind.Sustain && !played.IsSustainDown);
        if (voice is null && !endsSomething)
        {
            return false;
        }

        foreach (int message in live.MessagesFor(played, voice ?? default, songPlays()))
        {
            output.Send(message);
        }

        return true;
    }

    /// <summary>Ends every key still held and every pedal still down (a keyboard was unplugged, or the track changed under the fingers).</summary>
    public void ReleaseAll()
    {
        foreach (int message in live.ReleaseAll())
        {
            output.Send(message);
        }
    }
}
