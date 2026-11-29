namespace Library.Models;

/// <summary>Horizontal surface datum; cell heights in worlds with these records are absolute bed elevations.</summary>
public sealed record WaterBody(int SeedX, int SeedY, float SurfaceHeight);
