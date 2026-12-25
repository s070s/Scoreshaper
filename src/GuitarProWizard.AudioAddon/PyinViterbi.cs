// Follows librosa (ISC licence, see the librosa notice shipped with the add-on): the end of pyin in librosa/core/pitch.py
// (the transition matrix from max_transition_rate and switch_prob, the observation matrix, the uniform p_init, and the final
// f0 / voiced_flag), sequence.transition_local (triangle window, no wrap), sequence.transition_loop(2, ...) combined with
// numpy.kron, and sequence.viterbi / _viterbi (log-space with util.tiny added, first maximum wins).
// The research ran librosa 1.0.1, whose pyin passes transition_min_prob=1e-4 to the Viterbi step: only moves with a chance of
// at least that are considered (librosa 0.11.0 considers all, even those with chance 0). This follows 1.0.1.
// librosa builds the full (2 x bins)^2 matrix; here the moves are looked up in the band of the local transition only.
namespace GuitarProWizard.AudioAddon;

/// <summary>The pitch of every frame: <see cref="Hertz"/> is meaningful only where <see cref="Voiced"/> is true. <see cref="VoicedChance"/> is how sure the finder is of a tone there.</summary>
public sealed record PitchTrack(double[] Hertz, bool[] Voiced, double[] VoicedChance, int HopLength, int SampleRate)
{
    public int FrameCount => Hertz.Length;

    public double FrameToSeconds(int frame) => (double)frame * HopLength / SampleRate;
}

/// <summary>Step 2 of pYIN: the most likely path of pitch bins, voiced or unvoiced, through the candidates of all frames.</summary>
public static class PyinViterbi
{
    public const double MaxTransitionRate = 35.92; // semitones per second
    public const double SwitchProbability = 0.01;
    public const double MinTransitionProbability = 1e-4;
    private const double Tiny = 2.2250738585072014e-308; // numpy.finfo(float64).tiny, added before every logarithm
    private const int SemitonesPerOctave = 12;
    private const int StateKinds = 2; // voiced and unvoiced

    /// <summary>
    /// How many bins to each side of a bin the pitch may move in one frame. librosa's window is round(rate * 12 * hop / sr)
    /// semitones * bins per semitone + 1 bins wide (101 here, always odd as the bins per semitone is 10).
    /// </summary>
    public static int BandHalfWidth(PyinCandidates candidates)
    {
        int semitonesPerFrame = (int)Math.Round(MaxTransitionRate * SemitonesPerOctave * candidates.HopLength / candidates.SampleRate, MidpointRounding.ToEven);
        return semitonesPerFrame * candidates.BinsPerSemitone / 2;
    }

    /// <summary>The pitch track of the candidates, as librosa.pyin returns it.</summary>
    public static PitchTrack Track(PyinCandidates candidates, CancellationToken cancellation = default)
    {
        double[][] logObservations = new double[candidates.Frames.Length][];
        for (int frame = 0; frame < logObservations.Length; frame++)
        {
            cancellation.ThrowIfCancellationRequested();
            logObservations[frame] = LogObservation(candidates.Frames[frame], candidates.BinCount);
        }

        int[] states = Decode(logObservations, candidates.BinCount, BandHalfWidth(candidates), SwitchProbability, MinTransitionProbability, cancellation);

        double[] hertz = new double[states.Length];
        bool[] voiced = new bool[states.Length];
        for (int index = 0; index < states.Length; index++)
        {
            voiced[index] = states[index] < candidates.BinCount;
            hertz[index] = candidates.BinToHertz(states[index] % candidates.BinCount);
        }

        double[] voicedChance = [.. candidates.Frames.Select(frame => frame.VoicedProbability)];
        return new PitchTrack(hertz, voiced, voicedChance, candidates.HopLength, candidates.SampleRate);
    }

    // The log of the observation matrix column of one frame: the voiced states hold the candidates' chances (0 elsewhere),
    // the unvoiced states share what is left.
    private static double[] LogObservation(PyinFrame frame, int binCount)
    {
        double[] log = new double[StateKinds * binCount];
        Array.Fill(log, Math.Log(Tiny), 0, binCount);
        for (int index = 0; index < frame.Bins.Length; index++)
        {
            log[frame.Bins[index]] = Math.Log(frame.Probabilities[index] + Tiny);
        }

        Array.Fill(log, Math.Log(((1 - frame.VoicedProbability) / binCount) + Tiny), binCount, binCount);
        return log;
    }

    /// <summary>
    /// The Viterbi path. State = kind * binCount + bin (kind 0 voiced, 1 unvoiced). A move changes the bin by at most
    /// <paramref name="halfWidth"/> (triangle weights, rows normalised at the edges) and keeps the kind with chance
    /// 1 - <paramref name="switchProbability"/>. Moves with a chance below <paramref name="minTransitionProbability"/> are not
    /// considered (outside the band the chance is 0).
    /// </summary>
    public static int[] Decode(double[][] logObservations, int binCount, int halfWidth, double switchProbability, double minTransitionProbability, CancellationToken cancellation = default)
    {
        int stateCount = StateKinds * binCount;
        int frameCount = logObservations.Length;
        if (frameCount == 0)
        {
            return [];
        }

        double[][] stayCosts = MoveLogChances(binCount, halfWidth, 1 - switchProbability, minTransitionProbability);
        double[][] switchCosts = MoveLogChances(binCount, halfWidth, switchProbability, minTransitionProbability);

        double[] previous = new double[stateCount];
        double[] current = new double[stateCount];
        for (int state = 0; state < stateCount; state++)
        {
            previous[state] = logObservations[0][state] + Math.Log((1.0 / stateCount) + Tiny);
        }

        ushort[][] pointers = new ushort[frameCount][];
        for (int frame = 1; frame < frameCount; frame++)
        {
            cancellation.ThrowIfCancellationRequested();
            pointers[frame] = new ushort[stateCount];
            for (int kind = 0; kind < StateKinds; kind++)
            {
                for (int bin = 0; bin < binCount; bin++)
                {
                    int state = (kind * binCount) + bin;
                    double best = double.NegativeInfinity;
                    int bestFrom = 0;
                    for (int fromKind = 0; fromKind < StateKinds; fromKind++)
                    {
                        double[][] costs = fromKind == kind ? stayCosts : switchCosts;
                        int first = Math.Max(0, bin - halfWidth);
                        int last = Math.Min(binCount - 1, bin + halfWidth);
                        for (int fromBin = first; fromBin <= last; fromBin++)
                        {
                            int from = (fromKind * binCount) + fromBin;
                            double value = previous[from] + costs[fromBin][Math.Abs(fromBin - bin)];
                            if (value > best)
                            {
                                best = value;
                                bestFrom = from;
                            }
                        }
                    }

                    current[state] = logObservations[frame][state] + best;
                    pointers[frame][state] = (ushort)bestFrom;
                }
            }

            (previous, current) = (current, previous);
        }

        return Backtrack(previous, pointers);
    }

    private static int[] Backtrack(double[] last, ushort[][] pointers)
    {
        int[] states = new int[pointers.Length];
        states[^1] = IndexOfFirstMaximum(last);
        for (int frame = pointers.Length - 2; frame >= 0; frame--)
        {
            states[frame] = pointers[frame + 1][states[frame + 1]];
        }

        return states;
    }

    private static int IndexOfFirstMaximum(double[] values)
    {
        int best = 0;
        for (int index = 1; index < values.Length; index++)
        {
            if (values[index] > values[best])
            {
                best = index;
            }
        }

        return best;
    }

    // The log chance of a move from a bin to a bin at each distance, scaled by the chance of keeping or changing the kind; -infinity
    // where the chance is below the minimum. The local chance is the triangle window of width 2 * halfWidth + 1
    // ((halfWidth + 1 - distance) / (halfWidth + 1), as scipy), cut at the edges of the bins and normalised per source bin.
    private static double[][] MoveLogChances(int binCount, int halfWidth, double kindChance, double minChance)
    {
        double[][] logChances = new double[binCount][];
        for (int from = 0; from < binCount; from++)
        {
            double rowSum = 0;
            for (int to = Math.Max(0, from - halfWidth); to <= Math.Min(binCount - 1, from + halfWidth); to++)
            {
                rowSum += Weight(Math.Abs(to - from), halfWidth);
            }

            logChances[from] = new double[halfWidth + 1];
            for (int distance = 0; distance <= halfWidth; distance++)
            {
                double chance = kindChance * (Weight(distance, halfWidth) / rowSum);
                logChances[from][distance] = chance >= minChance ? Math.Log(chance + Tiny) : double.NegativeInfinity;
            }
        }

        return logChances;
    }

    private static double Weight(int distance, int halfWidth) => (double)(halfWidth + 1 - distance) / (halfWidth + 1);
}
