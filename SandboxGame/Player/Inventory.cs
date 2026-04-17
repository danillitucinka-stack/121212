using Godot;
using System;
using System.Collections.Generic;
using SandboxGame.Core;

namespace SandboxGame.Player;

/// <summary>
/// Represents a single inventory slot
/// </summary>
public class InventorySlot
{
    public TileType ItemType { get; set; }
    public int Count { get; set; }
    public int MaxStack { get; set; } = 999;

    public bool IsEmpty => Count <= 0 || ItemType == TileType.Air;

    public InventorySlot()
    {
        ItemType = TileType.Air;
        Count = 0;
    }

    public InventorySlot(TileType type, int count = 1)
    {
        ItemType = type;
        Count = count;
    }

    /// <summary>
    /// Try to add items to this slot
    /// Returns the number of items that couldn't fit
    /// </summary>
    public int TryAdd(TileType type, int amount)
    {
        if (IsEmpty)
        {
            ItemType = type;
            Count = Math.Min(amount, MaxStack);
            return Math.Max(0, amount - MaxStack);
        }

        if (ItemType != type)
            return amount;

        int space = MaxStack - Count;
        int toAdd = Math.Min(amount, space);
        Count += toAdd;
        return amount - toAdd;
    }

    /// <summary>
    /// Try to remove items from this slot
    /// Returns true if successful
    /// </summary>
    public bool TryRemove(int amount)
    {
        if (Count >= amount)
        {
            Count -= amount;
            if (Count <= 0)
            {
                ItemType = TileType.Air;
                Count = 0;
            }
            return true;
        }
        return false;
    }

    public void Clear()
    {
        ItemType = TileType.Air;
        Count = 0;
    }
}

/// <summary>
/// Player inventory with 50 slots
/// </summary>
public class Inventory
{
    private readonly InventorySlot[] _slots;
    public int SlotCount => _slots.Length;

    public Inventory(int slotCount = 50)
    {
        _slots = new InventorySlot[slotCount];
        for (int i = 0; i < slotCount; i++)
        {
            _slots[i] = new InventorySlot();
        }
    }

    /// <summary>
    /// Add items to inventory
    /// Returns the number of items that couldn't be added
    /// </summary>
    public int AddItem(TileType type, int amount = 1)
    {
        int remaining = amount;

        // First try to stack with existing items
        foreach (var slot in _slots)
        {
            if (remaining <= 0) break;
            if (slot.ItemType == type)
            {
                remaining = slot.TryAdd(type, remaining);
            }
        }

        // Then try empty slots
        if (remaining > 0)
        {
            foreach (var slot in _slots)
            {
                if (remaining <= 0) break;
                if (slot.IsEmpty)
                {
                    remaining = slot.TryAdd(type, remaining);
                }
            }
        }

        return remaining;
    }

    /// <summary>
    /// Remove items from inventory
    /// Returns true if successful
    /// </summary>
    public bool RemoveItem(TileType type, int amount = 1)
    {
        int remaining = amount;

        foreach (var slot in _slots)
        {
            if (remaining <= 0) break;
            if (slot.ItemType == type)
            {
                if (slot.Count >= remaining)
                {
                    slot.TryRemove(remaining);
                    remaining = 0;
                }
                else
                {
                    remaining -= slot.Count;
                    slot.Clear();
                }
            }
        }

        return remaining <= 0;
    }

    /// <summary>
    /// Check if inventory has an item
    /// </summary>
    public bool HasItem(TileType type, int amount = 1)
    {
        int total = 0;
        foreach (var slot in _slots)
        {
            if (slot.ItemType == type)
            {
                total += slot.Count;
                if (total >= amount) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Get the count of a specific item
    /// </summary>
    public int GetCount(TileType type)
    {
        int total = 0;
        foreach (var slot in _slots)
        {
            if (slot.ItemType == type)
            {
                total += slot.Count;
            }
        }
        return total;
    }

    /// <summary>
    /// Get a slot by index
    /// </summary>
    public InventorySlot? GetSlot(int index)
    {
        if (index >= 0 && index < _slots.Length)
            return _slots[index];
        return null;
    }

    /// <summary>
    /// Set a slot's contents
    /// </summary>
    public void SetSlot(int index, TileType type, int count)
    {
        if (index >= 0 && index < _slots.Length)
        {
            _slots[index].ItemType = type;
            _slots[index].Count = count;
        }
    }

    /// <summary>
    /// Swap two slots
    /// </summary>
    public void SwapSlots(int index1, int index2)
    {
        if (index1 >= 0 && index1 < _slots.Length &&
            index2 >= 0 && index2 < _slots.Length)
        {
            var temp = new InventorySlot(_slots[index1].ItemType, _slots[index1].Count);
            _slots[index1].ItemType = _slots[index2].ItemType;
            _slots[index1].Count = _slots[index2].Count;
            _slots[index2].ItemType = temp.ItemType;
            _slots[index2].Count = temp.Count;
        }
    }

    /// <summary>
    /// Clear all slots
    /// </summary>
    public void Clear()
    {
        foreach (var slot in _slots)
        {
            slot.Clear();
        }
    }

    /// <summary>
    /// Get the first 10 slots (hotbar)
    /// </summary>
    public IEnumerable<InventorySlot> GetHotbarSlots()
    {
        for (int i = 0; i < Math.Min(10, _slots.Length); i++)
        {
            yield return _slots[i];
        }
    }

    /// <summary>
    /// Get all slots
    /// </summary>
    public IEnumerable<InventorySlot> GetAllSlots()
    {
        foreach (var slot in _slots)
        {
            yield return slot;
        }
    }
}

/// <summary>
/// Item database with item properties
/// </summary>
public static class ItemDatabase
{
    private static readonly Dictionary<TileType, ItemDefinition> _items = new();

    static ItemDatabase()
    {
        // Initialize item definitions
        _items[TileType.Dirt] = new ItemDefinition("Dirt", GetTextureRect("dirt"), ItemType.Block);
        _items[TileType.Grass] = new ItemDefinition("Grass", GetTextureRect("grass"), ItemType.Block);
        _items[TileType.Stone] = new ItemDefinition("Stone", GetTextureRect("stone"), ItemType.Block);
        _items[TileType.Sand] = new ItemDefinition("Sand", GetTextureRect("sand"), ItemType.Block);
        _items[TileType.Wood] = new ItemDefinition("Wood", GetTextureRect("wood"), ItemType.Block);
        _items[TileType.Leaves] = new ItemDefinition("Leaves", GetTextureRect("leaves"), ItemType.Block);
        _items[TileType.Coal] = new ItemDefinition("Coal", GetTextureRect("coal"), ItemType.Block);
        _items[TileType.Iron] = new ItemDefinition("Iron Ore", GetTextureRect("iron"), ItemType.Block);
        _items[TileType.Gold] = new ItemDefinition("Gold Ore", GetTextureRect("gold"), ItemType.Block);
        _items[TileType.Diamond] = new ItemDefinition("Diamond", GetTextureRect("diamond"), ItemType.Block);
        _items[TileType.Torch] = new ItemDefinition("Torch", GetTextureRect("torch"), ItemType.Tool);
        _items[TileType.Brick] = new ItemDefinition("Brick", GetTextureRect("brick"), ItemType.Block);
        _items[TileType.Snow] = new ItemDefinition("Snow", GetTextureRect("snow"), ItemType.Block);
        _items[TileType.Ice] = new ItemDefinition("Ice", GetTextureRect("ice"), ItemType.Block);
        _items[TileType.Clay] = new ItemDefinition("Clay", GetTextureRect("clay"), ItemType.Block);
        _items[TileType.Gravel] = new ItemDefinition("Gravel", GetTextureRect("gravel"), ItemType.Block);
    }

    private static Rect2 GetTextureRect(string name)
    {
        // Placeholder - in real implementation, this would load actual textures
        return new Rect2(0, 0, 16, 16);
    }

    public static ItemDefinition? GetDefinition(TileType type)
    {
        return _items.TryGetValue(type, out var def) ? def : null;
    }

    public static bool IsPlaceable(TileType type)
    {
        return _items.TryGetValue(type, out var def) && def.Type == ItemType.Block;
    }
}

/// <summary>
/// Item type classification
/// </summary>
public enum ItemType
{
    Block,
    Tool,
    Weapon,
    Consumable,
    Material
}

/// <summary>
/// Definition for an item
/// </summary>
public readonly struct ItemDefinition
{
    public readonly string Name;
    public readonly Rect2 TextureRect;
    public readonly ItemType Type;

    public ItemDefinition(string name, Rect2 textureRect, ItemType type)
    {
        Name = name;
        TextureRect = textureRect;
        Type = type;
    }
}