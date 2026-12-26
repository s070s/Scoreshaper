using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Playback;

/// <summary>How much of a backing audio file may be kept in memory, counted in 16-bit samples of both sides.</summary>
public static class BackingAudioRoom
{
    private const int ShareOfMemory = 4;
    private const int Channels = 2;

    /// <summary>The most samples one file may take: a quarter of the memory of the PC, and never more than one array holds.</summary>
    public static long MostSamples(long memoryBytes) => Math.Min(Array.MaxLength, memoryBytes / ShareOfMemory / sizeof(short));

    /// <summary>The samples of a file of this length and one second more; 0 when the length is not known.</summary>
    public static long SamplesOf(TimeSpan length, int sampleRate) =>
        length > TimeSpan.Zero ? (long)((length.TotalSeconds + 1) * sampleRate) * Channels : 0;

    /// <summary>
    /// The samples to make room for: what the file claims, or, when that is too many, what <paramref name="count"/> finds, as a file can claim far more than it holds.
    /// </summary>
    /// <exception cref="InvalidDataException">The file really is too long.</exception>
    public static long SamplesToKeep(long claimed, long most, Func<long> count)
    {
        if (claimed <= most)
        {
            return claimed;
        }

        long counted = count();
        if (counted > most)
        {
            throw new InvalidDataException(BackingAudioText.TooLong);
        }

        return counted;
    }
}

/// <summary>
/// The one array the samples of a backing audio file are read into. It is made larger only when the file is longer than it said; a file of unknown length starts
/// with one minute.
/// </summary>
public sealed class BackingAudioSamples(long room, int sampleRate, long most)
{
    private const int Channels = 2;
    private const int SecondsWithoutALength = 60;

    private short[] samples = new short[Math.Min(room > 0 ? room : (long)sampleRate * Channels * SecondsWithoutALength, most)];

    /// <summary>The array; only its first <see cref="Count"/> samples are filled.</summary>
    public short[] Array => samples;

    public int Count { get; private set; }

    /// <exception cref="InvalidDataException">The file is longer than may be kept.</exception>
    public void Add(short left, short right)
    {
        if (Count + Channels > samples.Length)
        {
            Grow();
        }

        samples[Count] = left;
        samples[Count + 1] = right;
        Count += Channels;
    }

    private void Grow()
    {
        long larger = Math.Min(samples.Length * 2L, most);
        if (larger < Count + Channels)
        {
            throw new InvalidDataException(BackingAudioText.TooLong);
        }

        System.Array.Resize(ref samples, (int)larger);
    }
}
