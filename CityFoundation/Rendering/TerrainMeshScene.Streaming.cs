using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Media3D;

namespace CityFoundation.Rendering;

public sealed partial class TerrainMeshScene
{
    private readonly record struct PatchKey(int X, int Y, int Level);
    private sealed record CacheEntry(Patch Patch) { public long Used { get; set; } }
    private readonly Dictionary<PatchKey, CacheEntry> cache = new();
    private Dictionary<(int X, int Y), Patch> overviewPatches = new();
    private Model3DGroup? overviewModel;
    private readonly Model3DGroup terrainRoot = new();
    private readonly Dictionary<(int X, int Y), Patch> attached = new();
    private HashSet<(int X, int Y)> activeCoordinates = new();
    private List<PatchKey> wanted = new();
    private long useClock, workerGeneration;
    private bool workerRunning, overviewActive, treesVisible;
    private int currentLevel = -1;
    private long skylineRevision = -1;
    private readonly Dictionary<(int X, int Y), double> skylineHeights = new();
    public const long DefaultTerrainCacheBudget = 96L * 1024 * 1024;
    public long TerrainCacheBudgetBytes { get; set; } = DefaultTerrainCacheBudget;
    public long CachedTerrainBytes => cache.Values.Sum(e => e.Patch.EstimatedBytes);
    public int CachedPatchCount => cache.Count;
    public int TerrainPatchBuildCount { get; private set; }
    public int TerrainCacheHits { get; private set; }
    public int OverviewTriangles { get; private set; }
    public int PendingVisiblePatchCount => currentLevel < 0 ? 0 : activeCoordinates.Count(p => !cache.ContainsKey(new(p.X, p.Y, currentLevel)));

    private void RefreshTerrainSelection()
    {
        if (skylineRevision != world.City.Revision)
        {
            skylineHeights.Clear();
            foreach (var building in world.City.Buildings)
            {
                var coordinate = (building.Cell.X * 5 / 128, building.Cell.Y * 5 / 128);
                double rise = Math.Max(1, .4 + (building.Housing?.Floors ?? 1) * .3);
                skylineHeights[coordinate] = Math.Max(skylineHeights.GetValueOrDefault(coordinate), rise);
            }
            skylineRevision = world.City.Revision;
        }
        int level = Zoom < 2 ? -1 : Zoom >= 8 ? 2 : 1;
        var active = new HashSet<(int X, int Y)>(); var next = new List<(PatchKey Key, double Priority)>();
        var display = new Rect(-80, -80, width + 160, height + 160);
        var preload = new Rect(-320, -320, width + 640, height + 640);
        foreach (var coordinate in overviewPatches.Keys)
        {
            var range = Field.Range(coordinate.X, coordinate.Y); var bounds = Rect.Empty;
            for (int corner = 0; corner < 8; corner++)
            {
                double px = ((corner & 1) == 0 ? coordinate.X * 128 : Math.Min(Field.Width, (coordinate.X + 1) * 128)) / 5.0;
                double py = ((corner & 2) == 0 ? coordinate.Y * 128 : Math.Min(Field.Height, (coordinate.Y + 1) * 128)) / 5.0;
                double top = range.Max / MetersPerUnit + skylineHeights.GetValueOrDefault(coordinate);
                bounds.Union(Project(new(px, (corner & 4) == 0 ? range.Min / MetersPerUnit : top, py)));
            }
            bool inDisplay = bounds.IntersectsWith(display);
            if (inDisplay) active.Add(coordinate);
            if (level >= 0 && bounds.IntersectsWith(preload))
            {
                double distance = Math.Pow(bounds.X + bounds.Width / 2 - width / 2, 2) + Math.Pow(bounds.Y + bounds.Height / 2 - height / 2, 2);
                next.Add((new(coordinate.X, coordinate.Y, level), distance + (inDisplay ? 0 : 1e12)));
            }
        }
        bool changed = currentLevel != level || (Zoom >= 3) != treesVisible || !activeCoordinates.SetEquals(active);
        treesVisible = Zoom >= 3;
        currentLevel = level; activeCoordinates = active; wanted = next.OrderBy(p => p.Priority).Select(p => p.Key).ToList();
        foreach (var key in wanted) if (cache.TryGetValue(key, out var entry)) entry.Used = ++useClock;
        if (changed) ApplyReadyPatches(true);
        TrimCache();
        if (!workerRunning && wanted.Any(key => !cache.ContainsKey(key))) pending = StreamPatchesAsync();
    }

    private void ApplyReadyPatches(bool forceDecorations = false)
    {
        if (disposed || overviewModel == null) return;
        bool geometryChanged = false;
        if (currentLevel < 0)
        {
            if (!overviewActive) { terrainRoot.Children.Clear(); attached.Clear(); terrainRoot.Children.Add(overviewModel); overviewActive = true; geometryChanged = true; }
            visible = activeCoordinates.Select(p => overviewPatches[p]).ToList();
            TerrainTriangles = OverviewTriangles;
        }
        else
        {
            if (overviewActive) { terrainRoot.Children.Clear(); overviewActive = false; geometryChanged = true; }
            foreach (var coordinate in attached.Keys.Where(p => !activeCoordinates.Contains(p)).ToArray())
            { terrainRoot.Children.Remove(attached[coordinate].Model); attached.Remove(coordinate); geometryChanged = true; }
            foreach (var coordinate in activeCoordinates)
            {
                Patch patch;
                if (cache.TryGetValue(new(coordinate.X, coordinate.Y, currentLevel), out var entry)) patch = entry.Patch;
                else if (attached.TryGetValue(coordinate, out var previous)) patch = previous;
                else patch = overviewPatches[coordinate];
                if (attached.TryGetValue(coordinate, out var existing) && ReferenceEquals(existing, patch)) continue;
                if (existing != null) terrainRoot.Children.Remove(existing.Model);
                attached[coordinate] = patch; terrainRoot.Children.Add(patch.Model); geometryChanged = true;
                if (!ReferenceEquals(patch, overviewPatches[coordinate])) TerrainCacheHits++;
            }
            visible = attached.Values.ToList(); TerrainTriangles = visible.Sum(p => p.Triangles);
        }
        if (!geometryChanged && !forceDecorations) return;
        visibleLookup = visible.ToDictionary(p => (p.Mesh.X, p.Mesh.Y));
        MaximumVisibleError = visible.Select(p => p.Mesh.MaximumError).Where(double.IsFinite).DefaultIfEmpty(double.NaN).Max();
        terrainVisual.Content = terrainRoot;
        if (geometryChanged || forceDecorations)
        {
            roadRevision = cityRevision = -1; RebuildRoads(); RebuildBuildings(); RebuildNature(); RebuildOverlay(); RefreshCity(selected, previewRoute);
        }
    }

    private async Task StreamPatchesAsync()
    {
        workerRunning = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime, shutdown.Token);
        var token = cancellation.Token; var watch = Stopwatch.StartNew(); long generation = ++workerGeneration;
        try
        {
            while (!token.IsCancellationRequested)
            {
                // Read the newest request on the dispatcher after every batch. Camera motion never discards completed work.
                var keys = await host.Dispatcher.InvokeAsync(() =>
                {
                    var next = wanted.Where(key => !cache.ContainsKey(key)).Take(6).ToArray();
                    if (next.Length == 0) workerRunning = false;
                    return next;
                });
                if (keys.Length == 0) break;
                var built = await Task.Run(() => keys.Select(key =>
                {
                    token.ThrowIfCancellationRequested(); return (Key: key, Patch: BuildPatch(key.X, key.Y, key.Level, token));
                }).ToArray(), token);
                await host.Dispatcher.InvokeAsync(() =>
                {
                    if (disposed) return;
                    foreach (var item in built) { cache[item.Key] = new(item.Patch) { Used = ++useClock }; TerrainPatchBuildCount++; }
                    ApplyReadyPatches(); TrimCache();
                });
            }
            await host.Dispatcher.InvokeAsync(() => lastFailure = null);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!disposed) await host.Dispatcher.InvokeAsync(() => { lastFailure = ex; Failed?.Invoke(ex); }); }
        finally
        {
            if (!host.Dispatcher.HasShutdownStarted)
                await host.Dispatcher.InvokeAsync(() => { if (generation == workerGeneration) { workerRunning = false; LastBuildMilliseconds = watch.Elapsed.TotalMilliseconds; } });
        }
    }

    private void TrimCache()
    {
        long size = CachedTerrainBytes;
        if (size <= Math.Max(0, TerrainCacheBudgetBytes)) return;
        var protectedKeys = wanted.ToHashSet(); var attachedPatches = new HashSet<Patch>(attached.Values, ReferenceEqualityComparer.Instance);
        foreach (var item in cache.OrderBy(p => p.Value.Used).ToArray())
        {
            if (size <= Math.Max(0, TerrainCacheBudgetBytes)) break;
            if (protectedKeys.Contains(item.Key) || attachedPatches.Contains(item.Value.Patch)) continue;
            size -= item.Value.Patch.EstimatedBytes; cache.Remove(item.Key);
        }
    }
}
