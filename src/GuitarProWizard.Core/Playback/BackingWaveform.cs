namespace GuitarProWizard.Core.Playback;

/// <summary>
/// The waveform of a backing audio file, as the loudest sample of each short stretch of the file (a "bin"), so the strip under the overview draws any width from
/// the same few numbers. Made on a pool thread when the file is added (the numbers are plain, so no sound device or window is involved).
/// </summary>
public static class BackingWaveform
{
    /// <summary>How many bins one second of the file has (a bin is 20 ms).</summary>
    public const int BinsPerSecond = 50;

    private const double FullScale = 32768;
    private const float SilentLevel = 0.0001f;
    private const float LoudEnough = 0.5f;
    private const double LoudShare = 0.99;

    /// <summary>The loudest sample of each bin, from 0 (silent) to 1 (full scale), over every channel of interleaved 16-bit frames.</summary>
    public static float[] Peaks(ReadOnlySpan<short> interleaved, int channels, int sampleRate)
    {
        if (channels < 1 || sampleRate < 1 || interleaved.Length == 0)
        {
            return [];
        }

        int framesPerBin = Math.Max(1, sampleRate / BinsPerSecond);
        int frameCount = interleaved.Length / channels;
        var peaks = new float[(frameCount + framesPerBin - 1) / framesPerBin];
        for (int frame = 0; frame < frameCount; frame++)
        {
            int bin = frame / framesPerBin;
            for (int channel = 0; channel < channels; channel++)
            {
                float level = (float)(Math.Abs((int)interleaved[(frame * channels) + channel]) / FullScale);
                peaks[bin] = Math.Max(peaks[bin], level);
            }
        }

        return peaks;
    }

    /// <summary>
    /// The heights the strip draws: the bins against the file's own loud places, so a quiet recording shows its shape too. A file that is loud enough stays as
    /// it is; a silent one gives only zeros. The loudest bin alone is not the measure: one click would make the strip flat again.
    /// </summary>
    public static float[] Heights(IReadOnlyList<float> peaks)
    {
        var sounding = peaks.Where(peak => peak >= SilentLevel).Order().ToList();
        if (sounding.Count == 0)
        {
            return new float[peaks.Count];
        }

        float loud = sounding[(int)Math.Ceiling(sounding.Count * LoudShare) - 1];
        if (loud >= LoudEnough)
        {
            return [.. peaks];
        }

        return [.. peaks.Select(peak => Math.Min(1, peak / loud))];
    }

    /// <summary>The loudest bin between two times of the file (seconds); 0 where the file has no sound (before its start, after its end, or an empty stretch).</summary>
    public static float PeakBetween(IReadOnlyList<float> peaks, double fromSeconds, double toSeconds)
    {
        if (peaks.Count == 0 || toSeconds <= 0 || toSeconds < fromSeconds)
        {
            return 0;
        }

        int first = Math.Max(0, (int)Math.Floor(fromSeconds * BinsPerSecond));
        int last = Math.Min(peaks.Count - 1, (int)Math.Floor(toSeconds * BinsPerSecond));
        float loudest = 0;
        for (int bin = first; bin <= last; bin++)
        {
            loudest = Math.Max(loudest, peaks[bin]);
        }

        return loudest;
    }
}
