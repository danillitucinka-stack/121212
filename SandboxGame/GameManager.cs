using Godot;
using System;
using SandboxGame.Core;
using SandboxGame.Fluids;
using SandboxGame.Lighting;
using SandboxGame.Networking;
using SandboxGame.Physics;
using SandboxGame.Player;
using SandboxGame.World;

namespace SandboxGame;

/// <summary>
/// Main game manager - the central coordinator for all game systems.
/// This is the primary entry point for the game logic.
/// </summary>
public partial class GameManager : Node
{
    // Core systems
    private WorldManager? _world;
    private PlayerController? _player;
    private LightingSystem? _lighting;
    private FluidSystem? _fluids;
    private NetworkManager? _network;

    // Camera
    private Camera2D? _camera;

    // Game settings
    [Export] public int WorldSeed { get; set; } = 42;
    [Export] public int RenderDistance { get; set; } = 4; // Chunks in each direction

    // Performance tracking
    private int _frameCount;
    private double _fpsTimer;
    private double _lastMinimapUpdate;

    public override void _EnterTree()
    {
        // Initialize core systems
        InitializeWorld();
        InitializePlayer();
        InitializeLighting();
        InitializeFluids();
        InitializeNetworking();

        // Setup camera
        SetupCamera();

        GD.Print("Game initialized successfully!");
        GD.Print($"World: {WorldManager.WORLD_WIDTH}x{WorldManager.WORLD_HEIGHT} tiles");
        GD.Print($"Seed: {WorldSeed}");
    }

    private void InitializeWorld()
    {
        _world = new WorldManager(WorldSeed);
        GD.Print("World manager created");

        // Request initial chunks around spawn
        int spawnX = WorldManager.WORLD_WIDTH / 2;
        int spawnY = WorldManager.SEA_LEVEL;
        _world.RequestChunksAround(spawnX, spawnY, RenderDistance);
    }

    private void InitializePlayer()
    {
        if (_world == null) return;

        _player = new PlayerController(_world);
        GD.Print($"Player spawned at: {_player.Position}");
    }

    private void InitializeLighting()
    {
        if (_world == null) return;

        _lighting = new LightingSystem(_world);
        GD.Print("Lighting system initialized");
    }

    private void InitializeFluids()
    {
        if (_world == null) return;

        _fluids = new FluidSystem(_world, _lighting);
        GD.Print("Fluid system initialized");
    }

    private void InitializeNetworking()
    {
        if (_world == null) return;

        _network = new NetworkManager(_world);
        _network.StartServer(); // Start as single-player server

        if (_player != null)
        {
            _network.SetLocalPlayer(_player);
        }

        GD.Print("Network manager initialized (single-player mode)");
    }

    private void SetupCamera()
    {
        _camera = GetViewport().GetCamera2D();
        if (_camera == null)
        {
            // Create camera if none exists
            _camera = new Camera2D();
            AddChild(_camera);
        }
        _camera.Zoom = new Vector2(3, 3); // Zoom in for pixel-art style
    }

    public override void _Process(double delta)
    {
        if (_world == null || _player == null) return;

        // Handle input
        HandleInput((float)delta);

        // Update player
        _player.UpdatePhysics((float)delta);

        // Update camera to follow player
        if (_camera != null)
        {
            _camera.Position = _player.Position;
        }

        // Request chunk loading around player
        _world.RequestChunksAround(
            (int)_player.Position.X,
            (int)_player.Position.Y,
            RenderDistance
        );

        // Update lighting (less frequently for performance)
        _lighting?.UpdateLighting();

        // Update fluids
        _fluids?.Update();

        // Update networking
        _network?.ProcessIncomingPackets();
        _network?.SendPlayerUpdate();

        // Performance tracking
        TrackPerformance((float)delta);

        // Update minimap periodically
        _lastMinimapUpdate += delta;
        if (_lastMinimapUpdate >= 0.5) // Update every 0.5 seconds
        {
            _lastMinimapUpdate = 0;
            // Minimap update would go here
        }
    }

    private void HandleInput(float delta)
    {
        if (_player == null) return;

        var inputState = new InputState();

        // Movement
        inputState.MoveX = Input.GetAxis("move_left", "move_right");
        inputState.MoveY = Input.GetAxis("move_up", "move_down");

        // Jump
        inputState.JumpPressed = Input.IsActionJustPressed("move_up") ||
                                  Input.IsActionJustPressed("ui_accept");
        inputState.JumpHeld = Input.IsActionPressed("move_up") ||
                               Input.IsActionPressed("ui_accept");

        // Mining/Building
        inputState.MinePressed = Input.IsActionJustPressed("interact");
        inputState.MineHeld = Input.IsActionPressed("interact");
        inputState.BuildPressed = Input.IsActionJustPressed("interact_alt");

        // Get mouse position in world coordinates
        if (_camera != null)
        {
            Vector2 mousePos = GetViewport().GetMousePosition();
            Vector2 worldPos = _camera.GetScreenCenterPosition() +
                              (mousePos - GetViewport().GetVisibleRect().Size / 2) / _camera.Zoom;

            inputState.MineTargetX = (int)Math.Floor(worldPos.X / PhysicsConstants.TILE_SIZE);
            inputState.MineTargetY = (int)Math.Floor(worldPos.Y / PhysicsConstants.TILE_SIZE);
            inputState.BuildTargetX = inputState.MineTargetX;
            inputState.BuildTargetY = inputState.MineTargetY;
        }

        // Hotbar selection
        for (int i = 1; i <= 9; i++)
        {
            if (Input.IsKeyPressed((Key)(Key.Key1 + i - 1)))
            {
                // Would update hotbar selection
            }
        }

        // Process input
        _player.ProcessInput(inputState, delta);
    }

    private void TrackPerformance(float delta)
    {
        _frameCount++;
        _fpsTimer += delta;

        if (_fpsTimer >= 1.0)
        {
            double fps = _frameCount / _fpsTimer;
            // GD.Print($"FPS: {fps:F1} | Loaded Chunks: {_world?.GetLoadedChunks().Count()}");
            _frameCount = 0;
            _fpsTimer = 0;
        }
    }

    /// <summary>
    /// Get the world manager (for debugging/testing)
    /// </summary>
    public WorldManager GetWorld() => _world!;

    /// <summary>
    /// Get the player controller (for debugging/testing)
    /// </summary>
    public PlayerController GetPlayer() => _player!;

    /// <summary>
    /// Save game state
    /// </summary>
    public void SaveGame(string path)
    {
        GD.Print($"Saving game to: {path}");
        // In a real implementation, this would serialize world state
    }

    /// <summary>
    /// Load game state
    /// </summary>
    public void LoadGame(string path)
    {
        GD.Print($"Loading game from: {path}");
        // In a real implementation, this would deserialize world state
    }

    public override void _ExitTree()
    {
        // Clean up
        _world?.Dispose();
        GD.Print("Game cleaned up successfully");
    }
}