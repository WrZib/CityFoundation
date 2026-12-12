using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Library.Incidents;
using Library.Models;
using Library.Simulation;
using Library.Population;

namespace Library.Persistence;

/// <summary>Versioned, compressed snapshots. Terrain is stored exactly, not regenerated from the seed.</summary>
public sealed class WorldSaveService
{
    private const int Magic = 0x43495459;
    private const int Version = 5;
    private const int CellBytes = 7;

    public void Save(World world, string path)
    {
        ValidateDimensions(world.Width, world.Height);
        ValidateRoads(world);
        ValidateDeposits(world);
        ValidateWater(world);
        CityStateValidator.Validate(world);
        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        string temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new GZipStream(file, CompressionLevel.Fastest))
            using (var writer = new BinaryWriter(zip, Encoding.UTF8))
            {
                writer.Write(Magic); writer.Write(Version);
                writer.Write(world.Seed); writer.Write(world.Width); writer.Write(world.Height);
                writer.Write(world.Clock.ElapsedTicks); writer.Write(world.Clock.PendingTicks);
                writer.Write(world.Clock.Speed); writer.Write(world.Clock.IsPaused);
                byte[] metadata = JsonSerializer.SerializeToUtf8Bytes(world.ResourceDeposits);
                if (metadata.Length > 4_000_000) throw new InvalidDataException("Слишком много месторождений.");
                writer.Write(metadata.Length); writer.Write(metadata);
                writer.Write(world.Roads.Count);
                foreach (var road in world.Roads)
                {
                    writer.Write(road.Cell.X); writer.Write(road.Cell.Y);
                    writer.Write((byte)road.Type); writer.Write((byte)road.Direction); writer.Write((byte)road.Axis);
                    writer.Write(road.OneWayFrom.HasValue);
                    if (road.OneWayFrom is { } from) { writer.Write(from.X); writer.Write(from.Y); }
                }
                byte[] city = JsonSerializer.SerializeToUtf8Bytes(world.City);
                if (city.Length > 16_000_000) throw new InvalidDataException("Слишком большой объём данных населения и транспорта.");
                writer.Write(city.Length); writer.Write(city);
                writer.Write(world.WaterBodies.Count);
                foreach (var water in world.WaterBodies) { writer.Write(water.SeedX); writer.Write(water.SeedY); writer.Write(water.SurfaceHeight); }
                var buffer = new byte[WorldChunk.Size * WorldChunk.Size * CellBytes];
                for (int tx = 0; tx < world.Width; tx++)
                    for (int ty = 0; ty < world.Height; ty++)
                        for (int cx = 0; cx < WorldTile.ChunkCount; cx++)
                            for (int cy = 0; cy < WorldTile.ChunkCount; cy++)
                            {
                                var chunk = world.Tiles[tx, ty]?.Chunks[cx, cy] ??
                                    throw new InvalidDataException("Мир содержит незаполненные участки.");
                                for (int x = 0; x < WorldChunk.Size; x++)
                                    for (int y = 0; y < WorldChunk.Size; y++)
                                    {
                                        int at = (x * WorldChunk.Size + y) * CellBytes;
                                        var cell = chunk.Cells[x, y];
                                        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(at), (short)cell.Height);
                                        buffer[at + 2] = (byte)cell.Terrain; buffer[at + 3] = (byte)cell.Slope;
                                        buffer[at + 4] = cell.IsBuildable ? (byte)1 : (byte)0;
                                        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(at + 5), cell.ResourceDepositId);
                                    }
                                writer.Write(buffer);
                            }

                // Сохранение объектов природы
                byte[] parksData = JsonSerializer.SerializeToUtf8Bytes(world.Parks);
                writer.Write(parksData.Length);
                writer.Write(parksData);

                byte[] treesData = JsonSerializer.SerializeToUtf8Bytes(world.PlacedTrees);
                writer.Write(treesData.Length);
                writer.Write(treesData);

                byte[] bicyclePathsData = JsonSerializer.SerializeToUtf8Bytes(world.BicyclePaths);
                writer.Write(bicyclePathsData.Length);
                writer.Write(bicyclePathsData);

                byte[] greeneryData = JsonSerializer.SerializeToUtf8Bytes(world.GreeneryAreas);
                writer.Write(greeneryData.Length);
                writer.Write(greeneryData);

                byte[] pondsData = JsonSerializer.SerializeToUtf8Bytes(world.Ponds);
                writer.Write(pondsData.Length);
                writer.Write(pondsData);
            }
            // Replace only after the entire new snapshot has been written successfully.

            File.Move(temporary, fullPath, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public World Load(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            // Both historical branches wrote version 3, but only terrain added a binary water section.
            // GZip's final ISIZE identifies the layout without keeping another entire terrain snapshot in memory.
            if (file.Length < 4) throw new InvalidDataException("Повреждённый файл сохранения.");
            file.Seek(-4, SeekOrigin.End); Span<byte> sizeBytes = stackalloc byte[4]; file.ReadExactly(sizeBytes);
            long uncompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(sizeBytes); file.Position = 0;
            using var zip = new GZipStream(file, CompressionMode.Decompress);
            using var counted = new CountingReadStream(zip);
            using var reader = new BinaryReader(counted, Encoding.UTF8);
            if (reader.ReadInt32() != Magic)
                throw new InvalidDataException("Неизвестный формат или версия сохранения.");
            int version = reader.ReadInt32();
            if (version is < 1 or > Version) throw new InvalidDataException("Неизвестный формат или версия сохранения.");
            int seed = reader.ReadInt32(), width = reader.ReadInt32(), height = reader.ReadInt32();
            ValidateDimensions(width, height);
            var world = new World(seed, width, height)
            {
                Clock = GameClock.Restore(reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt32(), reader.ReadBoolean())
            };
            int length = reader.ReadInt32();
            if (length < 0 || length > 4_000_000) throw new InvalidDataException("Некорректные данные ресурсов.");
            var metadata = new byte[length]; reader.BaseStream.ReadExactly(metadata);
            world.ResourceDeposits = JsonSerializer.Deserialize<List<ResourceDeposit>>(metadata) ??
                throw new InvalidDataException("Отсутствуют данные ресурсов.");
            ValidateDeposits(world);
            int roadCount = reader.ReadInt32();
            int maxRoads = world.TotalCellWidth / ConstructionGrid.CellSize * (world.TotalCellHeight / ConstructionGrid.CellSize);
            if (roadCount < 0 || roadCount > maxRoads) throw new InvalidDataException("Некорректное число дорог.");
            for (int i = 0; i < roadCount; i++)
            {
                var cell = new RoadCell(reader.ReadInt32(), reader.ReadInt32());
                var road = new Road(cell, (RoadType)reader.ReadByte(), (RoadDirection)reader.ReadByte(), (RoadAxis)reader.ReadByte());
                if (reader.ReadBoolean()) road.OneWayFrom = new(reader.ReadInt32(), reader.ReadInt32());
                world.Roads.Add(road);
            }
            ValidateRoads(world);
            if (version >= 2)
            {
                int cityLength = reader.ReadInt32();
                if (cityLength < 0 || cityLength > 16_000_000) throw new InvalidDataException("Некорректный размер данных города.");
                var cityBytes = new byte[cityLength]; reader.BaseStream.ReadExactly(cityBytes);
                world.City = JsonSerializer.Deserialize<CityState>(cityBytes) ?? throw new InvalidDataException("Отсутствуют данные города.");
                CityStateValidator.Validate(world);
            }
            else world.City.LastDemographyDate = world.Clock.Now.Date;
            long terrainBytes = (long)width * height * WorldTile.ChunkCount * WorldTile.ChunkCount * WorldChunk.Size * WorldChunk.Size * CellBytes;
            long waterSectionBytes = uncompressedSize - counted.Position - terrainBytes;

            if (version >= 5)
            {
                int count = reader.ReadInt32();

                if (count < 0 || count > 100000)
                    throw new InvalidDataException("Некорректное число водоёмов.");

                for (int i = 0; i < count; i++)
                    world.WaterBodies.Add(new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadSingle()));
            }
            else
            {
                bool hasWaterSection = version >= 4 || version == 3 && waterSectionBytes != 0;

                if (hasWaterSection)
                {
                    if (waterSectionBytes < 4 || (waterSectionBytes - 4) % 12 != 0)
                        throw new InvalidDataException("Повреждён раздел водоёмов.");

                    int count = reader.ReadInt32();

                    if (count < 0 || count > 100000 || count != (waterSectionBytes - 4) / 12)
                        throw new InvalidDataException("Некорректное число водоёмов.");

                    for (int i = 0; i < count; i++)
                        world.WaterBodies.Add(new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadSingle()));
                }
            }
            var buffer = new byte[WorldChunk.Size * WorldChunk.Size * CellBytes];
            for (int tx = 0; tx < width; tx++)
                for (int ty = 0; ty < height; ty++)
                {
                    var tile = new WorldTile(tx, ty); world.Tiles[tx, ty] = tile;
                    for (int cx = 0; cx < WorldTile.ChunkCount; cx++)
                        for (int cy = 0; cy < WorldTile.ChunkCount; cy++)
                        {
                            reader.BaseStream.ReadExactly(buffer);
                            var chunk = new WorldChunk(tx * WorldTile.ChunkCount + cx, ty * WorldTile.ChunkCount + cy);
                            tile.Chunks[cx, cy] = chunk;
                            for (int x = 0; x < WorldChunk.Size; x++)
                                for (int y = 0; y < WorldChunk.Size; y++)
                                {
                                    int at = (x * WorldChunk.Size + y) * CellBytes;
                                    if (buffer[at + 2] > (byte)TerrainType.Mountains || buffer[at + 3] > 90 || buffer[at + 4] > 1)
                                        throw new InvalidDataException("Повреждены данные рельефа.");
                                    chunk.Cells[x, y] = new ChunkCell(BinaryPrimitives.ReadInt16LittleEndian(buffer.AsSpan(at)),
                                        (TerrainType)buffer[at + 2], buffer[at + 3], buffer[at + 4] == 1)
                                    { ResourceDepositId = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(at + 5)) };
                                }
                        }
                }
            // Загрузка объектов природы (формат версии 5 и выше)
            if (version >= 5)
            {
                int parksLength = reader.ReadInt32();
                if (parksLength < 0 || parksLength > 16_000_000)
                    throw new InvalidDataException("Некорректные данные парков.");

                byte[] parksData = new byte[parksLength];
                reader.BaseStream.ReadExactly(parksData);
                world.Parks = JsonSerializer.Deserialize<List<Park>>(parksData)
                    ?? throw new InvalidDataException("Не удалось загрузить парки.");

                int treesLength = reader.ReadInt32();
                if (treesLength < 0 || treesLength > 16_000_000)
                    throw new InvalidDataException("Некорректные данные деревьев.");

                byte[] treesData = new byte[treesLength];
                reader.BaseStream.ReadExactly(treesData);
                world.PlacedTrees = JsonSerializer.Deserialize<List<PlacedTree>>(treesData)
                    ?? throw new InvalidDataException("Не удалось загрузить деревья.");

                int pathsLength = reader.ReadInt32();
                if (pathsLength < 0 || pathsLength > 16_000_000)
                    throw new InvalidDataException("Некорректные данные велодорожек.");

                byte[] pathsData = new byte[pathsLength];
                reader.BaseStream.ReadExactly(pathsData);
                world.BicyclePaths = JsonSerializer.Deserialize<List<BicyclePath>>(pathsData)
                    ?? throw new InvalidDataException("Не удалось загрузить велодорожки.");

                int greeneryLength = reader.ReadInt32();
                if (greeneryLength < 0 || greeneryLength > 16_000_000)
                    throw new InvalidDataException("Некорректные данные озеленения.");

                byte[] greeneryData = new byte[greeneryLength];
                reader.BaseStream.ReadExactly(greeneryData);
                world.GreeneryAreas = JsonSerializer.Deserialize<List<Greenery>>(greeneryData)
                    ?? throw new InvalidDataException("Не удалось загрузить озеленение.");

                int pondsLength = reader.ReadInt32();
                if (pondsLength < 0 || pondsLength > 16_000_000)
                    throw new InvalidDataException("Некорректные данные прудов.");

                byte[] pondsData = new byte[pondsLength];
                reader.BaseStream.ReadExactly(pondsData);
                world.Ponds = JsonSerializer.Deserialize<List<Pond>>(pondsData)
                    ?? throw new InvalidDataException("Не удалось загрузить пруды.");
            }

            if (reader.BaseStream.ReadByte() != -1)
                throw new InvalidDataException("Лишние данные в сохранении.");

            ValidateWater(world);
            world.RebuildRoadNetwork();
            IncidentCleanup.AfterLoad(world);
            return world;
        }
        catch (Exception ex) when (ex is EndOfStreamException or JsonException or ArgumentException or OverflowException)
        { throw new InvalidDataException("Сохранение повреждено или несовместимо с этой версией.", ex); }
    }

    private static void ValidateDimensions(int width, int height)
    {
        if (width < 1 || height < 1 || width > 16 || height > 16 || width * height > 64)
            throw new InvalidDataException("Недопустимый размер мира (не более 64 тайлов).");
    }

    private sealed class CountingReadStream(Stream source) : Stream
    {
        private long position;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => position; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer) { int count = source.Read(buffer); position += count; return count; }
        public override int ReadByte() { int value = source.ReadByte(); if (value >= 0) position++; return value; }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
    private static void ValidateWater(World world)
    {
        if (world.WaterBodies is null || world.WaterBodies.Count > 100000) throw new InvalidDataException("Некорректные данные водоёмов.");
        var seeds = new HashSet<(int X, int Y)>();
        foreach (var water in world.WaterBodies)
            if (water == null || !float.IsFinite(water.SurfaceHeight) || water.SurfaceHeight is < -32768 or > 32767 ||
                !seeds.Add((water.SeedX, water.SeedY)) || world.GetCell(water.SeedX, water.SeedY) is not { Terrain: TerrainType.Water })
                throw new InvalidDataException("Некорректный уровень или координаты водоёма.");
    }
    private static void ValidateRoads(World world)
    {
        var occupied = new HashSet<RoadCell>();
        foreach (var road in world.Roads)
        {
            if (!Enum.IsDefined(road.Type) || !Enum.IsDefined(road.Axis) || !Enum.IsDefined(road.Direction) ||
                road.Cell.X < 0 || road.Cell.Y < 0 || road.Cell.X >= world.TotalCellWidth / ConstructionGrid.CellSize ||
                road.Cell.Y >= world.TotalCellHeight / ConstructionGrid.CellSize || !occupied.Add(road.Cell))
                throw new InvalidDataException("Некорректная дорожная сеть.");
            if (road.Direction == RoadDirection.OneWay)
            {
                if (road.OneWayFrom is not { } from ||
                    Math.Abs((long)road.Cell.X - from.X) + Math.Abs((long)road.Cell.Y - from.Y) != 1 ||
                    road.Axis == RoadAxis.Cross || (road.Axis == RoadAxis.Horizontal ? from.Y != road.Cell.Y : from.X != road.Cell.X))
                    throw new InvalidDataException("Некорректное направление односторонней дороги.");
            }
        }
    }

    private static void ValidateDeposits(World world)
    {
        var ids = new HashSet<int>();
        foreach (var deposit in world.ResourceDeposits)
            if (deposit is null || deposit.Id <= 0 || deposit.Id > ushort.MaxValue || !ids.Add(deposit.Id) ||
                !Enum.IsDefined(deposit.Type) || deposit.CenterX < 0 || deposit.CenterX >= world.TotalCellWidth ||
                deposit.CenterY < 0 || deposit.CenterY >= world.TotalCellHeight || deposit.RadiusCells < 0 ||
                deposit.AreaCells < 0 || !double.IsFinite(deposit.TotalAmount) || !double.IsFinite(deposit.RemainingAmount) ||
                deposit.TotalAmount < 0 || deposit.RemainingAmount < 0 || deposit.RemainingAmount > deposit.TotalAmount)
                throw new InvalidDataException("Некорректные месторождения.");
    }
}
