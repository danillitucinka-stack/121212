using Godot;
using System;
using System.Collections.Generic;
using SandboxGame.Core;
using SandboxGame.World;

namespace SandboxGame.Lighting;

/// <summary>
/// BFS-based lighting system for tile-based worlds.
/// Light propagates from light sources and is blocked by opaque tiles.
/// </summary>
public class LightingSystem
{
    private readonly WorldManager _world;

    // Light level queue for BFS
    private readonly Queue<(int x, int y, byte level)> _lightQueue = new();

    // Tiles that need lighting updates
    private readonly HashSet<long> _dirtyTiles = new();

    // Maximum light propagation distance
    private const byte MAX_LIGHT = 15;
    private const byte MIN_LIGHT = 1;

    public LightingSystem(WorldManager world)
    {
        _world = world;
    }

    /// <summary>
    /// Pack tile coordinates into a long for hash set
    /// </summary>
    private static long PackCoords(int x, int y)
    {
        return ((long)x << 32) | (uint)y;
    }

    /// <summary>
    /// Mark a tile as needing lighting update
    /// </summary>
    public void MarkTileDirty(int tileX, int tileY)
    {
        _dirtyTiles.Add(PackCoords(tileX, tileY));

        // Also mark neighbors as they may need updates
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                _dirtyTiles.Add(PackCoords(tileX + dx, tileY + dy));
            }
        }
    }

    /// <summary>
    /// Update lighting for all dirty tiles
    /// </summary>
    public void UpdateLighting()
    {
        foreach (var packedCoord in _dirtyTiles)
        {
            var (x, y) = UnpackCoords(packedCoord);
            RecalculateLightAt(x, y);
        }

        _dirtyTiles.Clear();
    }

    /// <summary>
    /// Unpack tile coordinates from a packed long
    /// </summary>
    private static (int x, int y) UnpackCoords(long packed)
    {
        return ((int)(packed >> 32), (int)(uint)packed);
    }

    /// <summary>
    /// Recalculate light at a specific tile position
    /// </summary>
    private void RecalculateLightAt(int tileX, int tileY)
    {
        // First, clear all light in the area (flood fill to find affected area)
        var affectedTiles = new List<(int x, int y)>();
        CollectAffectedTiles(tileX, tileY, affectedTiles);

        // Then propagate light from all sources
        foreach (var (x, y) in affectedTiles)
        {
            var tile = _world.GetTile(x, y);
            var def = TileDatabase.GetDefinition(tile.Type);

            // If this tile emits light, start propagation
            if (def.LightLevel > 0)
            {
                PropagateLight(x, y, def.LightLevel);
            }
        }

        // Also check for sky light (tiles open to the sky)
        PropagateSkyLight(tileX, tileY, affectedTiles);
    }

    /// <summary>
    /// Collect all tiles that might be affected by a lighting change
    /// Uses flood fill to find connected air/transparent tiles
    /// </summary>
    private void CollectAffectedTiles(int startX, int startY, List<(int x, int y)> tiles)
    {
        var visited = new HashSet<long>();
        var queue = new Queue<(int x, int y)>();

        queue.Enqueue((startX, startY));
        visited.Add(PackCoords(startX, startY));

        int maxRadius = MAX_LIGHT + 2; // Light can travel MAX_LIGHT tiles plus some buffer

        while (queue.Count > 0)
        {
            var (x, y) = queue.Dequeue();
            tiles.Add((x, y));

            // Check all 4 directions
            var directions = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            foreach (var (dx, dy) in directions)
            {
                int nx = x + dx;
                int ny = y + dy;

                // Check bounds
                if (nx < 0 || nx >= WorldManager.WORLD_WIDTH ||
                    ny < 0 || ny >= WorldManager.WORLD_HEIGHT)
                    continue;

                // Check distance from start
                if (Math.Abs(nx - startX) > maxRadius || Math.Abs(ny - startY) > maxRadius)
                    continue;

                long packed = PackCoords(nx, ny);
                if (visited.Contains(packed))
                    continue;

                visited.Add(packed);

                var tile = _world.GetTile(nx, ny);
                var def = TileDatabase.GetDefinition(tile.Type);

                // Only propagate through transparent tiles
                if (def.Transparent)
                {
                    queue.Enqueue((nx, ny));
                }
            }
        }
    }

    /// <summary>
    /// Propagate light from a source using BFS
    /// </summary>
    private void PropagateLight(int startX, int startY, byte startLevel)
    {
        _lightQueue.Clear();
        _lightQueue.Enqueue((startX, startY, startLevel));

        while (_lightQueue.Count > 0)
        {
            var (x, y, level) = _lightQueue.Dequeue();

            // Check bounds
            if (x < 0 || x >= WorldManager.WORLD_WIDTH ||
                y < 0 || y >= WorldManager.WORLD_HEIGHT)
                continue;

            // Get current light level at this position
            var (chunkX, chunkY) = Chunk.WorldToChunk(x, y);
            var (localX, localY) = Chunk.WorldToLocal(x, y);

            // Propagate to neighbors
            var directions = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            foreach (var (dx, dy) in directions)
            {
                int nx = x + dx;
                int ny = y + dy;

                if (nx < 0 || nx >= WorldManager.WORLD_WIDTH ||
                    ny < 0 || ny >= WorldManager.WORLD_HEIGHT)
                    continue;

                var neighborTile = _world.GetTile(nx, ny);
                var neighborDef = TileDatabase.GetDefinition(neighborTile.Type);

                // Light can pass through transparent tiles
                if (!neighborDef.Transparent)
                    continue;

                byte newLevel = (byte)(level - 1);
                if (newLevel < MIN_LIGHT)
                    continue;

                // Update the light level if it's higher than current
                byte currentLight = GetLightAt(nx, ny);
                if (newLevel > currentLight)
                {
                    SetLightAt(nx, ny, newLevel);
                    _lightQueue.Enqueue((nx, ny, newLevel));
                }
            }
        }
    }

    /// <summary>
    /// Propagate sky light (sunlight from above)
    /// </summary>
    private void PropagateSkyLight(int startX, int startY, List<(int x, int y)> affectedTiles)
    {
        // Find the highest tile in this column
        int topY = 0;
        while (topY < startY && !_world.IsTileSolid(startX, topY))
        {
            topY++;
        }

        // If we're at the top of the world, full sky light
        if (topY == 0)
        {
            // Propagate downward until we hit a solid tile
            for (int y = topY; y <= startY; y++)
            {
                var tile = _world.GetTile(startX, y);
                var def = TileDatabase.GetDefinition(tile.Type);

                if (!def.Transparent)
                    break;

                SetLightAt(startX, y, MAX_LIGHT);
            }
        }
    }

    /// <summary>
    /// Get light level at a position
    /// </summary>
    private byte GetLightAt(int worldX, int worldY)
    {
        var (chunkX, chunkY) = Chunk.WorldToChunk(worldX, worldY);
        var (localX, localY) = Chunk.WorldToLocal(worldX, worldY);

        var chunk = _world.GetChunk(chunkX, chunkY);
        if (chunk != null)
        {
            return chunk.GetLight(localX, localY);
        }

        return 0;
    }

    /// <summary>
    /// Set light level at a position
    /// </summary>
    private void SetLightAt(int worldX, int worldY, byte level)
    {
        var (chunkX, chunkY) = Chunk.WorldToChunk(worldX, worldY);
        var (localX, localY) = Chunk.WorldToLocal(worldX, worldY);

        var chunk = _world.GetChunk(chunkX, chunkY);
        if (chunk != null)
        {
            chunk.SetLight(localX, localY, level);
        }
    }

    /// <summary>
    /// Add a light source at a position (e.g., placing a torch)
    /// </summary>
    public void AddLightSource(int tileX, int tileY)
    {
        MarkTileDirty(tileX, tileY);
    }

    /// <summary>
    /// Remove a light source from a position (e.g., breaking a torch)
    /// </summary>
    public void RemoveLightSource(int tileX, int tileY)
    {
        // Set light to 0 and mark surrounding area as dirty
        SetLightAt(tileX, tileY, 0);
        MarkTileDirty(tileX, tileY);
    }

    /// <summary>
    /// Get the light level at a world position (for rendering)
    /// </summary>
    public byte GetLightLevel(int worldX, int worldY)
    {
        return GetLightAt(worldX, worldY);
    }

    /// <summary>
    /// Convert light level (0-15) to a color multiplier (0.0-1.0)
    /// </summary>
    public static Color LightLevelToColor(byte lightLevel)
    {
        float factor = 0.3f + (lightLevel / 15f) * 0.7f;
        return new Color(factor, factor, factor, 1f);
    }
}