using System;
using System.Threading.Tasks;
using Library.Models;

namespace Library.Generation;

public class WorldGenerator
{
    public World Generate(
        int seed,
        int width = 5,
        int height = 5)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentException(
                "Размер мира должен быть положительным.");

        World world = new(seed, width, height);

        BiomeGenerator biomeGenerator = new();

        int worldWidth = world.TotalCellWidth;
        int worldHeight = world.TotalCellHeight;

        double cellSizeMeters = world.TileSizeKm * 1000.0 /
            (WorldTile.ChunkCount * WorldChunk.Size);

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                world.Tiles[x, y] = new WorldTile(x, y);
            }
        }

        var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = 4 };
        var surface = new TerrainSurface(seed, worldWidth, worldHeight, cellSizeMeters);

        int chunksWide = width * WorldTile.ChunkCount;
        int chunksHigh = height * WorldTile.ChunkCount;
        int totalChunks = chunksWide * chunksHigh;

        Parallel.For(0, totalChunks, parallelOptions, index =>
        {
            int globalChunkX = index / chunksHigh;
            int globalChunkY = index % chunksHigh;

            int tileX = globalChunkX / WorldTile.ChunkCount;
            int tileY = globalChunkY / WorldTile.ChunkCount;

            int localChunkX = globalChunkX % WorldTile.ChunkCount;
            int localChunkY = globalChunkY % WorldTile.ChunkCount;

            WorldChunk chunk = new(globalChunkX, globalChunkY);

            int startX = globalChunkX * WorldChunk.Size;
            int startY = globalChunkY * WorldChunk.Size;

            for (int x = 0; x < WorldChunk.Size; x++)
            {
                for (int y = 0; y < WorldChunk.Size; y++)
                {
                    chunk.Cells[x, y] = GenerateCell(surface.Sample(startX + x, startY + y), biomeGenerator);
                }
            }

            world.Tiles[tileX, tileY]
                .Chunks[localChunkX, localChunkY] = chunk;
        });

        ShorelineGenerator.Apply(world, surface);
        new ResourceGenerator(seed).Generate(world);

        new HighwayGenerator().Generate(world, seed);

        return world;
    }

    private static ChunkCell GenerateCell(
        TerrainSurfaceSample surface,
        BiomeGenerator biomeGenerator)
    {
        TerrainNoiseSample sample = surface.Noise;

        bool isLake =
            sample.Elevation < 0.62 &&
            sample.Lake > 0.58;
        if (isLake)
        {
            float depth = (float)(
                3 + (sample.Lake - 0.58) * 35);

            return new ChunkCell(
                -depth,
                TerrainType.Water);
        }

        TerrainType terrain = biomeGenerator.Generate(
            sample.Elevation,
            sample.Moisture,
            false);

        var cell = new ChunkCell(surface.HeightMeters, terrain, surface.SlopeDegrees);
        cell.IsBuildable = terrain != TerrainType.Water && terrain != TerrainType.Mountains && cell.Slope <= 8;
        return cell;
    }
}
