using Library.Models;

namespace Library.Tests;

internal static class TestWorld
{
    // One real tile keeps persistence tests representative of the production chunk layout.
    public static World Create(bool buildable = true)
    {
        var world = new World(42, 1, 1);
        var tile = new WorldTile(0, 0); world.Tiles[0, 0] = tile;
        for (int cx = 0; cx < WorldTile.ChunkCount; cx++)
        for (int cy = 0; cy < WorldTile.ChunkCount; cy++)
        {
            var chunk = new WorldChunk(cx, cy); tile.Chunks[cx, cy] = chunk;
            if (!buildable) continue;
            for (int x = 0; x < WorldChunk.Size; x++)
            for (int y = 0; y < WorldChunk.Size; y++)
                chunk.Cells[x, y] = new(10, TerrainType.Plains, 0, true);
        }
        return world;
    }

    public static void SetCell(World world, int x, int y, ChunkCell cell) =>
        world.Tiles[0, 0].Chunks[x / WorldChunk.Size, y / WorldChunk.Size]
            .Cells[x % WorldChunk.Size, y % WorldChunk.Size] = cell;

    public static void SetConstructionCell(World world, int gx, int gy, bool buildable)
    {
        for (int x = 0; x < ConstructionGrid.CellSize; x++)
        for (int y = 0; y < ConstructionGrid.CellSize; y++)
            SetCell(world, gx * ConstructionGrid.CellSize + x, gy * ConstructionGrid.CellSize + y,
                new(0, buildable ? TerrainType.Plains : TerrainType.Water, 0, buildable));
    }
}
