using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Library.Models;
using Library.Terrain;

namespace CityFoundation.Rendering;

/// <summary>Seeded pigment, material transitions and directional light baked once into each tile.</summary>
public static class PainterlyTerrain
{
    private const int Step = 16;
    private readonly record struct Pigment(double R, double G, double B, double Water, double Light);
    public static WriteableBitmap CreateTile(World world, WorldTile tile, CancellationToken token,
        Func<Color, ChunkCell, int, int, Color>? overlay = null, int padding = 0, WaterTopology? water = null)
    {
        if (world.WaterBodies.Count > 0) water ??= new WaterTopology(world, token);
        if (padding is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(padding));
        const int size = WorldTile.ChunkCount * WorldChunk.Size;
        int rasterSize = size + padding * 2;
        int ox = tile.X * size, oy = tile.Y * size, side = size / Step + 3;
        var field = new Pigment[side, side];
        for (int x = 0; x < side; x++)
            for (int y = 0; y < side; y++) field[x, y] = SamplePigment(world, ox + (x - 1) * Step, oy + (y - 1) * Step);
        var pixels = new byte[rasterSize * rasterSize * 3];
        for (int y = 0; y < rasterSize; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < rasterSize; x++)
            {
                int localX = x - padding, localY = y - padding;
                int gx = ox + localX, gy = oy + localY, nx = (localX + Step) / Step, ny = (localY + Step) / Step;
                var cell = (uint)localX < size && (uint)localY < size
                    ? tile.Chunks[localX / 64, localY / 64].Cells[localX % 64, localY % 64] : At(world, gx, gy);
                double tx = Smooth((double)((localX + Step) % Step) / Step), ty = Smooth((double)((localY + Step) % Step) / Step);
                var a = field[nx, ny]; var b = field[nx + 1, ny]; var c = field[nx, ny + 1]; var d = field[nx + 1, ny + 1];
                double Blend(double p, double q, double r, double s) => (p + (q - p) * tx) * (1 - ty) + (r + (s - r) * tx) * ty;
                double strokes = (Noise(gx / 23.0, gy / 8.0, world.Seed) - .5) * 15 +
                    (Noise((gx + gy * .32) / 5, gy / 2.8, world.Seed ^ 81) - .5) * 7;
                double light = Blend(a.Light, b.Light, c.Light, d.Light);
                double red = Blend(a.R, b.R, c.R, d.R), green = Blend(a.G, b.G, c.G, d.G), blue = Blend(a.B, b.B, c.B, d.B);
                if (cell.Terrain == TerrainType.Water)
                {
                    int land = 0;
                    foreach (var offset in ShoreOffsets)
                        if (world.GetCell(gx + offset.X, gy + offset.Y) is { Terrain: not TerrainType.Water }) land++;
                    double shore = land / 4.0, depth = Math.Clamp((water == null ? Math.Abs(cell.Height) : water.Level(gx, gy) - cell.Height) / 16, 0, 1);
                    red = 96 - depth * 42 + shore * 56;
                    green = 163 - depth * 43 + shore * 29;
                    blue = 169 - depth * 28 + shore * 15;
                    strokes *= .55; light = 1;
                    // Sparse pale horizontal strokes, baked into water rather than animated per pixel.
                    if (Noise(gx / 32.0, gy / 3.0, world.Seed ^ 411) > .73) strokes += 7;
                }
                else
                {
                    double bank = Math.Clamp(Blend(a.Water, b.Water, c.Water, d.Water) * 1.6, 0, .65);
                    red += (202 - red) * bank; green += (188 - green) * bank; blue += (143 - blue) * bank;
                }
                Color color = Color.FromRgb(Channel(red * light + strokes), Channel(green * light + strokes), Channel(blue * light + strokes * .7));
                if (overlay != null) color = overlay(color, cell, gx, gy);
                int at = (y * rasterSize + x) * 3; pixels[at] = color.B; pixels[at + 1] = color.G; pixels[at + 2] = color.R;
            }
        }
        var bitmap = new WriteableBitmap(rasterSize, rasterSize, 96, 96, PixelFormats.Bgr24, null);
        bitmap.WritePixels(new Int32Rect(0, 0, rasterSize, rasterSize), pixels, rasterSize * 3, 0); bitmap.Freeze(); return bitmap;
    }
    private static readonly (int X, int Y)[] ShoreOffsets = [(-4, 0), (4, 0), (0, -4), (0, 4)];
    private static Pigment SamplePigment(World world, int x, int y)
    {
        double red = 0, green = 0, blue = 0, weight = 0, water = 0, landHeight = 0;
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                var cell = At(world, x + dx * 10, y + dy * 10);
                if (cell.Terrain == TerrainType.Water) { water++; continue; }
                landHeight += cell.Height;
                var rgb = cell.Terrain switch
                {
                    TerrainType.Forest => (R: 119.0, G: 151.0, B: 111.0),
                    TerrainType.Hills => (R: 158.0, G: 162.0, B: 123.0),
                    TerrainType.Mountains => (R: 157.0, G: 157.0, B: 143.0),
                    _ => (R: 169.0, G: 181.0, B: 129.0)
                };
                double rock = Math.Clamp((cell.Slope - 16) / 35, 0, .65);
                red += rgb.R + (159 - rgb.R) * rock; green += rgb.G + (153 - rgb.G) * rock;
                blue += rgb.B + (134 - rgb.B) * rock; weight++;
            }
        if (weight == 0) { red = 169; green = 181; blue = 129; weight = 1; }
        double referenceHeight = landHeight / weight;
        double Height(int px, int py) { var cell = At(world, px, py); return cell.Terrain == TerrainType.Water ? referenceHeight : cell.Height; }
        double sx = (Height(x + Step, y) - Height(x - Step, y)) / (Step * 2 * world.CellSizeMeters);
        double sy = (Height(x, y + Step) - Height(x, y - Step)) / (Step * 2 * world.CellSizeMeters);
        double sunlight = (-sx * .55 - sy * .35 + .8) / Math.Sqrt(1 + sx * sx + sy * sy);
        double light = .83 + sunlight * .22;
        double wash = (Noise(x / 130.0, y / 130.0, world.Seed ^ 933) - .5) * 17;
        return new(red / weight + wash, green / weight + wash * .65, blue / weight + wash * .35, water / 9, light);
    }
    private static ChunkCell At(World world, int x, int y) => world.GetCell(Math.Clamp(x, 0, world.TotalCellWidth - 1), Math.Clamp(y, 0, world.TotalCellHeight - 1)) ?? default;
    private static byte Channel(double value) => (byte)Math.Clamp(value, 0, 255);
    private static double Smooth(double t) => t * t * (3 - 2 * t);
    internal static double Noise(double x, double y, int seed)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
        double tx = Smooth(x - ix), ty = Smooth(y - iy);
        double a = Hash(ix, iy, seed), b = Hash(ix + 1, iy, seed), c = Hash(ix, iy + 1, seed), d = Hash(ix + 1, iy + 1, seed);
        return (a + (b - a) * tx) * (1 - ty) + (c + (d - c) * tx) * ty;
    }
    internal static double Hash(int x, int y, int seed)
    {
        uint n = unchecked((uint)(x * 374761393 + y * 668265263 + seed));
        n = (n ^ n >> 13) * 1274126177; n ^= n >> 16; return n / (double)uint.MaxValue;
    }
}
