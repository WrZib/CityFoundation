using Library.Models;

namespace Library.Generation;

/// <summary>
/// Continuous bilinear surface over a sparse noise grid. The gradient is evaluated before
/// compact cells round heights to metres, so rounding never creates artificial cliffs.
/// This grid exists only during generation; simulation and saves keep seven-byte cells.
/// </summary>
public sealed class TerrainSurface
{
    public const int SampleSpacing = 5;
    private readonly Node[,] nodes;
    private readonly int width, height;
    private readonly double sampleDistanceMeters;
    private readonly record struct Node(float Elevation, float Moisture, float Lake, float Height);

    public TerrainSurface(int seed, int width, int height, double cellSizeMeters)
    {
        if (width <= 0 || height <= 0 || !double.IsFinite(cellSizeMeters) || cellSizeMeters <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Размеры поверхности и шаг должны быть положительными.");
        this.width = width; this.height = height;
        sampleDistanceMeters = cellSizeMeters * SampleSpacing;
        // Include a node beyond the final pixel for a complete patch at world edges.
        int columns = (width - 1) / SampleSpacing + 2;
        int rows = (height - 1) / SampleSpacing + 2;
        nodes = new Node[columns, rows];
        var noise = new TerrainGenerator(seed);
        Parallel.For(0, columns, new ParallelOptions { MaxDegreeOfParallelism = 4 }, x =>
        {
            for (int y = 0; y < rows; y++)
            {
                var sample = noise.Sample(x * SampleSpacing, y * SampleSpacing);
                nodes[x, y] = new((float)sample.Elevation, (float)sample.Moisture, (float)sample.Lake,
                    noise.GetHeightMeters(sample.Elevation));
            }
        });
    }

    public TerrainSurfaceSample Sample(int x, int y)
    {
        if ((uint)x >= (uint)width || (uint)y >= (uint)height) throw new ArgumentOutOfRangeException(nameof(x));
        int nx = x / SampleSpacing, ny = y / SampleSpacing;
        double tx = (double)(x % SampleSpacing) / SampleSpacing;
        double ty = (double)(y % SampleSpacing) / SampleSpacing;
        var a = nodes[nx, ny]; var b = nodes[nx + 1, ny];
        var c = nodes[nx, ny + 1]; var d = nodes[nx + 1, ny + 1];
        double dx = ((b.Height - a.Height) * (1 - ty) + (d.Height - c.Height) * ty) / sampleDistanceMeters;
        double dy = ((c.Height - a.Height) * (1 - tx) + (d.Height - b.Height) * tx) / sampleDistanceMeters;
        float slope = (float)(Math.Atan(Math.Sqrt(dx * dx + dy * dy)) * 180 / Math.PI);
        return new(new(Blend(a.Elevation, b.Elevation, c.Elevation, d.Elevation),
                Blend(a.Moisture, b.Moisture, c.Moisture, d.Moisture),
                Blend(a.Lake, b.Lake, c.Lake, d.Lake)),
            (float)Blend(a.Height, b.Height, c.Height, d.Height), slope);

        double Blend(float p, float q, float r, float s) =>
            (p * (1 - tx) + q * tx) * (1 - ty) + (r * (1 - tx) + s * tx) * ty;
    }
}

public readonly record struct TerrainSurfaceSample(TerrainNoiseSample Noise, float HeightMeters, float SlopeDegrees);
