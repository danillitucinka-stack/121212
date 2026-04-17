using Godot;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using SandboxGame.Core;
using SandboxGame.Core.Noise;

namespace SandboxGame.World;

/// <summary>
/// Manages the game world including chunk loading, generation, and tile access.
/// Uses a chunk-based system to efficiently handle large worlds.
/// </summary>
public class WorldManager
{
    // World dimensions in tiles
    public const int WORLD_WIDTH = 2000;
    public const int WORLD_HEIGHT = 1000;

    // Chunk dimensions
    public const int CHUNK_SIZE = 16;

    // Sea level (y coordinate where water starts)
    public const int SEA_LEVEL = WORLD_HEIGHT / 2;

    // The loaded chunks (key = chunk coordinate packed as long)
    private readonly ConcurrentDictionary<long, Chunk> _chunks = new();

    // Chunk loading queue
    private readonly ConcurrentQueue<(int x, int y)> _chunkLoadQueue = new();

    // Noise generators for terrain
    private readonly FastNoise _heightNoise;
    private readonly FastNoise _moistureNoise;
    private readonly FastNoise _caveNoise;
    private readonly FastNoise _detailNoise;

    // World seed
    private readonly int _seed;

    // Background worker for chunk generation
    private readonly CancellationTokenSource _cancellationToken = new();
    private readonly Task[] _workerTasks;

    // Currently loaded chunk keys for tracking
    private readonly HashSet<long> _loadedChunks = new();

    // Maximum chunks to keep loaded
    private const int MAX_LOADED_CHUNKS = 256;

    public WorldManager(int seed = 42)
    {
        _seed = seed;
        _heightNoise = new FastNoise(seed);
        _moistureNoise = new FastNoise(seed + 1000);
        _caveNoise = new FastNoise(seed + 2000);
        _detailNoise = new FastNoise(seed + 3000);

        // Start worker tasks for chunk generation (use 2 workers for dual-core efficiency)
        _workerTasks = new Task[2];
        for (int i = 0; i < _workerTasks.Length; i++)
        {
            _workerTasks[i] = Task.Run(() => ChunkGenerationWorker(_cancellationToken.Token));
        }
    }

    /// <summary>
    /// Pack chunk coordinates into a single long for dictionary key
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long PackChunkCoords(int chunkX, int chunkY)
    {
        return ((long)chunkX << 32) | (uint)chunkY;
    }

    /// <summary>
    /// Unpack chunk coordinates from a packed long
    /// </summary>
    public static (int x, int y) UnpackChunkCoords(long packed)
    {
        return ((int)(packed >> 32), (int)(uint)packed);
    }

    /// <summary>
    /// Get a chunk by its coordinates
    /// </summary>
    public Chunk? GetChunk(int chunkX, int chunkY)
    {
        long key = PackChunkCoords(chunkX, chunkY);
        _chunks.TryGetValue(key, out var chunk);
        return chunk;
    }

    /// <summary>
    /// Get a tile at world coordinates
    /// </summary>
    public Tile GetTile(int worldX, int worldY)
    {
        if (worldX < 0 || worldX >= WORLD_WIDTH || worldY < 0 || worldY >= WORLD_HEIGHT)
            return Tile.Air;

        var (chunkX, chunkY) = Chunk.WorldToChunk(worldX, worldY);
        var (localX, localY) = Chunk.WorldToLocal(worldX, worldY);

        if (_chunks.TryGetValue(PackChunkCoords(chunkX, chunkY), out var chunk))
        {
            return chunk.GetTile(localX, localY);
        }

        // Chunk not loaded - generate it on the fly (synchronous for immediate access)
        var newChunk = GenerateChunk(chunkX, chunkY);
        return newChunk.GetTile(localX, localY);
    }

    /// <summary>
    /// Set a tile at world coordinates
    /// </summary>
    public bool SetTile(int worldX, int worldY, Tile tile)
    {
        if (worldX < 0 || worldX >= WORLD_WIDTH || worldY < 0 || worldY >= WORLD_HEIGHT)
            return false;

        var (chunkX, chunkY) = Chunk.WorldToChunk(worldX, worldY);
        var (localX, localY) = Chunk.WorldToLocal(worldX, worldY);

        if (_chunks.TryGetValue(PackChunkCoords(chunkX, chunkY), out var chunk))
        {
            chunk.SetTile(localX, localY, tile);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Check if a tile is solid at world coordinates
    /// </summary>
    public bool IsTileSolid(int worldX, int worldY)
    {
        if (worldX < 0 || worldX >= WORLD_WIDTH || worldY < 0 || worldY >= WORLD_HEIGHT)
            return true; // Out of bounds is solid

        return TileDatabase.IsSolid(GetTile(worldX, worldY).Type);
    }

    /// <summary>
    /// Request chunks around a position to be loaded
    /// </summary>
    public void RequestChunksAround(int worldX, int worldY, int renderDistance)
    {
        var (centerChunkX, centerChunkY) = Chunk.WorldToChunk(worldX, worldY);

        for (int cx = centerChunkX - renderDistance; cx <= centerChunkX + renderDistance; cx++)
        {
            for (int cy = centerChunkY - renderDistance; cy <= centerChunkY + renderDistance; cy++)
            {
                // Check chunk is within world bounds
                if (cx * CHUNK_SIZE < 0 || cx * CHUNK_SIZE >= WORLD_WIDTH) continue;
                if (cy * CHUNK_SIZE < 0 || cy * CHUNK_SIZE >= WORLD_HEIGHT) continue;

                long key = PackChunkCoords(cx, cy);
                if (!_loadedChunks.Contains(key))
                {
                    _chunkLoadQueue.Enqueue((cx, cy));
                }
            }
        }

        // Unload far chunks
        UnloadFarChunks(centerChunkX, centerChunkY, renderDistance + 2);
    }

    /// <summary>
    /// Unload chunks that are too far from the center
    /// </summary>
    private void UnloadFarChunks(int centerX, int centerY, int maxDistance)
    {
        if (_loadedChunks.Count > MAX_LOADED_CHUNKS)
        {
            var toRemove = new List<long>();
            foreach (var key in _loadedChunks)
            {
                var (cx, cy) = UnpackChunkCoords(key);
                int dist = Math.Abs(cx - centerX) + Math.Abs(cy - centerY); // Manhattan distance
                if (dist > maxDistance)
                {
                    toRemove.Add(key);
                    if (_loadedChunks.Count - toRemove.Count <= MAX_LOADED_CHUNKS)
                        break;
                }
            }

            foreach (var key in toRemove)
            {
                _chunks.TryRemove(key, out _);
                _loadedChunks.Remove(key);
            }
        }
    }

    /// <summary>
    /// Background worker for chunk generation
    /// </summary>
    private void ChunkGenerationWorker(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            if (_chunkLoadQueue.TryDequeue(out var coords))
            {
                long key = PackChunkCoords(coords.x, coords.y);

                // Double-check if chunk is already loaded
                if (_loadedChunks.Contains(key))
                    continue;

                // Generate the chunk
                var chunk = GenerateChunk(coords.x, coords.y);
                chunk.World = this;

                // Generate mesh
                chunk.CachedMesh = chunk.GenerateMesh();
                chunk.MeshDirty = false;

                // Add to chunks dictionary
                _chunks[key] = chunk;
                _loadedChunks.Add(key);
            }
            else
            {
                Thread.Sleep(1); // Small sleep to prevent busy waiting
            }
        }
    }

    /// <summary>
    /// Generate a chunk's terrain using noise
    /// </summary>
    private Chunk GenerateChunk(int chunkX, int chunkY)
    {
        var chunk = new Chunk(chunkX, chunkY);

        int startX = chunkX * CHUNK_SIZE;
        int startY = chunkY * CHUNK_SIZE;

        for (int y = 0; y < CHUNK_SIZE; y++)
        {
            for (int x = 0; x < CHUNK_SIZE; x++)
            {
                int worldX = startX + x;
                int worldY = startY + y;

                if (worldX < 0 || worldX >= WORLD_WIDTH || worldY < 0 || worldY >= WORLD_HEIGHT)
                {
                    chunk.SetTile(x, y, Tile.Air);
                    continue;
                }

                TileType tileType = GenerateTileAt(worldX, worldY);
                chunk.SetTile(x, y, new Tile(tileType));
            }
        }

        return chunk;
    }

    /// <summary>
    /// Generate the tile type at a specific world position
    /// This is the core terrain generation logic
    /// </summary>
    private TileType GenerateTileAt(int worldX, int worldY)
    {
        // Normalize coordinates for noise sampling
        double nx = worldX / 200.0;
        double ny = worldY / 200.0;

        // Get height noise (determines terrain elevation)
        double heightNoise = _heightNoise.FBM(nx, ny, octaves: 6, persistence: 0.5);

        // Get moisture noise (determines biome type)
        double moistureNoise = _moistureNoise.FBM(nx * 0.5, ny * 0.5, octaves: 4, persistence: 0.5);

        // Get cave noise (for underground caves)
        double caveNoise = _caveNoise.Noise2D(nx * 2, ny * 2);

        // Get detail noise for variation
        double detailNoise = _detailNoise.Noise2D(nx * 4, ny * 4);

        // Calculate surface height at this X position
        // heightNoise is [0, 1], we map it to terrain height
        int surfaceHeight = (int)(SEA_LEVEL + (heightNoise - 0.5) * 200);

        // Determine biome based on moisture and height
        Biome biome = DetermineBiome(moistureNoise, heightNoise, worldY);

        // Bedrock at bottom
        if (worldY >= WORLD_HEIGHT - 5)
            return TileType.Bedrock;

        // Underground layer
        if (worldY > surfaceHeight + 10)
        {
            // Cave generation using 3D-like noise (2D noise with Y)
            double caveThreshold = 0.45 + detailNoise * 0.1;
            double caveValue = _caveNoise.FBM(worldX / 50.0, worldY / 50.0, octaves: 3);

            if (caveValue > caveThreshold)
                return TileType.Air; // Cave

            // Ore generation based on depth
            if (worldY > surfaceHeight + 50)
            {
                double oreNoise = _detailNoise.FBM(worldX / 20.0, worldY / 20.0, octaves: 2);
                if (oreNoise > 0.85) return TileType.Diamond;
                if (oreNoise > 0.80) return TileType.Gold;
                if (oreNoise > 0.70) return TileType.Iron;
                if (oreNoise > 0.60) return TileType.Coal;
            }

            return biome.UndergroundTile;
        }

        // Surface and near-surface
        if (worldY > surfaceHeight)
        {
            return biome.SubsurfaceTile;
        }

        if (worldY == surfaceHeight)
        {
            // Surface tile
            return biome.SurfaceTile;
        }

        // Above surface - check for trees
        if (worldY == surfaceHeight + 1 && biome == Biome.Forest)
        {
            double treeNoise = _detailNoise.FBM(worldX / 10.0, 0, octaves: 1);
            if (treeNoise > 0.6)
                return TileType.Wood; // Tree trunk base
        }

        // Air above ground
        return TileType.Air;
    }

    /// <summary>
    /// Determine biome based on moisture and height
    /// </summary>
    private Biome DetermineBiome(double moisture, double height, int worldY)
    {
        // Underground
        if (worldY > SEA_LEVEL + 20)
            return Biome.Underground;

        // Desert (low moisture)
        if (moisture < 0.3)
            return Biome.Desert;

        // Snow (high altitude)
        if (height > 0.7)
            return Biome.Snow;

        // Forest (default)
        return Biome.Forest;
    }

    /// <summary>
    /// Get all loaded chunks
    /// </summary>
    public IEnumerable<Chunk> GetLoadedChunks()
    {
        return _chunks.Values;
    }

    /// <summary>
    /// Clean up resources
    /// </summary>
    public void Dispose()
    {
        _cancellationToken.Cancel();
        Task.WaitAll(_workerTasks);
        _cancellationToken.Dispose();
    }

    /// <summary>
    /// Apply lighting updates to chunks (called from main thread)
    /// </summary>
    public void UpdateLighting()
    {
        foreach (var chunk in _chunks.Values)
        {
            if (chunk.MeshDirty && chunk.CachedMesh != null)
            {
                chunk.CachedMesh = chunk.GenerateMesh();
                chunk.MeshDirty = false;
            }
        }
    }
}

/// <summary>
/// Biome definitions with their associated tiles
/// </summary>
public readonly struct Biome : IEquatable<Biome>
{
    public static readonly Biome Forest = new("Forest", TileType.Grass, TileType.Dirt, TileType.Stone);
    public static readonly Biome Desert = new("Desert", TileType.Sand, TileType.Sand, TileType.Stone);
    public static readonly Biome Snow = new("Snow", TileType.Snow, TileType.Snow, TileType.Ice);
    public static readonly Biome Underground = new("Underground", TileType.Stone, TileType.Stone, TileType.Stone);

    public readonly string Name;
    public readonly TileType SurfaceTile;
    public readonly TileType SubsurfaceTile;
    public readonly TileType UndergroundTile;

    public Biome(string name, TileType surface, TileType subsurface, TileType underground)
    {
        Name = name;
        SurfaceTile = surface;
        SubsurfaceTile = subsurface;
        UndergroundTile = underground;
    }

    public bool Equals(Biome other)
    {
        return Name == other.Name;
    }

    public override bool Equals(object? obj)
    {
        return obj is Biome biome && Equals(biome);
    }

    public override int GetHashCode()
    {
        return Name?.GetHashCode() ?? 0;
    }

    public static bool operator ==(Biome left, Biome right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(Biome left, Biome right)
    {
        return !(left == right);
    }
}
