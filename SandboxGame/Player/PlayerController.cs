using Godot;
using System;
using System.Runtime.CompilerServices;
using SandboxGame.Core;
using SandboxGame.Physics;
using SandboxGame.World;

namespace SandboxGame.Player;

/// <summary>
/// Player entity with movement, physics, and interaction
/// </summary>
public class PlayerController
{
    // Position in world pixels
    public Vector2 Position { get; set; }

    // Velocity in pixels per second
    public Vector2 Velocity { get; private set; }

    // Player dimensions (in pixels)
    public const float WIDTH = 12f;
    public const float HEIGHT = 24f;

    // Player bounds for collision
    public AABB2D Bounds => new AABB2D(
        Position.X - WIDTH / 2,
        Position.Y - HEIGHT / 2,
        WIDTH,
        HEIGHT
    );

    // Health and mana
    public float Health { get; set; } = 100f;
    public float MaxHealth { get; set; } = 100f;
    public float Mana { get; set; } = 50f;
    public float MaxMana { get; set; } = 50f;

    // Movement state
    private bool _isGrounded;
    private bool _jumpHeld;
    private float _jumpHoldTimer;
    private float _facingDirection = 1f; // 1 = right, -1 = left

    // Systems
    private readonly CollisionEngine _collision;
    private readonly WorldManager _world;
    private readonly Inventory _inventory;

    // Mining state
    private bool _mining;
    private int _miningTileX;
    private int _miningTileY;
    private float _miningProgress;

    // Slope handling
    private bool _onSlope;
    private float _slopeAngle;

    // Input tracking for slope movement
    private float _currentInputX;

    public PlayerController(WorldManager world)
    {
        _world = world;
        _collision = new CollisionEngine(world);
        _inventory = new Inventory(50);

        // Find spawn position (first air tile from top at center of world)
        int spawnX = WorldManager.WORLD_WIDTH / 2;
        int spawnY = 0;
        while (spawnY < WorldManager.WORLD_HEIGHT && _world.IsTileSolid(spawnX, spawnY))
        {
            spawnY++;
        }
        // Go up a bit to be above ground
        spawnY = Math.Max(0, spawnY - 3);

        Position = new Vector2(
            spawnX * PhysicsConstants.TILE_SIZE + PhysicsConstants.TILE_SIZE / 2f,
            spawnY * PhysicsConstants.TILE_SIZE
        );
    }

    /// <summary>
    /// Process input and update player state
    /// </summary>
    public void ProcessInput(InputState input, float delta)
    {
        _currentInputX = input.MoveX;

        // Horizontal movement with acceleration
        float targetSpeed = input.MoveX * PhysicsConstants.MOVE_MAX_SPEED;

        if (input.MoveX != 0)
        {
            float accel = PhysicsConstants.MOVE_ACCELERATION;
            if (_isGrounded) accel *= 1.5f; // Better traction on ground

            if (Math.Abs(Velocity.X) < Math.Abs(targetSpeed))
            {
                Velocity = Velocity with { X = Velocity.X + Math.Sign(targetSpeed - Velocity.X) * accel * delta };
            }
            else
            {
                Velocity = Velocity with { X = Velocity.X + Math.Sign(targetSpeed - Velocity.X) * PhysicsConstants.MOVE_DECELERATION * delta };
            }

            _facingDirection = Math.Sign(input.MoveX);
        }
        else
        {
            // Decelerate when no input
            float decel = _isGrounded ? PhysicsConstants.MOVE_DECELERATION : PhysicsConstants.MOVE_DECELERATION * 0.5f;
            if (Math.Abs(Velocity.X) > 1f)
            {
                Velocity = Velocity with { X = Velocity.X + Math.Sign(-Velocity.X) * decel * delta };
            }
            else
            {
                Velocity = Velocity with { X = 0 };
            }
        }

        // Clamp horizontal speed
        Velocity = Velocity with { X = Math.Clamp(Velocity.X, -PhysicsConstants.MOVE_MAX_SPEED, PhysicsConstants.MOVE_MAX_SPEED) };

        // Jump
        if (input.JumpPressed && _isGrounded && !_jumpHeld)
        {
            Velocity = Velocity with { Y = PhysicsConstants.JUMP_VELOCITY };
            _jumpHeld = true;
            _jumpHoldTimer = 0f;
            _isGrounded = false;
        }

        // Variable jump height - continue applying upward force while holding
        if (input.JumpHeld && _jumpHeld && _jumpHoldTimer < PhysicsConstants.JUMP_HOLD_TIME && Velocity.Y < 0)
        {
            Velocity = Velocity with { Y = Velocity.Y - PhysicsConstants.JUMP_HOLD_FORCE * delta };
            _jumpHoldTimer += delta;
        }

        if (!input.JumpHeld)
        {
            _jumpHeld = false;
        }

        // Mining/Building
        if (input.MinePressed)
        {
            _mining = true;
            _miningTileX = input.MineTargetX;
            _miningTileY = input.MineTargetY;
            _miningProgress = 0f;
        }
        else if (input.BuildPressed)
        {
            TryPlaceBlock(input.BuildTargetX, input.BuildTargetY, input.SelectedTileType);
        }

        if (_mining && input.MineHeld)
        {
            TryMineBlock(_miningTileX, _miningTileY, delta);
        }
        else
        {
            _mining = false;
            _miningProgress = 0f;
        }
    }

    /// <summary>
    /// Update physics
    /// </summary>
    public void UpdatePhysics(float delta)
    {
        var bounds = Bounds;
        Vector2 velocity = Velocity;

        var collision = _collision.MoveAndCollide(ref bounds, ref velocity, delta);

        _isGrounded = collision.OnGround;
        _onSlope = collision.OnSlope;
        _slopeAngle = collision.SlopeAngle;

        // Handle slope movement
        if (_onSlope && _currentInputX != 0)
        {
            // On slopes, convert some horizontal movement to vertical
            float slopeFactor = MathF.Tan(MathF.PI * _slopeAngle / 180f);
            velocity.Y = -Math.Abs(velocity.X) * slopeFactor * Math.Sign(_currentInputX);
        }

        Position = new Vector2(bounds.CenterX, bounds.CenterY);
        Velocity = velocity;
    }

    /// <summary>
    /// Try to mine a block at the specified position
    /// </summary>
    private void TryMineBlock(int tileX, int tileY, float delta)
    {
        // Check distance
        float playerCenterX = Position.X;
        float playerCenterY = Position.Y;
        float tileCenterX = tileX * PhysicsConstants.TILE_SIZE + PhysicsConstants.TILE_SIZE / 2f;
        float tileCenterY = tileY * PhysicsConstants.TILE_SIZE + PhysicsConstants.TILE_SIZE / 2f;

        float distance = MathF.Sqrt(
            (playerCenterX - tileCenterX) * (playerCenterX - tileCenterX) +
            (playerCenterY - tileCenterY) * (playerCenterY - tileCenterY)
        );
        float maxDistance = 5 * PhysicsConstants.TILE_SIZE;

        if (distance > maxDistance)
            return;

        // Get tile definition
        var tile = _world.GetTile(tileX, tileY);
        var def = TileDatabase.GetDefinition(tile.Type);

        // Can't mine air or bedrock
        if (tile.Type == TileType.Air || tile.Type == TileType.Bedrock)
            return;

        // Calculate mining speed based on tool (simplified - just use hardness)
        float miningSpeed = 1f / Math.Max(def.Hardness, 0.1f);

        _miningProgress += delta * miningSpeed;

        if (_miningProgress >= 1f)
        {
            // Block broken
            _world.SetTile(tileX, tileY, Tile.Air);

            // Add drop to inventory
            if (def.DropType != TileType.Air)
            {
                _inventory.AddItem(def.DropType, def.DropCount);
            }

            _mining = false;
            _miningProgress = 0f;
        }
    }

    /// <summary>
    /// Try to place a block at the specified position
    /// </summary>
    private void TryPlaceBlock(int tileX, int tileY, TileType tileType)
    {
        // Check distance
        float playerCenterX = Position.X;
        float playerCenterY = Position.Y;
        float tileCenterX = tileX * PhysicsConstants.TILE_SIZE + PhysicsConstants.TILE_SIZE / 2f;
        float tileCenterY = tileY * PhysicsConstants.TILE_SIZE + PhysicsConstants.TILE_SIZE / 2f;

        float distance = MathF.Sqrt(
            (playerCenterX - tileCenterX) * (playerCenterX - tileCenterX) +
            (playerCenterY - tileCenterY) * (playerCenterY - tileCenterY)
        );
        float maxDistance = 5 * PhysicsConstants.TILE_SIZE;

        if (distance > maxDistance)
            return;

        // Can't place on existing solid block
        var existingTile = _world.GetTile(tileX, tileY);
        if (TileDatabase.IsSolid(existingTile.Type))
            return;

        // Check if player is in the way
        var playerBounds = Bounds;
        var tileBounds = new AABB2D(
            tileX * PhysicsConstants.TILE_SIZE,
            tileY * PhysicsConstants.TILE_SIZE,
            PhysicsConstants.TILE_SIZE,
            PhysicsConstants.TILE_SIZE
        );

        if (playerBounds.Overlaps(tileBounds))
            return;

        // Remove item from inventory
        if (_inventory.RemoveItem(tileType, 1))
        {
            _world.SetTile(tileX, tileY, new Tile(tileType));
        }
    }

    /// <summary>
    /// Get the inventory
    /// </summary>
    public Inventory GetInventory() => _inventory;

    /// <summary>
    /// Take damage
    /// </summary>
    public void TakeDamage(float damage)
    {
        Health = Math.Max(0, Health - damage);
    }

    /// <summary>
    /// Heal the player
    /// </summary>
    public void Heal(float amount)
    {
        Health = Math.Min(MaxHealth, Health + amount);
    }

    /// <summary>
    /// Check if player is alive
    /// </summary>
    public bool IsAlive() => Health > 0;

    /// <summary>
    /// Get facing direction (-1 = left, 1 = right)
    /// </summary>
    public float GetFacingDirection() => _facingDirection;

    /// <summary>
    /// Check if player is grounded
    /// </summary>
    public bool IsGrounded() => _isGrounded;
}

/// <summary>
/// Input state for the player
/// </summary>
public struct InputState
{
    public float MoveX;
    public float MoveY;
    public bool JumpPressed;
    public bool JumpHeld;
    public bool MinePressed;
    public bool MineHeld;
    public int MineTargetX;
    public int MineTargetY;
    public bool BuildPressed;
    public int BuildTargetX;
    public int BuildTargetY;
    public TileType SelectedTileType;
}