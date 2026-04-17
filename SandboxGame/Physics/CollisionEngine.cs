using Godot;
using System;
using System.Runtime.CompilerServices;
using SandboxGame.Core;
using SandboxGame.World;

namespace SandboxGame.Physics;

/// <summary>
/// Physics constants for the game
/// </summary>
public static class PhysicsConstants
{
    // Gravity (pixels per second squared) - Godot Y+ is down
    public const float GRAVITY = 980f;

    // Terminal velocity (maximum fall speed)
    public const float TERMINAL_VELOCITY = 800f;

    // Player movement constants
    public const float MOVE_ACCELERATION = 2500f;
    public const float MOVE_DECELERATION = 2000f;
    public const float MOVE_MAX_SPEED = 300f;
    public const float JUMP_VELOCITY = -400f;
    public const float JUMP_HOLD_TIME = 0.3f; // How long jump can be held for variable height
    public const float JUMP_HOLD_FORCE = 600f; // Extra upward force while holding jump

    // Tile size in pixels
    public const int TILE_SIZE = 16;

    // Slope constants
    public const float SLOPE_ANGLE = 45f; // degrees
    public const float SLOPE_FACTOR = 1f; // tan(45) = 1
}

/// <summary>
/// Axis-Aligned Bounding Box for collision detection
/// </summary>
public readonly struct AABB2D
{
    public readonly float X;
    public readonly float Y;
    public readonly float Width;
    public readonly float Height;

    public float Left => X;
    public float Right => X + Width;
    public float Top => Y;
    public float Bottom => Y + Height;
    public float CenterX => X + Width / 2;
    public float CenterY => Y + Height / 2;

    public AABB2D(float x, float y, float width, float height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    /// <summary>
    /// Check if this AABB overlaps with another
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Overlaps(AABB2D other)
    {
        return Left < other.Right && Right > other.Left &&
               Top < other.Bottom && Bottom > other.Top;
    }

    /// <summary>
    /// Convert AABB to tile coordinates (rounded down)
    /// </summary>
    public (int left, int top, int right, int bottom) GetTileBounds()
    {
        return (
            (int)Math.Floor(Left / PhysicsConstants.TILE_SIZE),
            (int)Math.Floor(Top / PhysicsConstants.TILE_SIZE),
            (int)Math.Floor(Right / PhysicsConstants.TILE_SIZE),
            (int)Math.Floor(Bottom / PhysicsConstants.TILE_SIZE)
        );
    }
}

/// <summary>
/// Collision result from a movement check
/// </summary>
public struct CollisionResult
{
    public bool Collided;
    public bool OnGround;
    public bool HitCeiling;
    public bool HitLeftWall;
    public bool HitRightWall;
    public bool OnSlope;
    public float SlopeAngle;
    public Vector2 CollisionNormal;

    public static CollisionResult None => new CollisionResult();
}

/// <summary>
/// Main collision engine for tile-based physics
/// </summary>
public class CollisionEngine
{
    private readonly WorldManager _world;

    public CollisionEngine(WorldManager world)
    {
        _world = world;
    }

    /// <summary>
    /// Check if a tile at world coordinates is solid
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsTileSolid(int tileX, int tileY)
    {
        return _world.IsTileSolid(tileX, tileY);
    }

    /// <summary>
    /// Get collision type for a tile
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CollisionType GetCollisionType(int tileX, int tileY)
    {
        if (tileX < 0 || tileX >= WorldManager.WORLD_WIDTH ||
            tileY < 0 || tileY >= WorldManager.WORLD_HEIGHT)
            return CollisionType.Solid;

        var tile = _world.GetTile(tileX, tileY);
        return TileDatabase.GetDefinition(tile.Type).Collision;
    }

    /// <summary>
    /// Check if an AABB collides with any solid tiles
    /// </summary>
    public bool CheckCollision(AABB2D bounds)
    {
        var (left, top, right, bottom) = bounds.GetTileBounds();

        for (int y = top; y <= bottom; y++)
        {
            for (int x = left; x <= right; x++)
            {
                if (IsTileSolid(x, y))
                {
                    // Get the tile's AABB
                    var tileBounds = new AABB2D(
                        x * PhysicsConstants.TILE_SIZE,
                        y * PhysicsConstants.TILE_SIZE,
                        PhysicsConstants.TILE_SIZE,
                        PhysicsConstants.TILE_SIZE
                    );

                    if (bounds.Overlaps(tileBounds))
                        return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Move an entity and handle collisions
    /// Returns the collision result
    /// </summary>
    public CollisionResult MoveAndCollide(ref AABB2D bounds, ref Vector2 velocity, float delta, bool ignorePlatforms = false)
    {
        var result = new CollisionResult();

        // Apply gravity
        velocity.Y += PhysicsConstants.GRAVITY * delta;

        // Clamp to terminal velocity
        if (velocity.Y > PhysicsConstants.TERMINAL_VELOCITY)
            velocity.Y = PhysicsConstants.TERMINAL_VELOCITY;

        // Move in X axis
        bounds = new AABB2D(
            bounds.X + velocity.X * delta,
            bounds.Y,
            bounds.Width,
            bounds.Height
        );

        // Check X collisions
        if (CheckCollision(bounds))
        {
            if (velocity.X > 0)
            {
                result.HitRightWall = true;
                // Snap to left side of tile
                bounds = new AABB2D(
                    (int)(bounds.Right / PhysicsConstants.TILE_SIZE) * PhysicsConstants.TILE_SIZE - bounds.Width,
                    bounds.Y,
                    bounds.Width,
                    bounds.Height
                );
            }
            else if (velocity.X < 0)
            {
                result.HitLeftWall = true;
                // Snap to right side of tile
                bounds = new AABB2D(
                    ((int)(bounds.Left / PhysicsConstants.TILE_SIZE) + 1) * PhysicsConstants.TILE_SIZE,
                    bounds.Y,
                    bounds.Width,
                    bounds.Height
                );
            }
            velocity.X = 0;
        }

        // Move in Y axis
        bounds = new AABB2D(
            bounds.X,
            bounds.Y + velocity.Y * delta,
            bounds.Width,
            bounds.Height
        );

        // Check Y collisions
        if (CheckCollision(bounds))
        {
            if (velocity.Y > 0)
            {
                result.OnGround = true;
                // Snap to top of tile
                bounds = new AABB2D(
                    bounds.X,
                    (int)(bounds.Bottom / PhysicsConstants.TILE_SIZE) * PhysicsConstants.TILE_SIZE - bounds.Height,
                    bounds.Width,
                    bounds.Height
                );

                // Check for slopes
                CheckSlopeCollision(ref bounds, ref velocity, ref result);
            }
            else if (velocity.Y < 0)
            {
                result.HitCeiling = true;
                // Snap to bottom of tile
                bounds = new AABB2D(
                    bounds.X,
                    ((int)(bounds.Top / PhysicsConstants.TILE_SIZE) + 1) * PhysicsConstants.TILE_SIZE,
                    bounds.Width,
                    bounds.Height
                );
            }
            velocity.Y = 0;
        }

        // Check for platforms (one-way collision - only when falling and pressing down)
        if (!ignorePlatforms)
        {
            CheckPlatformCollision(ref bounds, ref velocity, ref result);
        }

        result.Collided = result.OnGround || result.HitCeiling || result.HitLeftWall || result.HitRightWall;
        return result;
    }

    /// <summary>
    /// Check for slope collisions and adjust position
    /// </summary>
    private void CheckSlopeCollision(ref AABB2D bounds, ref Vector2 velocity, ref CollisionResult result)
    {
        var (left, top, right, bottom) = bounds.GetTileBounds();

        for (int x = left; x <= right; x++)
        {
            // Check the tile just below the entity
            var collisionType = GetCollisionType(x, bottom + 1);

            switch (collisionType)
            {
                case CollisionType.SlopeUpLeft:
                case CollisionType.SlopeUpRight:
                case CollisionType.SlopeDownLeft:
                case CollisionType.SlopeDownRight:
                    result.OnSlope = true;
                    result.SlopeAngle = PhysicsConstants.SLOPE_ANGLE;
                    // On a slope, we don't zero Y velocity completely
                    // The slope will be handled by the movement system
                    break;
            }
        }
    }

    /// <summary>
    /// Check for platform collisions (one-way platforms)
    /// </summary>
    private void CheckPlatformCollision(ref AABB2D bounds, ref Vector2 velocity, ref CollisionResult result)
    {
        if (velocity.Y <= 0) return; // Only check when falling

        var (left, top, right, bottom) = bounds.GetTileBounds();

        for (int x = left; x <= right; x++)
        {
            // Check if we're crossing a platform tile
            var collisionType = GetCollisionType(x, top);
            if (collisionType == CollisionType.Platform)
            {
                var tileBounds = new AABB2D(
                    x * PhysicsConstants.TILE_SIZE,
                    top * PhysicsConstants.TILE_SIZE,
                    PhysicsConstants.TILE_SIZE,
                    PhysicsConstants.TILE_SIZE
                );

                // Only collide if we were above the platform before movement
                if (bounds.Top < tileBounds.Bottom && bounds.Top >= tileBounds.Top)
                {
                    result.OnGround = true;
                    bounds = new AABB2D(
                        bounds.X,
                        tileBounds.Bottom,
                        bounds.Width,
                        bounds.Height
                    );
                    velocity.Y = 0;
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Get the slope height at a specific X position within a tile
    /// Returns the height offset (0 to TILE_SIZE)
    /// </summary>
    public float GetSlopeHeight(int tileX, int tileY, float localX)
    {
        var collisionType = GetCollisionType(tileX, tileY);
        float normalizedX = localX / PhysicsConstants.TILE_SIZE;

        return collisionType switch
        {
            CollisionType.SlopeUpLeft => PhysicsConstants.TILE_SIZE * (1 - normalizedX),
            CollisionType.SlopeUpRight => PhysicsConstants.TILE_SIZE * normalizedX,
            CollisionType.SlopeDownLeft => PhysicsConstants.TILE_SIZE * normalizedX,
            CollisionType.SlopeDownRight => PhysicsConstants.TILE_SIZE * (1 - normalizedX),
            _ => 0
        };
    }

    /// <summary>
    /// Raycast from start to end point, returns the first solid tile hit
    /// </summary>
    public (bool hit, int tileX, int tileY, Vector2 normal) Raycast(Vector2 start, Vector2 end)
    {
        // Bresenham-like line traversal
        Vector2 delta = end - start;
        float length = delta.Length();

        if (length < 0.001f)
            return (false, 0, 0, Vector2.Zero);

        Vector2 direction = delta / length;
        int maxSteps = (int)Math.Ceiling(length / (PhysicsConstants.TILE_SIZE * 0.5f));

        for (int i = 0; i <= maxSteps; i++)
        {
            float t = i / (float)maxSteps;
            Vector2 pos = start + direction * length * t;

            int tileX = (int)Math.Floor(pos.X / PhysicsConstants.TILE_SIZE);
            int tileY = (int)Math.Floor(pos.Y / PhysicsConstants.TILE_SIZE);

            if (IsTileSolid(tileX, tileY))
            {
                // Calculate normal based on which side we hit
                var tileBounds = new AABB2D(
                    tileX * PhysicsConstants.TILE_SIZE,
                    tileY * PhysicsConstants.TILE_SIZE,
                    PhysicsConstants.TILE_SIZE,
                    PhysicsConstants.TILE_SIZE
                );

                Vector2 center = new Vector2(tileBounds.CenterX, tileBounds.CenterY);
                Vector2 normal = (pos - center).Normalized();

                return (true, tileX, tileY, normal);
            }
        }

        return (false, 0, 0, Vector2.Zero);
    }
}