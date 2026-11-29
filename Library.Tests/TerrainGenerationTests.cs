using System.Runtime.InteropServices;
using Library.Construction;
using Library.Generation;
using Library.Models;
using Xunit;

namespace Library.Tests;

public class TerrainGenerationTests
{
    [Theory]
    [InlineData(12345)]
    [InlineData(1934794542)]
    [InlineData(1681670486)]
    public void HeightVariesWithinConstructionCellsAndGradientMatchesUnroundedSurface(int seed)
    {
        var surface = new TerrainSurface(seed, 128, 128, 2);
        bool fractionalGradientFound = false;
        for (int x = 10; x < 120; x += 5)
            for (int y = 10; y < 120; y += 5)
            {
                var a = surface.Sample(x, y); var b = surface.Sample(x + 1, y);
                var c = surface.Sample(x + 2, y); var up = surface.Sample(x, y + 1);
                double dx = (b.HeightMeters - a.HeightMeters) / 2;
                double dy = (up.HeightMeters - a.HeightMeters) / 2;
                double expectedSlope = Math.Atan(Math.Sqrt(dx * dx + dy * dy)) * 180 / Math.PI;
                Assert.InRange(Math.Abs(expectedSlope - a.SlopeDegrees), 0, .003);
                Assert.InRange(Math.Abs((b.HeightMeters - a.HeightMeters) - (c.HeightMeters - b.HeightMeters)), 0, .0001);
                if (a.SlopeDegrees is > 1 and < 8 && Math.Round(a.HeightMeters) == Math.Round(b.HeightMeters) &&
                    a.HeightMeters != b.HeightMeters) fractionalGradientFound = true;
            }
        Assert.True(fractionalGradientFound, "Rounded metre heights must not erase a gentle fractional gradient.");
    }

    [Fact]
    public void SurfaceIsDeterministicAndIndependentOfWorldEdges()
    {
        var small = new TerrainSurface(42, 1024, 1024, 2000.0 / 1024);
        var large = new TerrainSurface(42, 1030, 1030, 2000.0 / 1024);
        foreach (int x in new[] { 0, 4, 5, 63, 64, 1020, 1023 })
            foreach (int y in new[] { 0, 4, 5, 63, 64, 1020, 1023 })
                Assert.Equal(small.Sample(x, y), large.Sample(x, y));
        Assert.InRange(large.Sample(1024, 1024).SlopeDegrees, 0, 90);
        Assert.Throws<ArgumentOutOfRangeException>(() => small.Sample(1024, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainSurface(42, 0, 10, 2));
    }

    [Fact]
    public void NoiseCoordinatesAreContinuousInsteadOfFivePixelPlateaus()
    {
        var noise = new TerrainGenerator(42);
        Assert.NotEqual(noise.Sample(100, 100), noise.Sample(101, 100));
        Assert.NotEqual(noise.Sample(100, 100), noise.Sample(100.5, 100));
    }

    [Fact]
    public void LowlandsStayGentleWhileHillsAndMountainsRetainElevation()
    {
        var generator = new TerrainGenerator(42);
        Assert.Equal(0, generator.GetHeightMeters(.25));
        Assert.Equal(250, generator.GetHeightMeters(.63));
        Assert.Equal(900, generator.GetHeightMeters(.72));
        Assert.Equal(3000, generator.GetHeightMeters(1));
        float previous = generator.GetHeightMeters(0);
        for (int i = 1; i <= 1000; i++)
        { float current = generator.GetHeightMeters(i / 1000.0); Assert.True(current >= previous); previous = current; }
    }

    [Theory]
    [InlineData(12345)]
    [InlineData(1934794542)]
    [InlineData(1681670486)]
    public void GeneratedLowlandsHaveLargeBuildableAreasWithoutExpandingStoredCells(int seed)
    {
        var world = new WorldGenerator().Generate(seed, 1, 1);
        Assert.Equal(7, Marshal.SizeOf<ChunkCell>());
        var construction = new RoadConstructionService(world);
        int total = 0, buildable = 0, gentle = 0;
        for (int x = 0; x < world.TotalCellWidth / 5; x++)
            for (int y = 0; y < world.TotalCellHeight / 5; y++)
            { total++; if (construction.IsBuildable(new(x, y))) buildable++; }
        foreach (var tile in world.Tiles)
            foreach (var chunk in tile.Chunks)
                foreach (var cell in chunk.Cells)
                {
                    Assert.Equal(cell.Terrain is not (TerrainType.Water or TerrainType.Mountains) && cell.Slope <= 8, cell.IsBuildable);
                    if (cell.Slope is >= 1 and <= 8) gentle++;
                }
        Assert.True((double)buildable / total > .6, $"Only {100.0 * buildable / total:F1}% of construction cells are buildable.");
        Assert.True(gentle > 100_000, "Generated slopes must contain gentle gradients instead of only 0 or 14+ degrees.");
        Assert.NotEmpty(world.Roads);
        Assert.All(world.Roads, road => Assert.True(construction.IsBuildable(road.Cell)));
    }
    [Fact]
    public void HeightAndTangentAreContinuousAcrossSeaAndBiomeElevationBoundaries()
    {
        var generator = new TerrainGenerator(42); const double epsilon = .0001;
        foreach (double boundary in new[] { .25, .63, .72 })
        {
            double h = generator.GetHeightMeters(boundary);
            double left = (h - generator.GetHeightMeters(boundary - epsilon)) / epsilon;
            double right = (generator.GetHeightMeters(boundary + epsilon) - h) / epsilon;
            Assert.InRange(Math.Abs(left - right) / Math.Max(1, Math.Abs(left)), 0, .04);
        }
        Assert.InRange(generator.GetHeightMeters(.25 - epsilon), -.03, 0);
        Assert.InRange(generator.GetHeightMeters(.25 + epsilon), 0, .03);
    }
}
