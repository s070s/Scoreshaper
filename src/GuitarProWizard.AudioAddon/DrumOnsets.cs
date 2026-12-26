// Follows the research's band_drum_hits in research/audio/transcribe.py (method "drums-bands-whole") with librosa 1.0.1 (ISC
// licence, see the librosa notice shipped with the add-on): core.stft (centred, zero padded, Hann window, n_fft 2048),
// core.fft_frequencies, core.amplitude_to_db(ref=max, top_db=80), onset.onset_strength(S=...) and onset.onset_detect(
// onset_envelope=..., delta=0.2) with util.peak_pick (see OnsetDetector.cs).
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// Finds drum hits with no trained model: the onsets of three frequency bands, one per drum piece (kick, snare, hi-hat).
/// Toms and cymbals are not found.
/// </summary>
public static class DrumOnsets
{
    public const int HopLength = 256;
    public const double HitSeconds = 0.1;

    private const double Delta = 0.2; // onset_detect's own default is 0.07; the research found 0.2 better for drum bands
    private const double AmplitudeFloor = 1e-5; // amplitude_to_db's amin
    private const double TopDecibels = 80;

    // A band whose loudest value is 80 dB (TopDecibels) below the loudest of all bands holds no sound of its own.
    private const double SilentBandShare = 1e-4;

    // Silence put in front, so a hit at second 0 is a rise too; whole hops, so all later hits stay where they were.
    private const int LeadHops = 9;

    // The first pictures reach into that silence (each is 8 hops wide and centred on its place).
    private const int LeadPictures = LeadHops + 4;

    // General MIDI pitches; a bin belongs to a band when low <= its frequency < high, in Hz.
    private static readonly DrumBand[] Bands =
    [
        new(Pitch: 36, LowHertz: 30, HighHertz: 150), // kick (bass drum 1)
        new(Pitch: 38, LowHertz: 150, HighHertz: 2500), // snare (acoustic snare)
        new(Pitch: 42, LowHertz: 6000, HighHertz: 11000), // hi-hat (closed)
    ];

    private sealed record DrumBand(int Pitch, double LowHertz, double HighHertz);

    /// <summary>The drum hits of a mono signal, by start time.</summary>
    public static IReadOnlyList<FoundNote> Transcribe(float[] samples, int sampleRate, CancellationToken cancellation = default)
    {
        float[] padded = new float[(LeadHops * HopLength) + samples.Length];
        samples.CopyTo(padded, LeadHops * HopLength);
        double[][][] bandMagnitudes = BandMagnitudes(padded, sampleRate, cancellation); // [band][frame][bin]
        var hits = new List<FoundNote>();
        double loudest = bandMagnitudes.Max(Loudest);
        for (int band = 0; band < Bands.Length; band++)
        {
            // Such as the hi-hat band of a file with a low sample rate, which only holds what the conversion left.
            if (Loudest(bandMagnitudes[band]) < loudest * SilentBandShare)
            {
                continue;
            }

            double[][] decibels = ToDecibels(bandMagnitudes[band]);
            RaiseLeadToTheQuietLevel(decibels);
            double[] strength = OnsetDetector.SpectralFlux(decibels, HopLength);
            foreach (int frame in OnsetDetector.PickOnsetFrames(strength, sampleRate, HopLength, Delta))
            {
                double start = (double)(Math.Max(0, frame - LeadHops) * HopLength) / sampleRate;
                hits.Add(new FoundNote(Bands[band].Pitch, start, start + HitSeconds, Sure: true, HeardAsPitch: Bands[band].Pitch, AfterBend: false));
            }
        }

        return hits.OrderBy(hit => hit.StartSeconds).ToList();
    }

    // True silence in front of noise or ringing cymbals would be one huge jump that hides the later hits, so the pictures
    // that reach into it are raised, at each frequency, to the value a quarter of the other pictures stay below.
    private static void RaiseLeadToTheQuietLevel(double[][] decibels)
    {
        if (decibels.Length <= LeadPictures)
        {
            return;
        }

        for (int bin = 0; bin < decibels[0].Length; bin++)
        {
            double[] others = [.. decibels.Skip(LeadPictures).Select(frame => frame[bin]).Order()];
            double quietLevel = others[others.Length / 4];
            for (int frame = 0; frame < LeadPictures; frame++)
            {
                decibels[frame][bin] = Math.Max(decibels[frame][bin], quietLevel);
            }
        }
    }

    // The stft magnitudes of the bins of each band, frame by frame, so the whole spectrogram is never kept.
    private static double[][][] BandMagnitudes(float[] samples, int sampleRate, CancellationToken cancellation)
    {
        int[][] binsOfBand = Bands.Select(band => BinsBetween(band, sampleRate)).ToArray();
        int frameCount = OnsetDetector.FrameCount(samples.Length, HopLength);
        double[][][] magnitudes = binsOfBand.Select(bins => new double[frameCount][]).ToArray();
        double[] power = new double[(OnsetDetector.FrameLength / 2) + 1];
        for (int frame = 0; frame < frameCount; frame++)
        {
            cancellation.ThrowIfCancellationRequested();
            OnsetDetector.FillPowerSpectrum(samples, frame, HopLength, power);
            for (int band = 0; band < Bands.Length; band++)
            {
                magnitudes[band][frame] = binsOfBand[band].Select(bin => Math.Sqrt(power[bin])).ToArray();
            }
        }

        return magnitudes;
    }

    private static int[] BinsBetween(DrumBand band, int sampleRate)
    {
        int binCount = (OnsetDetector.FrameLength / 2) + 1;
        double hertzPerBin = (double)sampleRate / OnsetDetector.FrameLength;
        return Enumerable.Range(0, binCount).Where(bin => bin * hertzPerBin >= band.LowHertz && bin * hertzPerBin < band.HighHertz).ToArray();
    }

    private static double Loudest(double[][] magnitudes) => magnitudes.Max(frame => frame.Max());

    // amplitude_to_db(ref=np.max): decibels below the loudest value of the band, nothing lower than 80 below it.
    private static double[][] ToDecibels(double[][] magnitudes)
    {
        double reference = Math.Max(AmplitudeFloor, Loudest(magnitudes));
        double[][] decibels = magnitudes.Select(frame => frame.Select(value => 20 * Math.Log10(Math.Max(AmplitudeFloor, value) / reference)).ToArray()).ToArray();
        double highest = decibels.Max(frame => frame.Max());
        foreach (double[] frame in decibels)
        {
            for (int bin = 0; bin < frame.Length; bin++)
            {
                frame[bin] = Math.Max(frame[bin], highest - TopDecibels);
            }
        }

        return decibels;
    }
}
