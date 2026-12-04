using System;
using System.Numerics;

namespace SymphonyLight.App
{
    /// <summary>Minimal in-place radix-2 Cooley–Tukey FFT.</summary>
    internal static class Fft
    {
        public static void Forward(Complex[] buffer)
        {
            int n = buffer.Length;
            if (n <= 1) return;
            if ((n & (n - 1)) != 0)
                throw new ArgumentException("FFT length must be a power of two.", nameof(buffer));

            // Bit-reversal permutation.
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) (buffer[i], buffer[j]) = (buffer[j], buffer[i]);
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                double angle = -2 * Math.PI / len;
                var wLen = new Complex(Math.Cos(angle), Math.Sin(angle));
                int half = len >> 1;

                for (int i = 0; i < n; i += len)
                {
                    var w = Complex.One;
                    for (int j = 0; j < half; j++)
                    {
                        var u = buffer[i + j];
                        var v = buffer[i + j + half] * w;
                        buffer[i + j] = u + v;
                        buffer[i + j + half] = u - v;
                        w *= wLen;
                    }
                }
            }
        }
    }
}
