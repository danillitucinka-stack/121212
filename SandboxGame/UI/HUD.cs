using Godot;
using System;
using SandboxGame.Core;
using SandboxGame.Player;

namespace SandboxGame.UI;

/// <summary>
/// Main HUD (Heads-Up Display) for the game.
/// Displays health, mana, hotbar, and minimap.
/// </summary>
public class HUD : CanvasLayer
{
    // UI Nodes
    private ProgressBar? _healthBar;
    private ProgressBar? _manaBar;
    private Label? _healthText;
    private Label? _manaText;
    private HBoxContainer? _hotbar;
    private TextureRect? _minimap;

    // Player reference
    private PlayerController? _player;

    // Hotbar selection
    private int _selectedSlot = 0;

    // Minimap data
    private Image? _minimapImage;
    private const int MINIMAP_SIZE = 128;
    private const int MINIMAP_TILE_SIZE = 1; // 1 pixel per tile on minimap

    public override void _Ready()
    {
        SetupUI();
        SetupMinimap();
    }

    private void SetupUI()
    {
        // Create root control
        var root = new Control
        {
            LayoutMode = Control.LayoutModeEnum.FullRect,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        AddChild(root);

        // Health bar (top left)
        var healthContainer = new VBoxContainer
        {
            Position = new Vector2(20, 20),
            CustomMinimumSize = new Vector2(200, 60)
        };
        root.AddChild(healthContainer);

        _healthBar = new ProgressBar
        {
            CustomMinimumSize = new Vector2(200, 20),
            MaxValue = 100,
            Value = 100,
            ShowPercentage = false
        };
        _healthBar.AddThemeColorOverride("fill", new Color(0.8f, 0.2f, 0.2f));
        healthContainer.AddChild(_healthBar);

        _healthText = new Label { Text = "100 / 100" };
        healthContainer.AddChild(_healthText);

        // Mana bar
        _manaBar = new ProgressBar
        {
            CustomMinimumSize = new Vector2(200, 20),
            MaxValue = 50,
            Value = 50,
            ShowPercentage = false
        };
        _manaBar.AddThemeColorOverride("fill", new Color(0.2f, 0.4f, 0.8f));
        healthContainer.AddChild(_manaBar);

        _manaText = new Label { Text = "50 / 50" };
        healthContainer.AddChild(_manaText);

        // Hotbar (bottom center)
        _hotbar = new HBoxContainer
        {
            Position = new Vector2(0, 0), // Will be anchored
            AnchorsPreset = Control.LayoutPreset.BottomCenter,
            OffsetBottom = -20,
            CustomMinimumSize = new Vector2(400, 50),
            Alignment = BoxContainer.AlignmentMode.Center,
            Separation = 4
        };
        root.AddChild(_hotbar);

        // Create 10 hotbar slots
        for (int i = 0; i < 10; i++)
        {
            var slot = new TextureRect
            {
                CustomMinimumSize = new Vector2(40, 40),
                ExpandMode = TextureRect.ExpandModeEnum.KeepSize,
                StretchMode = TextureRect.StretchModeEnum.KeepCentered,
                Modulate = i == 0 ? Colors.White : new Color(0.5f, 0.5f, 0.5f, 0.8f)
            };
            slot.SetMeta("slot_index", i);
            _hotbar.AddChild(slot);
        }

        // Minimap (top right)
        var minimapContainer = new Control
        {
            Position = new Vector2(-20, 20),
            AnchorsPreset = Control.LayoutPreset.TopRight,
            OffsetRight = 0,
            CustomMinimumSize = new Vector2(MINIMAP_SIZE + 8, MINIMAP_SIZE + 8)
        };
        root.AddChild(minimapContainer);

        // Minimap background
        var minimapBg = new ColorRect
        {
            Color = new Color(0, 0, 0, 0.5f),
            LayoutMode = Control.LayoutModeEnum.FullRect
        };
        minimapContainer.AddChild(minimapBg);

        _minimap = new TextureRect
        {
            Position = new Vector2(4, 4),
            CustomMinimumSize = new Vector2(MINIMAP_SIZE, MINIMAP_SIZE),
            ExpandMode = TextureRect.ExpandModeEnum.FitWidth,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        };
        minimapContainer.AddChild(_minimap);
    }

    private void SetupMinimap()
    {
        // Create minimap image
        _minimapImage = Image.Create(MINIMAP_SIZE, MINIMAP_SIZE, false, Image.Format.Rgba8);
        _minimapImage.Fill(Colors.Transparent);

        var texture = ImageTexture.CreateFromImage(_minimapImage);
        if (_minimap != null)
        {
            _minimap.Texture = texture;
        }
    }

    /// <summary>
    /// Set the player reference for HUD updates
    /// </summary>
    public void SetPlayer(PlayerController player)
    {
        _player = player;
        UpdateHealthMana();
    }

    /// <summary>
    /// Update health and mana display
    /// </summary>
    public void UpdateHealthMana()
    {
        if (_player == null || _healthBar == null || _manaBar == null)
            return;

        _healthBar.Value = _player.Health;
        _healthBar.MaxValue = _player.MaxHealth;
        _healthText.Text = $"{(int)_player.Health} / {(int)_player.MaxHealth}";

        _manaBar.Value = _player.Mana;
        _manaBar.MaxValue = _player.MaxMana;
        _manaText.Text = $"{(int)_player.Mana} / {(int)_player.MaxMana}";
    }

    /// <summary>
    /// Update hotbar display
    /// </summary>
    public void UpdateHotbar(Inventory inventory)
    {
        if (_hotbar == null)
            return;

        int slotIndex = 0;
        foreach (var slot in inventory.GetHotbarSlots())
        {
            if (slotIndex >= _hotbar.GetChildCount())
                break;

            var slotNode = _hotbar.GetChild(slotIndex) as TextureRect;
            if (slotNode == null)
                continue;

            // Update slot appearance
            if (!slot.IsEmpty)
            {
                // In a real implementation, we'd load the actual item texture
                var def = ItemDatabase.GetDefinition(slot.ItemType);
                slotNode.Modulate = def != null ? TileDatabase.GetDefinition(slot.ItemType).Color : Colors.White;
            }
            else
            {
                slotNode.Modulate = new Color(0.3f, 0.3f, 0.3f, 0.5f);
            }

            // Highlight selected slot
            if (slotIndex == _selectedSlot)
            {
                slotNode.Modulate = slotNode.Modulate.Lightened(0.3f);
            }

            slotIndex++;
        }
    }

    /// <summary>
    /// Set the selected hotbar slot
    /// </summary>
    public void SetSelectedSlot(int slot)
    {
        _selectedSlot = Math.Clamp(slot, 0, 9);
    }

    /// <summary>
    /// Update minimap with current world state
    /// </summary>
    public void UpdateMinimap(World.WorldManager world, int playerTileX, int playerTileY)
    {
        if (_minimapImage == null || world == null)
            return;

        // Center minimap on player
        int startX = playerTileX - MINIMAP_SIZE / 2;
        int startY = playerTileY - MINIMAP_SIZE / 2;

        for (int y = 0; y < MINIMAP_SIZE; y++)
        {
            for (int x = 0; x < MINIMAP_SIZE; x++)
            {
                int worldX = startX + x;
                int worldY = startY + y;

                if (worldX < 0 || worldX >= World.WorldManager.WORLD_WIDTH ||
                    worldY < 0 || worldY >= World.WorldManager.WORLD_HEIGHT)
                {
                    _minimapImage.SetPixel(x, y, Colors.Black);
                    continue;
                }

                var tile = world.GetTile(worldX, worldY);
                Color color = GetTileColor(tile.Type);

                // Highlight player position
                if (worldX == playerTileX && worldY == playerTileY)
                {
                    color = Colors.Yellow;
                }

                _minimapImage.SetPixel(x, y, color);
            }
        }

        // Update texture
        if (_minimap?.Texture is ImageTexture imageTexture)
        {
            imageTexture.Update(_minimapImage);
        }
    }

    /// <summary>
    /// Get color for a tile type on minimap
    /// </summary>
    private static Color GetTileColor(TileType type)
    {
        return type switch
        {
            TileType.Air => Colors.Transparent,
            TileType.Water => new Color(0.1f, 0.3f, 0.8f, 0.6f),
            TileType.Lava => new Color(0.8f, 0.2f, 0f, 0.8f),
            TileType.Grass => new Color(0.2f, 0.6f, 0.1f),
            TileType.Dirt => new Color(0.39f, 0.26f, 0.13f),
            TileType.Stone => new Color(0.5f, 0.5f, 0.5f),
            TileType.Sand => new Color(0.76f, 0.7f, 0.5f),
            TileType.Wood => new Color(0.4f, 0.27f, 0.13f),
            TileType.Leaves => new Color(0.13f, 0.55f, 0.13f),
            TileType.Snow => new Color(0.98f, 0.98f, 1f),
            TileType.Ice => new Color(0.6f, 0.8f, 1f),
            TileType.Coal => new Color(0.15f, 0.15f, 0.15f),
            TileType.Iron => new Color(0.7f, 0.5f, 0.4f),
            TileType.Gold => new Color(1f, 0.85f, 0f),
            TileType.Diamond => new Color(0.2f, 0.9f, 1f),
            TileType.Bedrock => new Color(0.1f, 0.1f, 0.1f),
            _ => new Color(0.5f, 0.5f, 0.5f)
        };
    }

    /// <summary>
    /// Show a message on screen (e.g., achievements, notifications)
    /// </summary>
    public void ShowMessage(string message, float duration = 3f)
    {
        // In a real implementation, this would create a temporary label
        GD.Print($"[HUD Message] {message}");
    }

    public override void _Process(double delta)
    {
        UpdateHealthMana();
    }
}