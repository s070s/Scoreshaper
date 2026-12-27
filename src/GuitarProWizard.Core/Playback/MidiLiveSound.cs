using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Playback;

/// <summary>
/// The sound the active track has: the MIDI channel (9 for drums), its instrument number, whether the track is a drum kit, which hi-hat edge
/// numbers the kit takes as its hi-hat, and the track's volume and pan as channel values (0 to 127).
/// </summary>
public readonly record struct LiveVoice(int Channel, int Program, bool IsDrums, HiHatEdgeKeys EdgeKeys = default, int Volume = 127, int Pan = 64);

/// <summary>
/// Turns what is played on a MIDI keyboard into the messages that sound it through the app's sound (SoundDevice) with the active track's instrument (FR-N17, BR-GH7, BR-GH8):
/// the same note-on and note-off messages the computer-keyboard piano's preview makes, but sent live, so a key held sounds until it is let go.
/// Velocity is as played, but on a drum track the track's volume is in it (the drum channel is at full). While a song plays the channel already has its
/// instrument, volume and pan, so none is sent then. Safe to call from several driver threads.
/// </summary>
public sealed class MidiLiveSound
{
    private const int VolumeController = 7;
    private const int PanController = 10;
    private const int FullVolume = 127;
    private const int SustainController = 64;
    private const int SustainDownValue = 127;
    private const int AllNotesOffController = 123;
    private const int ChannelCount = 16;
    private static readonly int[] NoMessages = [];

    private readonly object gate = new();
    private readonly Dictionary<int, int> channelOfHeldKey = [];
    private readonly HashSet<int> channelsWithPedalDown = [];

    /// <summary>The messages to send for the event; none for a note-off of a key that was never struck here.</summary>
    public int[] MessagesFor(MidiInputEvent played, LiveVoice voice, bool songPlays)
    {
        switch (played.Kind)
        {
            case MidiInputKind.NoteOn:
                return NoteOn(played, voice, songPlays);
            case MidiInputKind.NoteOff:
                return NoteOff(played);
            default:
                return played.IsSustainDown ? PedalDown(voice) : PedalUp(voice);
        }
    }

    /// <summary>Whether the key is held and sounds on the channel.</summary>
    public bool IsKeyHeld(int channel, int key)
    {
        lock (gate)
        {
            return channelOfHeldKey.TryGetValue(key, out int held) && held == channel;
        }
    }

    /// <summary>Whether a key or the pedal is held on the channel.</summary>
    public bool IsAnythingHeld(int channel)
    {
        lock (gate)
        {
            return channelsWithPedalDown.Contains(channel) || channelOfHeldKey.ContainsValue(channel);
        }
    }

    /// <summary>Whether the pedal is held down on the channel.</summary>
    public bool IsPedalDown(int channel)
    {
        lock (gate)
        {
            return channelsWithPedalDown.Contains(channel);
        }
    }

    /// <summary>
    /// Releases every key still held and every pedal still down (a keyboard was unplugged or switched off, or the track changed under the fingers), so nothing
    /// hangs in the synth.
    /// </summary>
    public int[] ReleaseAll()
    {
        lock (gate)
        {
            var messages = channelOfHeldKey
                .Select(held => SoundEvent.Of(0, 0, SoundEvent.NoteOffKind, held.Value, held.Key, 0).Packed)
                .Concat(channelsWithPedalDown.Select(PedalMessage(0)))
                .ToArray();
            channelOfHeldKey.Clear();
            channelsWithPedalDown.Clear();
            return messages;
        }
    }

    /// <summary>
    /// The messages of Stop all sound: all notes off and the sustain pedal up on every channel, whoever started the sound (the song, the preview or a keyboard),
    /// so nothing keeps ringing.
    /// </summary>
    public static int[] StopEverything() =>
    [
        .. Enumerable.Range(0, ChannelCount).Select(channel => SoundEvent.Of(0, 0, SoundEvent.ControllerKind, channel, AllNotesOffController, 0).Packed),
        .. Enumerable.Range(0, ChannelCount).Select(PedalMessage(0)),
    ];

    private static Func<int, int> PedalMessage(int value) =>
        channel => SoundEvent.Of(0, 0, SoundEvent.ControllerKind, channel, SustainController, value).Packed;

    private int[] PedalDown(LiveVoice voice)
    {
        lock (gate)
        {
            channelsWithPedalDown.Add(voice.Channel);
        }

        return [PedalMessage(SustainDownValue)(voice.Channel)];
    }

    // The pedal lifts on every channel it went down on, even when the track changed or no track shows now; else the synth would hold those notes on.
    private int[] PedalUp(LiveVoice voice)
    {
        lock (gate)
        {
            // A pedal-up for a pedal never pressed here sends nothing, as for a key never struck here: else it would lift the song's own sustain.
            if (channelsWithPedalDown.Count == 0)
            {
                return NoMessages;
            }

            var messages = channelsWithPedalDown.Select(PedalMessage(0)).ToArray();
            channelsWithPedalDown.Clear();
            return messages;
        }
    }

    private int[] NoteOn(MidiInputEvent played, LiveVoice voice, bool songPlays)
    {
        // A silent track is heard while no song plays, so keys can be tried; beside the song it stays silent.
        int volume = voice.Volume > 0 || songPlays ? voice.Volume : TrackLevels.StandardChannelVolume;
        if (voice.IsDrums && volume == 0)
        {
            return NoMessages;
        }

        lock (gate)
        {
            channelOfHeldKey[played.Key] = voice.Channel;
        }

        int velocity = voice.IsDrums ? DrumMix.VelocityAt(played.Velocity, volume) : played.Velocity;
        int note = SoundEvent.Of(0, 0, SoundEvent.NoteOnKind, voice.Channel, played.Key, velocity).Packed;
        if (songPlays)
        {
            return [note];
        }

        if (voice.IsDrums)
        {
            return [Controller(voice, VolumeController, FullVolume), Controller(voice, PanController, voice.Pan), note];
        }

        int instrument = SoundEvent.Of(0, 0, SoundEvent.ProgramKind, voice.Channel, voice.Program, 0).Packed;
        return [instrument, Controller(voice, VolumeController, volume), Controller(voice, PanController, voice.Pan), note];
    }

    private static int Controller(LiveVoice voice, int controller, int value) =>
        SoundEvent.Of(0, 0, SoundEvent.ControllerKind, voice.Channel, controller, value).Packed;

    private int[] NoteOff(MidiInputEvent played)
    {
        lock (gate)
        {
            // The note ends on the channel it started on, even when the active track changed meanwhile.
            if (!channelOfHeldKey.Remove(played.Key, out int channel))
            {
                return NoMessages;
            }

            return [SoundEvent.Of(0, 0, SoundEvent.NoteOffKind, channel, played.Key, 0).Packed];
        }
    }
}
