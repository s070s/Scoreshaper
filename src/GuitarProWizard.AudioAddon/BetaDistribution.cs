// Replaces scipy.stats.beta.cdf, which librosa.pyin uses for its prior over the YIN thresholds (librosa 0.11.0, ISC licence,
// see the librosa notice shipped with the add-on).
namespace GuitarProWizard.AudioAddon;

/// <summary>The beta distribution for whole-number shape parameters, where the cumulative distribution has a closed form.</summary>
public static class BetaDistribution
{
    /// <summary>
    /// The chance that a beta(<paramref name="alpha"/>, <paramref name="beta"/>) value is at most <paramref name="x"/>.
    /// For whole numbers the regularised incomplete beta function equals the chance of at least alpha successes in
    /// alpha + beta - 1 tries with success chance x, so: 1 - sum over j below alpha of C(n, j) x^j (1 - x)^(n - j).
    /// </summary>
    public static double Cdf(double x, int alpha, int beta)
    {
        if (alpha < 1 || beta < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(alpha), "Both shape parameters must be whole numbers of at least 1.");
        }

        if (x <= 0)
        {
            return 0;
        }

        if (x >= 1)
        {
            return 1;
        }

        int tries = alpha + beta - 1;
        double chanceOfTooFew = 0;
        double binomialCoefficient = 1;
        for (int successes = 0; successes < alpha; successes++)
        {
            chanceOfTooFew += binomialCoefficient * Math.Pow(x, successes) * Math.Pow(1 - x, tries - successes);
            binomialCoefficient = binomialCoefficient * (tries - successes) / (successes + 1);
        }

        return 1 - chanceOfTooFew;
    }
}
