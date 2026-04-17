using Godot;
using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using SandboxGame.Core;

namespace SandboxGame.World;

/// <summary>
/// Represents a 16x16 chunk of tiles in the world.
/// Chunks are the basic unit of world management, loading, and rendering.
/// </summary>
public class Chunk
{
    public const int WIDTH = 16;
    public const int HEIGHT = 16;

    // Chunk position in chunk coordinates (not world coordinates)
    public readonly int ChunkX;
    public readonly int ChunkY;

    // The tiles in this chunk (flattened 2D array for cache efficiency)
    public readonly Tile[] Tiles;

    // Lighting data
    public readonly byte[] LightData;  // Light level for each tile (0-15)

    // Mesh data for rendering
    public bool MeshDirty { get; set; } = true;
    public MeshData? CachedMesh { get; set; }

    // Reference to parent world
    public object? World { get; set; } // Will be WorldManager when we create it

    // For chunk unloading
    public bool IsLoaded { get; set; } = true;
    public long LastAccessTime { get; set; }

    public Chunk(int chunkX, int chunkY)
    {
        ChunkX = chunkX;
        ChunkY = chunkY;
        Tiles = new Tile[WIDTH * HEIGHT];
        LightData = new byte[WIDTH * HEIGHT];
        LastAccessTime = DateTime.Now.Ticks;

        // Initialize all tiles as air
        for (int i = 0; i < Tiles.Length; i++)
        {
            Tiles[i] = Tile.Air;
            LightData[i] = 0;
        }
    }

    /// <summary>
    /// Convert local tile coordinates to array index
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int localX, int localY)
    {
        return localY * WIDTH + localX;
    }

    /// <summary>
    /// Get tile at local chunk coordinates
    /// </summary>
    public Tile GetTile(int localX, int localY)
    {
        if (localX < 0 || localX >= WIDTH || localY < 0 || localY >= HEIGHT)
            return Tile.Air;
        return Tiles[GetIndex(localX, localY)];
    }

    /// <summary>
    /// Set tile at local chunk coordinates
    /// </summary>
    public void SetTile(int localX, int localY, Tile tile)
    {
        if (localX < 0 || localX >= WIDTH || localY < 0 || localY >= HEIGHT)
            return;

        int index = GetIndex(localX, localY);
        Tiles[index] = tile;
        LightData[index] = TileDatabase.GetDefinition(tile.Type).LightLevel;
        MeshDirty = true;
    }

    /// <summary>
    /// Get tile light level at local coordinates
    /// </summary>
    public byte GetLight(int localX, int localY)
    {
        if (localX < 0 || localX >= WIDTH || localY < 0 || localY >= HEIGHT)
            return 0;
        return LightData[GetIndex(localX, localY)];
    }

    /// <summary>
    /// Set light level at local coordinates
    /// </summary>
    public void SetLight(int localX, int localY, byte level)
    {
        if (localX < 0 || localX >= WIDTH || localY < 0 || localY >= HEIGHT)
            return;
        LightData[GetIndex(localX, localY)] = level;
        MeshDirty = true;
    }

    /// <summary>
    /// Convert world coordinates to chunk-local coordinates
    /// </summary>
    public static (int localX, int localY) WorldToLocal(int worldX, int worldY)
    {
        int localX = ((worldX % WIDTH) + WIDTH) % WIDTH;
        int localY = ((worldY % HEIGHT) + HEIGHT) % HEIGHT;
        return (localX, localY);
    }

    /// <summary>
    /// Convert world coordinates to chunk coordinates
    /// </summary>
    public static (int chunkX, int chunkY) WorldToChunk(int worldX, int worldY)
    {
        int chunkX = worldX / WIDTH;
        int chunkY = worldY / HEIGHT;
        // Handle negative coordinates properly (floor division)
        if (worldX < 0 && worldX % WIDTH != 0) chunkX--;
        if (worldY < 0 && worldY % HEIGHT != 0) chunkY--;
        return (chunkX, chunkY);
    }

    /// <summary>
    /// Check if a tile is solid (for collision)
    /// </summary>
    public bool IsTileSolid(int localX, int localY)
    {
        if (localX < 0 || localX >= WIDTH || localY < 0 || localY >= HEIGHT)
            return true; // Out of bounds is solid
        return TileDatabase.IsSolid(Tiles[GetIndex(localX, localY)].Type);
    }

    /// <summary>
    /// Get collision type for a tile
    /// </summary>
    public CollisionType GetCollisionType(int localX, int localY)
    {
        if (localX < 0 || localX >= WIDTH || localY < 0 || localY >= HEIGHT)
            return CollisionType.Solid;
        return TileDatabase.GetDefinition(Tiles[GetIndex(localX, localY)].Type).Collision;
    }

    /// <summary>
    /// Generate mesh data for this chunk (to be called on a background thread)
    /// </summary>
    public MeshData GenerateMesh()
    {
        var mesh = new MeshData();

        for (int y = 0; y < HEIGHT; y++)
        {
            for (int x = 0; x < WIDTH; x++)
            {
                Tile tile = Tiles[y * WIDTH + x];
                if (tile.Type == TileType.Air) continue;

                TileDefinition def = TileDatabase.GetDefinition(tile.Type);
                byte light = LightData[y * WIDTH + x];

                // Check each face for visibility
                // Top face
                if (y == HEIGHT - 1 || (y + 1 < HEIGHT && Tiles[(y + 1) * WIDTH + x].Type == TileType.Air))
                {
                    mesh.AddFace(x, y + 1, 0, def.Color, light, FaceDirection.Up);
                }
                // Bottom face
                if (y == 0 || (y - 1 >= 0 && Tiles[(y - 1) * WIDTH + x].Type == TileType.Air))
                {
                    mesh.AddFace(x, y, 0, def.Color, light, FaceDirection.Down);
                }
                // Left face
                if (x == 0 || (x - 1 >= 0 && Tiles[y * WIDTH + (x - 1)].Type == TileType.Air))
                {
                    mesh.AddFace(x, y + 1, 0, def.Color, light, FaceDirection.Left);
                }
                // Right face
                if (x == WIDTH - 1 || (x + 1 < WIDTH && Tiles[y * WIDTH + (x + 1)].Type == TileType.Air))
                {
                    mesh.AddFace(x + 1, y + 1, 0, def.Color, light, FaceDirection.Right);
                }
            }
        }

        return mesh;
    }
}

/// <summary>
/// Direction a face is pointing
/// </summary>
public enum FaceDirection
{
    Up, Down, Left, Right
}

/// <summary>
/// Mesh data for a chunk - vertex and color information
/// </summary>
public class MeshData
{
    public Godot.Collections.Array<Vector2> Vertices { get; } = new();
    public Godot.Collections.Array<Color> Colors { get; } = new();
    public Godot.Collections.Array<int> Indices { get; } = new();

    private int _vertexCount = 0;

    /// <summary>
    /// Add a quad face to the mesh
    /// </summary>
    public void AddFace(int x, int y, int z, Color color, byte lightLevel, FaceDirection direction)
    {
        // Apply lighting to color
        float lightFactor = 0.3f + (lightLevel / 15f) * 0.7f;
        Color litColor = new Color(
            color.R * lightFactor,
            color.G * lightFactor,
            color.B * lightFactor,
            color.A
        );

        // Create vertices based on direction
        (Vector2 v1, Vector2 v2, Vector2 v3, Vector2 v4) = direction switch
        {
            FaceDirection.Up => (
                new Vector2(x, y),
                new Vector2(x + 1, y),
                new Vector2(x + 1, y - 1),
                new Vector2(x, y - 1)
            ),
            FaceDirection.Down => (
                new Vector2(x, y + 1),
                new Vector2(x + 1, y + 1),
                new Vector2(x + 1, y),
                new Vector2(x, y)
            ),
            FaceDirection.Left => (
                new Vector2(x, y + 1),
                new Vector2(x, y),
                new Vector2(x + 1, y),
                new Vector2(x + 1, y + 1)
            ),
            FaceDirection.Right => (
                new Vector2(x + 1, y + 1),
                new Vector2(x + 1, y),
                new Vector2(x, y),
                new Vector2(x, y + 1)
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, null)
        };

        // Add vertices
        Vertices.Add(v1);
        Vertices.Add(v2);
        Vertices.Add(v3);
        Vertices.Add(v4);

        // Add colors
        Colors.Add(litColor);
        Colors.Add(litColor);
        Colors.Add(litColor);
        Colors.Add(litColor);

        // Add indices (two triangles)
        Indices.Add(_vertexCount);
        Indices.Add(_vertexCount + 1);
        Indices.Add(_vertexCount + 2);
        Indices.Add(_vertexCount);
        Indices.Add(_vertexCount + 2);
        Indices.Add(_vertexCount + 3);

        _vertexCount += 4;
    }

    public void Clear()
    {
        Vertices.Clear();
        Colors.Clear();
        Indices.Clear();
        _vertexCount = 0;
    }
}