namespace Codex.Domain.Music;

/// <summary>The fast Fourier transform, in place, for a length that is a power of two.</summary>
internal static class Fourier
{
    public static void Forward(double[] real, double[] imaginary)
    {
        var length = real.Length;
        for (int i = 1, j = 0; i < length; i++)
        {
            var bit = length >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }
            j ^= bit;
            if (i < j)
            {
                (real[i], real[j]) = (real[j], real[i]);
                (imaginary[i], imaginary[j]) = (imaginary[j], imaginary[i]);
            }
        }

        for (var size = 2; size <= length; size <<= 1)
        {
            var angle = -2 * Math.PI / size;
            var (stepReal, stepImaginary) = (Math.Cos(angle), Math.Sin(angle));
            for (var start = 0; start < length; start += size)
            {
                var (turnReal, turnImaginary) = (1.0, 0.0);
                for (var i = start; i < start + (size / 2); i++)
                {
                    var other = i + (size / 2);
                    var partReal = (real[other] * turnReal) - (imaginary[other] * turnImaginary);
                    var partImaginary = (real[other] * turnImaginary) + (imaginary[other] * turnReal);
                    real[other] = real[i] - partReal;
                    imaginary[other] = imaginary[i] - partImaginary;
                    real[i] += partReal;
                    imaginary[i] += partImaginary;
                    (turnReal, turnImaginary) = (
                        (turnReal * stepReal) - (turnImaginary * stepImaginary),
                        (turnReal * stepImaginary) + (turnImaginary * stepReal));
                }
            }
        }
    }
}
