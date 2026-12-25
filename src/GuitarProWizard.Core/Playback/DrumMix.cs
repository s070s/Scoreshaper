namespace GuitarProWizard.Core.Playback;

/// <summary>
/// The rule for the drum channel, which all drum tracks share with the metronome's clicks. A channel has one volume and one pan, so the channel's volume stays at
/// full and each drum track's own volume is worked into the velocity of its hits (the live value of its slider, or else the highest volume the song gives the
/// track from the start of the hit up to its end, so a fade-in is heard). The pan is that of the last drum track that is heard. The player and the audio export
/// both send through this; the MIDI file is not changed.
/// </summary>
public sealed class DrumMix
{
    public const int Channel = ClickTrack.DrumChannel;
    public const int VolumeController = 7;
    public const int PanController = 10;
    private const int FullVolume = 127;

    private readonly byte[] hitVolumes;
    private readonly IReadOnlyList<int> drumChunks;

    private DrumMix(byte[] hitVolumes, IReadOnlyList<int> drumChunks, bool hasNotes)
    {
        this.hitVolumes = hitVolumes;
        this.drumChunks = drumChunks;
        HasNotes = hasNotes;
    }

    /// <summary>The setting that keeps the drum channel's volume at full.</summary>
    public static SoundEvent FullVolumeSetting { get; } = SoundEvent.Of(0, ClickTrack.ClickChunk, SoundEvent.ControllerKind, Channel, VolumeController, FullVolume);

    /// <summary>True when a note, of the song or of the metronome, sounds on the drum channel.</summary>
    public bool HasNotes { get; }

    /// <summary>Works out the volume of every hit of the song, once.</summary>
    public static DrumMix Of(IReadOnlyList<SoundEvent> events)
    {
        var hitVolumes = new byte[events.Count];
        var volumes = new Dictionary<int, int>();
        var sounding = new Dictionary<int, List<(int Index, int Key)>>();
        var chunks = new SortedSet<int>();
        bool hasNotes = false;
        for (int index = 0; index < events.Count; index++)
        {
            var message = events[index];
            if (message.Channel != Channel)
            {
                continue;
            }

            hasNotes |= message.IsNoteOn;
            if (message.Chunk == ClickTrack.ClickChunk)
            {
                continue;
            }

            chunks.Add(message.Chunk);
            if (!sounding.TryGetValue(message.Chunk, out var hits))
            {
                sounding[message.Chunk] = hits = [];
            }

            if (IsController(message, VolumeController))
            {
                volumes[message.Chunk] = message.Data2;
                hits.ForEach(hit => hitVolumes[hit.Index] = Math.Max(hitVolumes[hit.Index], message.Data2));
            }
            else if (message.IsNoteOn)
            {
                hitVolumes[index] = (byte)volumes.GetValueOrDefault(message.Chunk, FullVolume);
                hits.Add((index, message.Data1));
            }
            else if (message.IsNoteOff)
            {
                int found = hits.FindIndex(hit => hit.Key == message.Data1);
                if (found >= 0)
                {
                    hits.RemoveAt(found);
                }
            }
        }

        return new DrumMix(hitVolumes, [.. chunks], hasNotes);
    }

    /// <summary>The drum track whose pan counts: the last one that is heard; null when none is.</summary>
    public int? PanChunk(IReadOnlySet<int> silentChunks) => drumChunks.Where(chunk => !silentChunks.Contains(chunk)).Select(chunk => (int?)chunk).LastOrDefault();

    /// <summary>True for the pan of a drum track other than the one that counts.</summary>
    public static bool IsOtherPan(SoundEvent message, int? panChunk) => IsTrackSetting(message, PanController) && message.Chunk != panChunk;

    /// <summary>True for a drum track's own volume or pan.</summary>
    public static bool IsTrackSetting(SoundEvent message, int controller) =>
        message.Channel == Channel && message.Chunk != ClickTrack.ClickChunk && IsController(message, controller);

    /// <summary>
    /// The message at <paramref name="index"/> of the song as it is sent, or null when it is not sent: a hit at its track's volume (left out at 0), the channel's
    /// volume at full, and only the pan of <paramref name="panChunk"/>. Clicks and other channels are as they are (no index is read for them).
    /// </summary>
    public SoundEvent? AsSent(int index, SoundEvent message, int? panChunk, IReadOnlyDictionary<int, int>? liveVolumes = null)
    {
        if (message.Channel != Channel || message.Chunk == ClickTrack.ClickChunk)
        {
            return message;
        }

        if (message.IsNoteOn)
        {
            int volume = hitVolumes[index];
            if (volume > 0 && liveVolumes is not null && liveVolumes.TryGetValue(message.Chunk, out int live))
            {
                volume = live;
            }

            return volume == 0 ? null : message with { Data2 = VelocityAt(message.Data2, volume) };
        }

        if (IsOtherPan(message, panChunk))
        {
            return null;
        }

        return IsController(message, VolumeController) ? message with { Data2 = FullVolume } : message;
    }

    private static bool IsController(SoundEvent message, int controller) => message.Kind == SoundEvent.ControllerKind && message.Data1 == controller;

    /// <summary>A channel volume scales the loudness as a velocity does, so the share of the full volume is taken off the velocity; never down to a note-off.</summary>
    private static byte VelocityAt(int velocity, int volume) =>
        (byte)Math.Max(1, (int)Math.Round(velocity * volume / (double)FullVolume, MidpointRounding.AwayFromZero));
}
