namespace GuitarProWizard.AudioAddon;

/// <summary>
/// A small radix-2 fast Fourier transform. It replaces the FFT librosa gets from numpy/scipy inside
/// audio.autocorrelate, so the add-on needs no extra package.
/// </summary>
public static class Fft
{
    /// <summary>The smallest power of two that is at least <paramref name="minimum"/>.</summary>
    public static int NextPowerOfTwo(int minimum)
    {
        int size = 1;
        while (size < minimum)
        {
            size *= 2;
        }

        return size;
    }

    /// <summary>
    /// Transforms the complex signal (<paramref name="real"/>, <paramref name="imaginary"/>) in place.
    /// Both arrays must have the same power-of-two length.
    /// </summary>
    public static void Transform(double[] real, double[] imaginary)
    {
        int size = real.Length;
        if (size != imaginary.Length || size == 0 || (size & (size - 1)) != 0)
        {
            throw new ArgumentException("The FFT needs two arrays of the same power-of-two length.");
        }

        ReorderByReversedBits(real, imaginary);

        for (int half = 1; half < size; half *= 2)
        {
            CombineHalves(real, imaginary, half);
        }
    }

    private static void ReorderByReversedBits(double[] real, double[] imaginary)
    {
        int size = real.Length;
        int reversed = 0;
        for (int index = 0; index < size - 1; index++)
        {
            if (index < reversed)
            {
                (real[index], real[reversed]) = (real[reversed], real[index]);
                (imaginary[index], imaginary[reversed]) = (imaginary[reversed], imaginary[index]);
            }

            // Count up in reversed bit order.
            int bit = size / 2;
            while (bit >= 1 && (reversed & bit) != 0)
            {
                reversed ^= bit;
                bit /= 2;
            }

            reversed |= bit;
        }
    }

    // One butterfly stage: joins pairs of transformed blocks of length "half" into blocks of length 2 * half.
    private static void CombineHalves(double[] real, double[] imaginary, int half)
    {
        double angleStep = -Math.PI / half;
        for (int offset = 0; offset < half; offset++)
        {
            double cosine = Math.Cos(angleStep * offset);
            double sine = Math.Sin(angleStep * offset);
            for (int top = offset; top < real.Length; top += 2 * half)
            {
                int bottom = top + half;
                double twiddledReal = (real[bottom] * cosine) - (imaginary[bottom] * sine);
                double twiddledImaginary = (real[bottom] * sine) + (imaginary[bottom] * cosine);
                real[bottom] = real[top] - twiddledReal;
                imaginary[bottom] = imaginary[top] - twiddledImaginary;
                real[top] += twiddledReal;
                imaginary[top] += twiddledImaginary;
            }
        }
    }
}
