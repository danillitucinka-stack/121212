using Godot;
using System;
using System.Collections.Generic;

namespace SandboxGame.Core;

/// <summary>
/// Enumeration of all tile types in the game
/// </summary>
public enum TileType : ushort
{
    Air = 0,
    Dirt = 1,
    Grass = 2,
    Stone = 3,
    Sand = 4,
    Wood = 5,
    Leaves = 6,
    Water = 7,
    Lava = 8,
    Coal = 9,
    Iron = 10,
    Gold = 11,
    Diamond = 12,
    Bedrock = 13,
    Snow = 14,
    Ice = 15,
    Clay = 16,
    Gravel = 17,
    Torch = 18,
    SlopeUpLeft = 19,
    SlopeUpRight = 20,
    SlopeDownLeft = 21,
    SlopeDownRight = 22,
    Platform = 23,
    Brick = 24,
    Count
}

/// <summary>
/// Defines collision behavior for tiles
/// </summary>
public enum CollisionType : byte
{
    None,           // No collision (air, water, lava)
    Solid,          // Full block collision
    SlopeUpLeft,    // 45-degree slope ascending left
    SlopeUpRight,   // 45-degree slope ascending right
    SlopeDownLeft,  // 45-degree slope descending left
    SlopeDownRight, // 45-degree slope descending right
    Platform,       // One-way platform
    Liquid,         // Liquid collision (slows movement)
    HalfBlock       // Half-block collision (top half only)
}

/// <summary>
/// Metadata for each tile type
/// </summary>
public readonly struct TileDefinition
{
    public readonly TileType Type;
    public readonly string Name;
    public readonly Color Color;
    public readonly float Hardness;         // Time to mine (seconds)
    public readonly byte LightLevel;        // 0-15, 15 = full brightness
    public readonly CollisionType Collision;
    public readonly bool Transparent;       // Does light pass through?
    public readonly bool Flammable;
    public readonly TileType DropType;      // What item drops when mined
    public readonly byte DropCount;         // How many items drop

    public TileDefinition(
        TileType type,
        string name,
        Color color,
        float hardness,
        byte lightLevel,
        CollisionType collision,
        bool transparent,
        bool flammable,
        TileType dropType,
        byte dropCount)
    {
        Type = type;
        Name = name;
        Color = color;
        Hardness = hardness;
        LightLevel = lightLevel;
        Collision = collision;
        Transparent = transparent;
        Flammable = flammable;
        DropType = dropType;
        DropCount = dropCount;
    }
}

/// <summary>
/// Static database of all tile definitions
/// </summary>
public static class TileDatabase
{
    private static readonly TileDefinition[] _definitions;
    private static readonly Dictionary<string, TileType> _nameToType;

    static TileDatabase()
    {
        _definitions = new TileDefinition[(int)TileType.Count];
        _nameToType = new Dictionary<string, TileType>();

        // Initialize all tile definitions
        Register(new TileDefinition(TileType.Air, "Air", Colors.Transparent, 0f, 15, CollisionType.None, true, false, TileType.Air, 0));
        Register(new TileDefinition(TileType.Dirt, "Dirt", new Color(0.39f, 0.26f, 0.13f), 1.5f, 0, CollisionType.Solid, false, false, TileType.Dirt, 1));
        Register(new TileDefinition(TileType.Grass, "Grass", new Color(0.2f, 0.6f, 0.1f), 1.5f, 0, CollisionType.Solid, false, false, TileType.Dirt, 1));
        Register(new TileDefinition(TileType.Stone, "Stone", new Color(0.5f, 0.5f, 0.5f), 3f, 0, CollisionType.Solid, false, false, TileType.Stone, 1));
        Register(new TileDefinition(TileType.Sand, "Sand", new Color(0.76f, 0.7f, 0.5f), 1f, 0, CollisionType.Solid, false, false, TileType.Sand, 1));
        Register(new TileDefinition(TileType.Wood, "Wood", new Color(0.4f, 0.27f, 0.13f), 2f, 0, CollisionType.Solid, false, true, TileType.Wood, 1));
        Register(new TileDefinition(TileType.Leaves, "Leaves", new Color(0.13f, 0.55f, 0.13f), 0.5f, 0, CollisionType.Solid, true, false, TileType.Leaves, 1));
        Register(new TileDefinition(TileType.Water, "Water", new Color(0.1f, 0.3f, 0.8f), 0f, 2, CollisionType.Liquid, true, false, TileType.Water, 1));
        Register(new TileDefinition(TileType.Lava, "Lava", new Color(0.8f, 0.2f, 0f), 0f, 15, CollisionType.Liquid, true, false, TileType.Lava, 1));
        Register(new TileDefinition(TileType.Coal, "Coal", new Color(0.15f, 0.15f, 0.15f), 4f, 0, CollisionType.Solid, false, false, TileType.Coal, 1));
        Register(new TileDefinition(TileType.Iron, "Iron", new Color(0.7f, 0.5f, 0.4f), 5f, 0, CollisionType.Solid, false, false, TileType.Iron, 1));
        Register(new TileDefinition(TileType.Gold, "Gold", new Color(1f, 0.85f, 0f), 6f, 0, CollisionType.Solid, false, false, TileType.Gold, 1));
        Register(new TileDefinition(TileType.Diamond, "Diamond", new Color(0.2f, 0.9f, 1f), 8f, 0, CollisionType.Solid, false, false, TileType.Diamond, 1));
        Register(new TileDefinition(TileType.Bedrock, "Bedrock", new Color(0.1f, 0.1f, 0.1f), -1f, 0, CollisionType.Solid, false, false, TileType.Bedrock, 0));
        Register(new TileDefinition(TileType.Snow, "Snow", new Color(0.98f, 0.98f, 1f), 0.8f, 0, CollisionType.Solid, false, false, TileType.Snow, 1));
        Register(new TileDefinition(TileType.Ice, "Ice", new Color(0.6f, 0.8f, 1f), 1.5f, 0, CollisionType.Solid, true, false, TileType.Ice, 1));
        Register(new TileDefinition(TileType.Clay, "Clay", new Color(0.6f, 0.5f, 0.4f), 2f, 0, CollisionType.Solid, false, false, TileType.Clay, 1));
        Register(new TileDefinition(TileType.Gravel, "Gravel", new Color(0.5f, 0.45f, 0.4f), 1.2f, 0, CollisionType.Solid, false, false, TileType.Gravel, 1));
        Register(new TileDefinition(TileType.Torch, "Torch", new Color(1f, 0.8f, 0.2f), 0.5f, 14, CollisionType.None, false, false, TileType.Torch, 1));
        Register(new TileDefinition(TileType.SlopeUpLeft, "Slope UL", new Color(0.39f, 0.26f, 0.13f), 1.5f, 0, CollisionType.SlopeUpLeft, false, false, TileType.Dirt, 1));
        Register(new TileDefinition(TileType.SlopeUpRight, "Slope UR", new Color(0.39f, 0.26f, 0.13f), 1.5f, 0, CollisionType.SlopeUpRight, false, false, TileType.Dirt, 1));
        Register(new TileDefinition(TileType.SlopeDownLeft, "Slope DL", new Color(0.39f, 0.26f, 0.13f), 1.5f, 0, CollisionType.SlopeDownLeft, false, false, TileType.Dirt, 1));
        Register(new TileDefinition(TileType.SlopeDownRight, "Slope DR", new Color(0.39f, 0.26f, 0.13f), 1.5f, 0, CollisionType.SlopeDownRight, false, false, TileType.Dirt, 1));
        Register(new TileDefinition(TileType.Platform, "Platform", new Color(0.4f, 0.27f, 0.13f), 1f, 0, CollisionType.Platform, true, false, TileType.Wood, 1));
        Register(new TileDefinition(TileType.Brick, "Brick", new Color(0.6f, 0.3f, 0.2f), 3f, 0, CollisionType.Solid, false, false, TileType.Brick, 1));
    }

    private static void Register(TileDefinition def)
    {
        _definitions[(int)def.Type] = def;
        _nameToType[def.Name.ToLower()] = def.Type;
    }

    public static TileDefinition GetDefinition(TileType type)
    {
        return _definitions[(int)type];
    }

    public static TileType GetTileType(string name)
    {
        return _nameToType.TryGetValue(name.ToLower(), out var type) ? type : TileType.Air;
    }

    public static bool IsSolid(TileType type)
    {
        var def = _definitions[(int)type];
        return def.Collision == CollisionType.Solid ||
               def.Collision == CollisionType.SlopeUpLeft ||
               def.Collision == CollisionType.SlopeUpRight ||
               def.Collision == CollisionType.SlopeDownLeft ||
               def.Collision == CollisionType.SlopeDownRight ||
               def.Collision == CollisionType.HalfBlock;
    }

    public static bool IsLiquid(TileType type)
    {
        return type == TileType.Water || type == TileType.Lava;
    }
}

/// <summary>
/// Represents a single tile with its metadata
/// </summary>
public struct Tile
{
    public TileType Type;
    public byte LightLevel;      // Current light level (0-15)
    public byte WallType;        // Background wall type
    public bool Active;          // Is this tile active (for things like torches)
    public ushort Health;        // For damage tracking

    public Tile(TileType type)
    {
        Type = type;
        LightLevel = TileDatabase.GetDefinition(type).LightLevel;
        WallType = 0;
        Active = false;
        Health = 0;
    }

    public static Tile Air => new Tile(TileType.Air);
}