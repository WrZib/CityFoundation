    namespace Library.Models;

    public class World
    {
        public int Seed { get; set; }

        public int Width { get; set; } = 5;

        public int Height { get; set; } = 5;

        public double TileSizeKm => WorldTile.SizeKm;

        public double CellSizeMeters =>
            TileSizeKm * 1000.0 / (WorldTile.ChunkCount * WorldChunk.Size);

        public WorldTile[,] Tiles { get; set; }

        public List<ResourceDeposit> ResourceDeposits { get; set; } = new();
        public List<WaterBody> WaterBodies { get; set; } = new();
        public List<Park> Parks { get; set; } = new();
        public List<PlacedTree> PlacedTrees { get; set; } = new();

        public List<BicyclePath> BicyclePaths { get; set; } = new();

        public List<Greenery> GreeneryAreas { get; set; } = new();

        public List<Pond> Ponds { get; set; } = new();

        public List<Road> Roads { get; set; } = new();

        public RoadNetwork RoadNetwork { get; } = new();

        public Library.Simulation.GameClock Clock { get; set; } = new();

        public Library.Integration.ActivitySiteRegistry ActivitySites { get; } = new();
        public Library.Population.CityState City { get; set; } = new();
        public Library.Pedestrian.PedestrianNetwork PedestrianNetwork { get; set; } = new();
        public Library.Mining.ResourceExtractionSystem? ExtractionSystem { get; set; }

        public int ChunksPerTile => WorldTile.ChunkCount;

        public int CellsPerChunk => WorldChunk.Size;

        public int TotalCellWidth => Width * ChunksPerTile * CellsPerChunk;

        public int TotalCellHeight => Height * ChunksPerTile * CellsPerChunk;

        public World()
        {
            Tiles = new WorldTile[Width, Height];
        }

        public World(int seed, int width = 5, int height = 5)
        {
            Seed = seed;
            Width = width;
            Height = height;

            Tiles = new WorldTile[width, height];
        }

        public ChunkCell? GetCell(int x, int y)
        {
            if (x < 0 || y < 0 ||
                x >= TotalCellWidth || y >= TotalCellHeight)
                return null;

            int tileX = x / (ChunksPerTile * CellsPerChunk);
            int tileY = y / (ChunksPerTile * CellsPerChunk);

            int localTileX = x % (ChunksPerTile * CellsPerChunk);
            int localTileY = y % (ChunksPerTile * CellsPerChunk);

            int chunkX = localTileX / CellsPerChunk;
            int chunkY = localTileY / CellsPerChunk;

            int cellX = localTileX % CellsPerChunk;
            int cellY = localTileY % CellsPerChunk;

            var chunk = Tiles[tileX, tileY]?.Chunks[chunkX, chunkY];
            return chunk?.Cells[cellX, cellY];
        }

        public void RebuildRoadNetwork() => RoadNetwork.Rebuild(Roads);
    }
