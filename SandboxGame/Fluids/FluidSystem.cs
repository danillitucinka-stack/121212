using Godot;
using System;
using System.Collections.Generic;
using SandboxGame.Core;
using SandboxGame.Lighting;
using SandboxGame.World;

namespace SandboxGame.Fluids;

/// <summary>
/// Cellular automata-based fluid simulation for water and lava.
/// Fluids flow downward due to gravity and spread horizontally.
/// </summary>
public class FluidSystem
{
    private readonly WorldManager _world;
    private readonly LightingSystem? _lighting;

    // Fluid update queue
    private readonly Queue<(int x, int y)> _fluidQueue = new();

    // Tiles that need fluid updates
    private readonly HashSet<long> _fluidUpdates = new();

    // Maximum fluid spread distance from source
    private const int MAX_SPREAD = 7;

    // Lava flows slower than water
    private const int WATER_FLOW_SPEED = 1;
    private const int LAVA_FLOW_SPEED = 3;

    // How often to update fluids (in frames)
    private int _updateCounter;

    public FluidSystem(WorldManager world, LightingSystem? lighting = null)
    {
        _world = world;
        _lighting = lighting;
    }

    /// <summary>
    /// Pack tile coordinates into a long
    /// </summary>
    private static long PackCoords(int x, int y)
    {
        return ((long)x << 32) | (uint)y;
    }

    /// <summary>
    /// Add a fluid source at a position
    /// </summary>
    public void AddFluid(int tileX, int tileY, TileType fluidType)
    {
        if (fluidType != TileType.Water && fluidType != TileType.Lava)
            return;

        _world.SetTile(tileX, tileY, new Tile(fluidType));
        MarkFluidDirty(tileX, tileY);
    }

    /// <summary>
    /// Remove fluid from a position
    /// </summary>
    public void RemoveFluid(int tileX, int tileY)
    {
        _world.SetTile(tileX, tileY, Tile.Air);
        MarkFluidDirty(tileX, tileY);
    }

    /// <summary>
    /// Mark a tile as needing fluid update
    /// </summary>
    public void MarkFluidDirty(int tileX, int tileY)
    {
        _fluidUpdates.Add(PackCoords(tileX, tileY));

        // Mark neighbors too
        var directions = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
        foreach (var (dx, dy) in directions)
        {
            _fluidUpdates.Add(PackCoords(tileX + dx, tileY + dy));
        }
    }

    /// <summary>
    /// Update fluid simulation (called each frame)
    /// </summary>
    public void Update()
    {
        _updateCounter++;

        // Only update every N frames based on fluid type
        // For simplicity, update all fluids every few frames
        if (_updateCounter < WATER_FLOW_SPEED)
            return;

        _updateCounter = 0;

        // Process all dirty tiles
        foreach (var packedCoord in _fluidUpdates)
        {
            var (x, y) = UnpackCoords(packedCoord);
            UpdateFluidAt(x, y);
        }

        _fluidUpdates.Clear();
    }

    /// <summary>
    /// Unpack tile coordinates
    /// </summary>
    private static (int x, int y) UnpackCoords(long packed)
    {
        return ((int)(packed >> 32), (int)(uint)packed);
    }

    /// <summary>
    /// Update fluid at a specific position
    /// </summary>
    private void UpdateFluidAt(int x, int y)
    {
        var tile = _world.GetTile(x, y);

        // Only process liquids
        if (!TileDatabase.IsLiquid(tile.Type))
            return;

        // Try to flow down first (gravity)
        if (TryFlowDown(x, y, tile.Type))
            return;

        // Try to flow diagonally down
        if (TryFlowDiagonal(x, y, tile.Type))
            return;

        // Try to spread horizontally
        TryFlowHorizontal(x, y, tile.Type);
    }

    /// <summary>
    /// Try to flow downward
    /// </summary>
    private bool TryFlowDown(int x, int y, TileType fluidType)
    {
        int belowY = y + 1;

        // Check bounds
        if (belowY >= WorldManager.WORLD_HEIGHT)
            return false;

        var belowTile = _world.GetTile(x, belowY);

        // Check if we can flow into this tile
        if (CanFlowInto(belowTile, fluidType))
        {
            // Move the fluid down
            _world.SetTile(x, belowY, new Tile(fluidType));
            _world.SetTile(x, y, Tile.Air);

            MarkFluidDirty(x, belowY);
            MarkFluidDirty(x, y);

            return true;
        }

        return false;
    }

    /// <summary>
    /// Try to flow diagonally down-left or down-right
    /// </summary>
    private bool TryFlowDiagonal(int x, int y, TileType fluidType)
    {
        // Randomly choose left or right first for more natural flow
        int dir = (x + y) % 2 == 0 ? -1 : 1;

        for (int i = 0; i < 2; i++)
        {
            int nx = x + dir;
            int ny = y + 1;

            // Check bounds
            if (nx < 0 || nx >= WorldManager.WORLD_WIDTH ||
                ny >= WorldManager.WORLD_HEIGHT)
            {
                dir = -dir;
                continue;
            }

            var tile = _world.GetTile(nx, ny);

            // Check if we can flow into diagonal tile
            // Only if the tile directly below is solid (water flows down crevices)
            var belowTile = _world.GetTile(x, ny);
            if (TileDatabase.IsSolid(belowTile.Type) && CanFlowInto(tile, fluidType))
            {
                _world.SetTile(nx, ny, new Tile(fluidType));
                _world.SetTile(x, y, Tile.Air);

                MarkFluidDirty(nx, ny);
                MarkFluidDirty(x, y);

                return true;
            }

            dir = -dir;
        }

        return false;
    }

    /// <summary>
    /// Try to spread horizontally
    /// </summary>
    private void TryFlowHorizontal(int x, int y, TileType fluidType)
    {
        // Randomly choose direction first
        int dir = (x + y) % 2 == 0 ? -1 : 1;

        for (int i = 0; i < 2; i++)
        {
            int nx = x + dir;

            // Check bounds
            if (nx < 0 || nx >= WorldManager.WORLD_WIDTH)
            {
                dir = -dir;
                continue;
            }

            var tile = _world.GetTile(nx, y);

            if (CanFlowInto(tile, fluidType))
            {
                _world.SetTile(nx, y, new Tile(fluidType));
                MarkFluidDirty(nx, y);
            }

            dir = -dir;
        }
    }

    /// <summary>
    /// Check if fluid can flow into a tile
    /// </summary>
    private bool CanFlowInto(Tile tile, TileType fluidType)
    {
        // Can flow into air
        if (tile.Type == TileType.Air)
            return true;

        // Water and lava interact
        if (fluidType == TileType.Water && tile.Type == TileType.Lava)
        {
            // Water turns lava to stone (obsidian in real life, simplified here)
            return true;
        }

        if (fluidType == TileType.Lava && tile.Type == TileType.Water)
        {
            // Lava turns water to steam (air) and becomes stone
            return true;
        }

        // Can't flow into solid tiles
        if (TileDatabase.IsSolid(tile.Type))
            return false;

        // Can't flow into same fluid type (already filled)
        if (tile.Type == fluidType)
            return false;

        return true;
    }

    /// <summary>
    /// Handle fluid interactions (water + lava = stone)
    /// </summary>
    public void HandleFluidInteractions(int x, int y)
    {
        var tile = _world.GetTile(x, y);

        // Check neighbors for interactions
        var directions = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
        foreach (var (dx, dy) in directions)
        {
            int nx = x + dx;
            int ny = y + dy;

            if (nx < 0 || nx >= WorldManager.WORLD_WIDTH ||
                ny < 0 || ny >= WorldManager.WORLD_HEIGHT)
                continue;

            var neighbor = _world.GetTile(nx, ny);

            // Water touches lava
            if (tile.Type == TileType.Water && neighbor.Type == TileType.Lava)
            {
                // Turn lava into stone
                _world.SetTile(nx, ny, new Tile(TileType.Stone));
                MarkFluidDirty(nx, ny);

                if (_lighting != null)
                {
                    _lighting.RemoveLightSource(nx, ny);
                }
            }
            else if (tile.Type == TileType.Lava && neighbor.Type == TileType.Water)
            {
                // Turn lava into stone
                _world.SetTile(x, y, new Tile(TileType.Stone));
                MarkFluidDirty(x, y);

                if (_lighting != null)
                {
                    _lighting.RemoveLightSource(x, y);
                }
            }
        }
    }

    /// <summary>
    /// Check if a tile contains fluid
    /// </summary>
    public bool IsFluid(int x, int y)
    {
        var tile = _world.GetTile(x, y);
        return TileDatabase.IsLiquid(tile.Type);
    }

    /// <summary>
    /// Get fluid type at position
    /// </summary>
    public TileType GetFluidType(int x, int y)
    {
        var tile = _world.GetTile(x, y);
        return TileDatabase.IsLiquid(tile.Type) ? tile.Type : TileType.Air;
    }
}