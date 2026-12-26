using System.IO;
using System.Text;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// Writes rendered sound as a WAV file: 16 bit, stereo, at the sound's sample rate (44.1 kHz). The mix is not changed, except that a sound that would go over full
/// scale (above 0 dB) is made quieter as a whole so its peak is exactly full scale: it never clips. An export of several files gives them all
/// the gain of the loudest one. The same sound gives the same bytes.
/// </summary>
public static class WavFile
{
    public const int ChannelCount = 2;
    public const int BitsPerSample = 16;
    public const int HeaderLength = 44;

    private const int FormatChunkLength = 16;
    private const short PcmFormat = 1;
    private const int BytesPerSample = BitsPerSample / 8;
    private const int BytesPerFrame = BytesPerSample * ChannelCount;
    private const int FramesPerBlock = 4096;
    private const float FullScale = 32767f;

    /// <summary>The factor the samples are multiplied by: 1, or less when the peak is above full scale.</summary>
    public static float GainOf(RenderedSound sound) => sound.Peak > 1f ? 1f / sound.Peak : 1f;

    /// <summary>The length of the whole file in bytes.</summary>
    public static long LengthOf(RenderedSound sound) => HeaderLength + ((long)sound.Left.Length * BytesPerFrame);

    public static byte[] ToBytes(RenderedSound sound)
    {
        using var stream = new MemoryStream();
        Write(stream, sound);
        return stream.ToArray();
    }

    /// <summary>Writes the sound as a WAV file, at the gain of the whole export when <paramref name="sharedGain"/> names one, else at its own (<see cref="GainOf"/>).</summary>
    public static void Write(Stream stream, RenderedSound sound, float? sharedGain = null)
    {
        int frameCount = sound.Left.Length;
        int dataLength = frameCount * BytesPerFrame;
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write("RIFF"u8);
        writer.Write(HeaderLength - 8 + dataLength);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(FormatChunkLength);
        writer.Write(PcmFormat);
        writer.Write((short)ChannelCount);
        writer.Write(sound.SampleRate);
        writer.Write(sound.SampleRate * BytesPerFrame);
        writer.Write((short)BytesPerFrame);
        writer.Write((short)BitsPerSample);
        writer.Write("data"u8);
        writer.Write(dataLength);

        float gain = sharedGain ?? GainOf(sound);
        var block = new byte[FramesPerBlock * BytesPerFrame];
        for (int first = 0; first < frameCount; first += FramesPerBlock)
        {
            int count = Math.Min(FramesPerBlock, frameCount - first);
            for (int frame = 0; frame < count; frame++)
            {
                BitConverter.TryWriteBytes(block.AsSpan(frame * BytesPerFrame, BytesPerSample), SampleOf(sound.Left[first + frame], gain));
                BitConverter.TryWriteBytes(block.AsSpan((frame * BytesPerFrame) + BytesPerSample, BytesPerSample), SampleOf(sound.Right[first + frame], gain));
            }

            writer.Write(block, 0, count * BytesPerFrame);
        }
    }

    private static short SampleOf(float value, float gain) => (short)Math.Clamp((int)MathF.Round(value * gain * FullScale), -short.MaxValue, short.MaxValue);
}
