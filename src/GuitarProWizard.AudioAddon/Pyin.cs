// Follows librosa 0.11.0 (ISC licence, see the librosa notice shipped with the add-on), librosa/core/pitch.py: pyin up to the
// observation probabilities (framing, thresholds, pitch bins), and its helper __pyin_helper (the trough priors, the
// no-trough probability, the candidates and the voiced probability). The Viterbi decoding that follows is step 2 (SS-AU-PYIN-B).
namespace GuitarProWizard.AudioAddon;

/// <summary>
/// The pitch candidates of one frame: for each pitch bin that got a chance, the chance (the "observation probability" of
/// librosa's pYIN), and the chance that the frame is voiced at all (the sum of those chances, at most 1).
/// </summary>
public sealed record PyinFrame(int[] Bins, double[] Probabilities, double VoicedProbability);

/// <summary>All frames of one signal and the pitch grid their bins refer to (bin 0 is the lowest frequency, 0.1 semitone apart).</summary>
public sealed record PyinCandidates(PyinFrame[] Frames, int BinCount, int BinsPerSemitone, double LowestHertz, int HopLength, int SampleRate)
{
    private const int SemitonesPerOctave = 12;

    public double BinToHertz(int bin) => LowestHertz * Math.Pow(2, (double)bin / (SemitonesPerOctave * BinsPerSemitone));

    public double FrameToSeconds(int frame) => (double)frame * HopLength / SampleRate;
}

/// <summary>Step 1 of pYIN: the pitch candidates with their probabilities for every frame of a mono signal.</summary>
public static class Pyin
{
    // librosa.pyin's defaults.
    public const int FrameLength = 2048;
    public const int HopLength = FrameLength / 4;
    private const int ThresholdCount = 100;
    private const int BetaAlpha = 2;
    private const int BetaBeta = 18;
    private const double BoltzmannParameter = 2;
    private const double Resolution = 0.1;
    private const double NoTroughProbability = 0.01;
    private const int SemitonesPerOctave = 12;
    private const int MaxThreads = 4; // the frames are independent, so they are found in parallel

    /// <summary>The number of frames librosa gives a signal of this length (centred frames: 1 + length // hop).</summary>
    public static int FrameCount(int sampleCount, int hopLength = HopLength) => 1 + (sampleCount / hopLength);

    /// <summary>Finds the candidates for every frame of <paramref name="samples"/>, searching only inside <paramref name="range"/>.</summary>
    public static PyinCandidates FindCandidates(float[] samples, int sampleRate, PitchRange range, int hopLength = HopLength, CancellationToken cancellation = default)
    {
        double lowestHertz = range.LowestHertz;
        double highestHertz = range.HighestHertz;
        ValidateInput(samples, sampleRate, lowestHertz, highestHertz);

        int minPeriod = (int)Math.Floor(sampleRate / highestHertz);
        int maxPeriod = Math.Min((int)Math.Ceiling(sampleRate / lowestHertz), FrameLength - 1);
        int binsPerSemitone = (int)Math.Ceiling(1.0 / Resolution);
        int binCount = (int)Math.Floor(SemitonesPerOctave * binsPerSemitone * Math.Log2(highestHertz / lowestHertz)) + 1;
        double[] betaProbabilities = BuildBetaProbabilities();

        PyinFrame[] frames = new PyinFrame[FrameCount(samples.Length, hopLength)];
        var options = new ParallelOptions { MaxDegreeOfParallelism = MaxThreads, CancellationToken = cancellation };
        Parallel.For(0, frames.Length, options, index =>
        {
            double[] frameBuffer = new double[FrameLength];
            CopyCenteredFrame(samples, index, hopLength, frameBuffer);
            double[] difference = YinDifference.CumulativeMeanNormalizedDifference(frameBuffer, minPeriod, maxPeriod);
            double[] shifts = YinDifference.ParabolicShifts(difference);
            double[] troughChances = TroughChances(difference, betaProbabilities);
            frames[index] = BuildFrame(difference, shifts, troughChances, sampleRate, minPeriod, lowestHertz, binCount, binsPerSemitone);
        });

        return new PyinCandidates(frames, binCount, binsPerSemitone, lowestHertz, hopLength, sampleRate);
    }

    private static void ValidateInput(float[] samples, int sampleRate, double lowestHertz, double highestHertz)
    {
        if (highestHertz > sampleRate / 2.0 || lowestHertz >= highestHertz)
        {
            throw new ArgumentException("The pitch range must satisfy 0 < lowest < highest <= half the sample rate.");
        }

        if (sampleRate / lowestHertz >= FrameLength - 1)
        {
            throw new ArgumentException("The lowest pitch is too low for the frame length: a period must fit into a frame.");
        }

        if (samples.Any(sample => !float.IsFinite(sample)))
        {
            throw new ArgumentException("The samples must be finite numbers.");
        }
    }

    // The prior over the thresholds: the chance of each of the ThresholdCount slices between 0 and 1 under beta(2, 18).
    private static double[] BuildBetaProbabilities()
    {
        double[] cdf = new double[ThresholdCount + 1];
        for (int index = 0; index <= ThresholdCount; index++)
        {
            cdf[index] = BetaDistribution.Cdf(Threshold(index), BetaAlpha, BetaBeta);
        }

        double[] probabilities = new double[ThresholdCount];
        for (int index = 0; index < ThresholdCount; index++)
        {
            probabilities[index] = cdf[index + 1] - cdf[index];
        }

        return probabilities;
    }

    // numpy.linspace(0, 1, ThresholdCount + 1)[index]
    private static double Threshold(int index) => index == ThresholdCount ? 1.0 : index * (1.0 / ThresholdCount);

    // The frame starts half a frame before sample index * hop; outside the signal librosa pads with zeros (pad_mode "constant").
    private static void CopyCenteredFrame(float[] samples, int frameIndex, int hopLength, double[] frameBuffer)
    {
        int start = (frameIndex * hopLength) - (FrameLength / 2);
        for (int position = 0; position < FrameLength; position++)
        {
            int sampleIndex = start + position;
            bool inside = sampleIndex >= 0 && sampleIndex < samples.Length;
            frameBuffer[position] = inside ? samples[sampleIndex] : 0;
        }
    }

    // Steps 2 to 5 of __pyin_helper: the chance of every local minimum ("trough") of the difference function.
    // Returns an array as long as the difference function, 0 where there is no trough.
    private static double[] TroughChances(double[] difference, double[] betaProbabilities)
    {
        double[] chances = new double[difference.Length];
        List<int> troughs = FindTroughs(difference);
        if (troughs.Count == 0)
        {
            return chances;
        }

        for (int thresholdIndex = 0; thresholdIndex < ThresholdCount; thresholdIndex++)
        {
            AddChancesForThreshold(difference, troughs, Threshold(thresholdIndex + 1), betaProbabilities[thresholdIndex], chances);
        }

        AddNoTroughChance(difference, troughs, betaProbabilities, chances);
        return chances;
    }

    // librosa's util.localmin with edge padding, except that the first bin counts when it is lower than its right neighbour.
    private static List<int> FindTroughs(double[] difference)
    {
        List<int> troughs = [];
        int last = difference.Length - 1;
        if (last >= 1 && difference[0] < difference[1])
        {
            troughs.Add(0);
        }

        for (int index = 1; index <= last; index++)
        {
            double right = index == last ? difference[index] : difference[index + 1];
            if (difference[index] < difference[index - 1] && difference[index] <= right)
            {
                troughs.Add(index);
            }
        }

        return troughs;
    }

    // The troughs below the threshold share the threshold's chance by a Boltzmann prior over their rank (smaller periods weigh more):
    // scipy.stats.boltzmann.pmf(rank, lambda, count) = (1 - e^-lambda) e^(-lambda rank) / (1 - e^(-lambda count)).
    private static void AddChancesForThreshold(double[] difference, List<int> troughs, double threshold, double thresholdChance, double[] chances)
    {
        int countBelow = troughs.Count(trough => difference[trough] < threshold);
        if (countBelow == 0)
        {
            return;
        }

        double normaliser = (1 - Math.Exp(-BoltzmannParameter)) / (1 - Math.Exp(-BoltzmannParameter * countBelow));
        double rankWeight = 1;
        foreach (int trough in troughs)
        {
            if (difference[trough] >= threshold)
            {
                continue;
            }

            chances[trough] += normaliser * rankWeight * thresholdChance;
            rankWeight *= Math.Exp(-BoltzmannParameter);
        }
    }

    // Thresholds below the deepest trough find no trough at all: a part of their chance goes to the deepest trough.
    private static void AddNoTroughChance(double[] difference, List<int> troughs, double[] betaProbabilities, double[] chances)
    {
        int deepest = troughs[0];
        foreach (int trough in troughs)
        {
            if (difference[trough] < difference[deepest])
            {
                deepest = trough;
            }
        }

        double chanceOfThresholdsBelow = 0;
        for (int thresholdIndex = 0; thresholdIndex < ThresholdCount; thresholdIndex++)
        {
            if (difference[deepest] < Threshold(thresholdIndex + 1))
            {
                break;
            }

            chanceOfThresholdsBelow += betaProbabilities[thresholdIndex];
        }

        chances[deepest] += NoTroughProbability * chanceOfThresholdsBelow;
    }

    // The second half of __pyin_helper: each trough with a chance becomes a candidate at its refined frequency's pitch bin.
    private static PyinFrame BuildFrame(double[] difference, double[] shifts, double[] chances, int sampleRate, int minPeriod, double lowestHertz, int binCount, int binsPerSemitone)
    {
        // A later candidate that lands in the same bin replaces the earlier one, as in librosa's array assignment.
        Dictionary<int, double> chanceByBin = [];
        for (int index = 0; index < difference.Length; index++)
        {
            if (chances[index] == 0)
            {
                continue;
            }

            double period = minPeriod + index + shifts[index];
            double bin = SemitonesPerOctave * binsPerSemitone * Math.Log2(sampleRate / period / lowestHertz);
            int clippedBin = (int)Math.Clamp(Math.Round(bin), 0, binCount);

            // librosa's clip allows bin == binCount, but that row belongs to the unvoiced states and is overwritten later.
            if (clippedBin < binCount)
            {
                chanceByBin[clippedBin] = chances[index];
            }
        }

        double voicedProbability = Math.Clamp(chanceByBin.Values.Sum(), 0, 1);
        return new PyinFrame([.. chanceByBin.Keys], [.. chanceByBin.Values], voicedProbability);
    }
}
