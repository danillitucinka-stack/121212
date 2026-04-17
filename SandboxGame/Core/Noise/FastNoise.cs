using System;
using System.Runtime.CompilerServices;

namespace SandboxGame.Core.Noise;

/// <summary>
/// High-performance Perlin/Simplex noise implementation for terrain generation.
/// Based on Stefan Gustavson's implementation with optimizations for C#.
/// </summary>
public class FastNoise
{
    private readonly int[] _perm;
    private readonly int[] _permMod12;
    private readonly int _seed;

    // Gradient vectors for 2D noise
    private static readonly double[][] Grad3 = new double[][]
    {
        new[] { 1.0, 1.0, 0.0 }, new[] { -1.0, 1.0, 0.0 }, new[] { 1.0, -1.0, 0.0 }, new[] { -1.0, -1.0, 0.0 },
        new[] { 1.0, 0.0, 1.0 }, new[] { -1.0, 0.0, 1.0 }, new[] { 1.0, 0.0, -1.0 }, new[] { -1.0, 0.0, -1.0 },
        new[] { 0.0, 1.0, 1.0 }, new[] { 0.0, -1.0, 1.0 }, new[] { 0.0, 1.0, -1.0 }, new[] { 0.0, -1.0, -1.0 }
    };

    // Simplex lookup table
    private static readonly byte[][] _simplex = new byte[][]
    {
        new byte[] { 0, 1, 2, 3 }, new byte[] { 0, 1, 3, 2 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 2, 3, 1 },
        new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 1, 2, 3, 0 },
        new byte[] { 0, 2, 1, 3 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 3, 1, 2 }, new byte[] { 0, 3, 2, 1 },
        new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 1, 3, 2, 0 },
        new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 },
        new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 },
        new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 },
        new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 2, 3, 0, 1 }
    };

    private const double F2 = 0.36602540378443865;  // Skewing factor for 2D: 0.5 * (sqrt(3) - 1)
    private const double G2 = 0.21132486540518713;  // Unskewing factor for 2D: (3 - sqrt(3)) / 6

    public FastNoise(int seed = 12345)
    {
        _seed = seed;
        _perm = new int[512];
        _permMod12 = new int[512];
        InitializePermutationTable(seed);
    }

    private void InitializePermutationTable(int seed)
    {
        var p = new int[256];
        for (int i = 0; i < 256; i++)
            p[i] = i;

        // Fisher-Yates shuffle with seed
        unchecked
        {
            uint n = (uint)seed;
            for (int i = 255; i > 0; i--)
            {
                n = n * 1664525u + 1013904223u;
                int r = (int)(n % (i + 1));
                (p[i], p[r]) = (p[r], p[i]);
            }
        }

        for (int i = 0; i < 512; i++)
        {
            _perm[i] = p[i & 255];
            _permMod12[i] = _perm[i] % 12;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double Dot(double[] g, double x, double y)
    {
        return g[0] * x + g[1] * y;
    }

    /// <summary>
    /// 2D Simplex noise returning values in [-1, 1]
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double Noise2D(double xin, double yin)
    {
        double n0, n1, n2;

        // Skew input space to determine simplex cell
        double s = (xin + yin) * F2;
        int i = FastFloor(xin + s);
        int j = FastFloor(yin + s);

        double t = (i + j) * G2;
        double x0 = xin - (i - t);
        double y0 = yin - (j - t);

        // Determine which simplex we're in
        int i1, j1;
        if (x0 > y0)
        {
            i1 = 1; j1 = 0;
        }
        else
        {
            i1 = 0; j1 = 1;
        }

        double x1 = x0 - i1 + G2;
        double y1 = y0 - j1 + G2;
        double x2 = x0 - 1.0 + 2.0 * G2;
        double y2 = y0 - 1.0 + 2.0 * G2;

        int ii = i & 255;
        int jj = j & 255;

        // Calculate contribution from three corners
        double t0 = 0.5 - x0 * x0 - y0 * y0;
        if (t0 < 0)
            n0 = 0.0;
        else
        {
            t0 *= t0;
            n0 = t0 * t0 * Dot(Grad3[_permMod12[ii + _perm[jj]]], x0, y0);
        }

        double t1 = 0.5 - x1 * x1 - y1 * y1;
        if (t1 < 0)
            n1 = 0.0;
        else
        {
            t1 *= t1;
            n1 = t1 * t1 * Dot(Grad3[_permMod12[ii + i1 + _perm[jj + j1]]], x1, y1);
        }

        double t2 = 0.5 - x2 * x2 - y2 * y2;
        if (t2 < 0)
            n2 = 0.0;
        else
        {
            t2 *= t2;
            n2 = t2 * t2 * Dot(Grad3[_permMod12[ii + 1 + _perm[jj + 1]]], x2, y2);
        }

        // Scale to [-1, 1]
        return 70.0 * (n0 + n1 + n2);
    }

    /// <summary>
    /// Fractal Brownian Motion - layers multiple octaves of noise
    /// </summary>
    public double FBM(double x, double y, int octaves = 6, double frequency = 1.0, double lacunarity = 2.0, double persistence = 0.5)
    {
        double amplitude = 1.0;
        double result = 0.0;
        double maxAmplitude = 0.0;

        for (int i = 0; i < octaves; i++)
        {
            result += Noise2D(x * frequency, y * frequency) * amplitude;
            maxAmplitude += amplitude;
            amplitude *= persistence;
            frequency *= lacunarity;
        }

        return result / maxAmplitude;
    }

    /// <summary>
    /// Ridged noise - creates mountain-like ridges
    /// </summary>
    public double Ridged(double x, double y, int octaves = 6, double frequency = 1.0)
    {
        double result = 0.0;
        double signal = 0.0;
        double amplitude = 1.0;
        double maxAmplitude = 0.0;

        for (int i = 0; i < octaves; i++)
        {
            signal = Noise2D(x * frequency, y * frequency);
            signal = 1.0 - Math.Abs(signal); // Ridge
            signal *= signal; // Sharpen ridges
            result += signal * amplitude;
            maxAmplitude += amplitude;
            amplitude *= 0.5;
            frequency *= 2.0;
        }

        return result / maxAmplitude;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FastFloor(double x)
    {
        int i = (int)x;
        return x < i ? i - 1 : i;
    }

    /// <summary>
    /// Generate a 2D noise array for terrain height
    /// </summary>
    public double[,] GenerateHeightMap(int width, int height, double scale = 0.01, int octaves = 6, double persistence = 0.5, double lacunarity = 2.0, double seed = 0.0)
    {
        var result = new double[width, height];
        double max = double.MinValue;
        double min = double.MaxValue;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                double nx = x * scale + seed;
                double ny = y * scale;
                double value = FBM(nx, ny, octaves, 1.0, lacunarity, persistence);
                result[x, y] = value;

                if (value > max) max = value;
                if (value < min) min = value;
            }
        }

        // Normalize to [0, 1]
        double range = max - min;
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                result[x, y] = (result[x, y] - min) / range;
            }
        }

        return result;
    }

    /// <summary>
    /// Generate a moisture/humidity map for biome determination
    /// </summary>
    public double[,] GenerateMoistureMap(int width, int height, double scale = 0.005, int octaves = 4)
    {
        return GenerateHeightMap(width, height, scale, octaves, 0.5, 2.0, _seed + 1000);
    }
}