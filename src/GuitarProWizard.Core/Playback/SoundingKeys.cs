namespace GuitarProWizard.Core.Playback;

/// <summary>
/// The notes that sound, counted by MIDI track (chunk), channel and key. A synth ends every note of a key at one note-off, so while another note of the key
/// still sounds a note-off is held back; when the last one ends, all the held ones go out together (an output that ends one note for each note-off then keeps
/// none hanging). The end of a note that never started (left out, too late, or only struck in another track) is not sent. The player and the audio export count
/// with this.
/// </summary>
public sealed class SoundingKeys
{
    private const int ChannelCount = 16;
    private const int KeyCount = 128;

    private sealed class KeyNotes
    {
        /// <summary>The track of each note that sounds.</summary>
        public List<int> Chunks { get; } = [];

        /// <summary>The note-offs of ended notes that are not sent yet.</summary>
        public int Held { get; set; }
    }

    private readonly KeyNotes?[] keys = new KeyNotes?[ChannelCount * KeyCount];

    /// <summary>A note starts: the number of held note-offs to send just before it, so ended notes do not pile up in a chain of overlaps.</summary>
    public int Start(SoundEvent noteOn)
    {
        var notes = keys[PlaceOf(noteOn.Channel, noteOn.Data1)] ??= new KeyNotes();
        notes.Chunks.Add(noteOn.Chunk);
        int held = notes.Held;
        notes.Held = 0;
        return held;
    }

    /// <summary>A note ends: the number of note-offs to send now (0 while it is held back, and for a note that does not sound).</summary>
    public int End(SoundEvent noteOff)
    {
        var notes = keys[PlaceOf(noteOff.Channel, noteOff.Data1)];
        if (notes is null || !notes.Chunks.Remove(noteOff.Chunk))
        {
            return 0;
        }

        return Released(notes, ended: 1);
    }

    /// <summary>Ends the notes of these tracks (muted while they sound): for each key, the note-offs to send now.</summary>
    public IReadOnlyList<(int Channel, int Key, int Offs)> EndTracks(IReadOnlySet<int> chunks)
    {
        var ends = new List<(int Channel, int Key, int Offs)>();
        for (int place = 0; place < keys.Length; place++)
        {
            if (keys[place] is not { } notes)
            {
                continue;
            }

            int ended = notes.Chunks.RemoveAll(chunks.Contains);
            if (ended > 0 && Released(notes, ended) is int offs and > 0)
            {
                ends.Add((place / KeyCount, place % KeyCount, offs));
            }
        }

        return ends;
    }

    /// <summary>Ends every note: for each key, the note-offs to send (the sounding and the held ones).</summary>
    public IReadOnlyList<(int Channel, int Key, int Offs)> EndAll()
    {
        var ends = new List<(int Channel, int Key, int Offs)>();
        for (int place = 0; place < keys.Length; place++)
        {
            if (keys[place] is { } notes && notes.Chunks.Count + notes.Held > 0)
            {
                ends.Add((place / KeyCount, place % KeyCount, notes.Chunks.Count + notes.Held));
            }
        }

        Clear();
        return ends;
    }

    /// <summary>Forgets every note (the output that sounded them is gone).</summary>
    public void Clear() => Array.Clear(keys);

    private static int PlaceOf(int channel, int key) => (channel * KeyCount) + key;

    private static int Released(KeyNotes notes, int ended)
    {
        if (notes.Chunks.Count > 0)
        {
            notes.Held += ended;
            return 0;
        }

        int offs = notes.Held + ended;
        notes.Held = 0;
        return offs;
    }
}
