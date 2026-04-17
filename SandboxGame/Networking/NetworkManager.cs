using Godot;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using SandboxGame.Core;
using SandboxGame.Player;
using SandboxGame.World;

namespace SandboxGame.Networking;

/// <summary>
/// Network packet types for server-client communication
/// </summary>
public enum PacketType : byte
{
    // Connection
    ConnectRequest = 1,
    ConnectAccept = 2,
    Disconnect = 3,

    // Player
    PlayerPosition = 10,
    PlayerVelocity = 11,
    PlayerHealth = 12,
    PlayerAnimation = 13,

    // World
    TileChange = 20,
    ChunkRequest = 21,
    ChunkData = 22,
    WorldSnapshot = 23,

    // Chat
    ChatMessage = 30,

    // Keep-alive
    Ping = 100,
    Pong = 101
}

/// <summary>
/// Network packet structure
/// </summary>
public struct NetworkPacket
{
    public PacketType Type;
    public byte[] Data;
    public long Timestamp;
    public int SenderId;

    public NetworkPacket(PacketType type, byte[] data, int senderId = 0)
    {
        Type = type;
        Data = data;
        Timestamp = DateTime.Now.Ticks;
        SenderId = senderId;
    }
}

/// <summary>
/// Snapshot for interpolation - stores player state at a point in time
/// </summary>
public struct PlayerSnapshot
{
    public Vector2 Position;
    public Vector2 Velocity;
    public float Health;
    public long Timestamp;
}

/// <summary>
/// Server-authoritative network manager.
/// Handles packet sending/receiving and snapshot interpolation.
/// </summary>
public class NetworkManager
{
    // Packet queues
    private readonly ConcurrentQueue<NetworkPacket> _incomingPackets = new();
    private readonly ConcurrentQueue<NetworkPacket> _outgoingPackets = new();

    // Snapshot buffer for interpolation (stores last N snapshots)
    private readonly Dictionary<int, Queue<PlayerSnapshot>> _snapshotBuffers = new();
    private const int SNAPSHOT_BUFFER_SIZE = 20; // ~333ms at 60Hz

    // World reference for tile changes
    private readonly WorldManager _world;

    // Player reference for local player
    private PlayerController? _localPlayer;

    // Network timing
    private long _lastPingTime;
    private const long PING_INTERVAL = 1000; // 1 second

    // Connection state
    public bool IsConnected { get; private set; }
    public bool IsServer { get; private set; }
    public int LocalPlayerId { get; private set; }

    public NetworkManager(WorldManager world)
    {
        _world = world;
    }

    /// <summary>
    /// Start as server
    /// </summary>
    public void StartServer()
    {
        IsServer = true;
        IsConnected = true;
        LocalPlayerId = 0;
        GD.Print("Network: Started as server");
    }

    /// <summary>
    /// Connect to a server (placeholder - actual implementation would use UDP/TCP)
    /// </summary>
    public void ConnectToServer(string address, int port)
    {
        // In a real implementation, this would establish a network connection
        // For now, we simulate single-player with network structure
        IsServer = false;
        IsConnected = true;
        LocalPlayerId = 1;
        GD.Print($"Network: Connecting to {address}:{port} (simulated)");
    }

    /// <summary>
    /// Disconnect from network
    /// </summary>
    public void Disconnect()
    {
        IsConnected = false;
        _outgoingPackets.Clear();
        _incomingPackets.Clear();
        GD.Print("Network: Disconnected");
    }

    /// <summary>
    /// Set the local player reference
    /// </summary>
    public void SetLocalPlayer(PlayerController player)
    {
        _localPlayer = player;
    }

    /// <summary>
    /// Send player position update (called each frame when connected)
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SendPlayerUpdate()
    {
        if (!IsConnected || _localPlayer == null)
            return;

        // Pack position and velocity into bytes
        byte[] data = PackPosition(_localPlayer.Position, _localPlayer.Velocity);
        var packet = new NetworkPacket(PacketType.PlayerPosition, data, LocalPlayerId);
        _outgoingPackets.Enqueue(packet);
    }

    /// <summary>
    /// Send a tile change to the server
    /// </summary>
    public void SendTileChange(int x, int y, TileType oldType, TileType newType)
    {
        if (!IsConnected)
            return;

        byte[] data = PackTileChange(x, y, (ushort)oldType, (ushort)newType);
        var packet = new NetworkPacket(PacketType.TileChange, data, LocalPlayerId);
        _outgoingPackets.Enqueue(packet);
    }

    /// <summary>
    /// Process incoming packets (called each frame)
    /// </summary>
    public void ProcessIncomingPackets()
    {
        while (_incomingPackets.TryDequeue(out var packet))
        {
            HandlePacket(packet);
        }
    }

    /// <summary>
    /// Handle a received packet
    /// </summary>
    private void HandlePacket(NetworkPacket packet)
    {
        switch (packet.Type)
        {
            case PacketType.PlayerPosition:
                HandlePlayerPosition(packet.SenderId, packet.Data, packet.Timestamp);
                break;

            case PacketType.TileChange:
                HandleTileChange(packet.Data);
                break;

            case PacketType.Pong:
                // Update ping/latency
                break;

            case PacketType.WorldSnapshot:
                HandleWorldSnapshot(packet.Data);
                break;
        }
    }

    /// <summary>
    /// Handle player position update from another player
    /// </summary>
    private void HandlePlayerPosition(int playerId, byte[] data, long timestamp)
    {
        UnpackPosition(data, out var position, out var velocity);

        // Add to snapshot buffer for interpolation
        if (!_snapshotBuffers.TryGetValue(playerId, out var buffer))
        {
            buffer = new Queue<PlayerSnapshot>(SNAPSHOT_BUFFER_SIZE);
            _snapshotBuffers[playerId] = buffer;
        }

        var snapshot = new PlayerSnapshot
        {
            Position = position,
            Velocity = velocity,
            Timestamp = timestamp,
            Health = 100 // Would be packed in real implementation
        };

        buffer.Enqueue(snapshot);

        // Keep buffer size limited
        while (buffer.Count > SNAPSHOT_BUFFER_SIZE)
        {
            buffer.Dequeue();
        }
    }

    /// <summary>
    /// Get interpolated position for a remote player
    /// </summary>
    public Vector2 GetInterpolatedPosition(int playerId, long renderTime)
    {
        if (!_snapshotBuffers.TryGetValue(playerId, out var buffer) || buffer.Count < 2)
        {
            return Vector2.Zero;
        }

        // Find the two snapshots to interpolate between
        var snapshots = new List<PlayerSnapshot>(buffer);
        PlayerSnapshot prev = snapshots[0];
        PlayerSnapshot next = snapshots[1];

        for (int i = 0; i < snapshots.Count - 1; i++)
        {
            if (snapshots[i].Timestamp <= renderTime && snapshots[i + 1].Timestamp >= renderTime)
            {
                prev = snapshots[i];
                next = snapshots[i + 1];
                break;
            }
        }

        // Calculate interpolation factor
        long timeDiff = next.Timestamp - prev.Timestamp;
        if (timeDiff <= 0)
            return prev.Position;

        float t = (float)(renderTime - prev.Timestamp) / timeDiff;
        t = Math.Clamp(t, 0f, 1f);

        // Interpolate position
        return prev.Position + (next.Position - prev.Position) * t;
    }

    /// <summary>
    /// Handle tile change from server
    /// </summary>
    private void HandleTileChange(byte[] data)
    {
        UnpackTileChange(data, out int x, out int y, out _, out ushort newType);
        _world.SetTile(x, y, new Tile((TileType)newType));
    }

    /// <summary>
    /// Handle world snapshot (full state update)
    /// </summary>
    private void HandleWorldSnapshot(byte[] data)
    {
        // In a real implementation, this would deserialize and apply the snapshot
        // For now, we just acknowledge receipt
        GD.Print("Network: Received world snapshot");
    }

    /// <summary>
    /// Send ping to measure latency
    /// </summary>
    public void SendPing()
    {
        if (!IsConnected)
            return;

        _lastPingTime = DateTime.Now.Ticks;
        var packet = new NetworkPacket(PacketType.Ping, Array.Empty<byte>(), LocalPlayerId);
        _outgoingPackets.Enqueue(packet);
    }

    /// <summary>
    /// Get outgoing packets (called by network transport layer)
    /// </summary>
    public IEnumerable<NetworkPacket> GetOutgoingPackets()
    {
        while (_outgoingPackets.TryDequeue(out var packet))
        {
            yield return packet;
        }
    }

    /// <summary>
    /// Queue an incoming packet (called by network transport layer)
    /// </summary>
    public void QueueIncomingPacket(NetworkPacket packet)
    {
        _incomingPackets.Enqueue(packet);
    }

    // ==================== Packet Serialization ====================

    /// <summary>
    /// Pack position and velocity into bytes
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte[] PackPosition(Vector2 position, Vector2 velocity)
    {
        // Use a simple binary format: posX(4) posY(4) velX(4) velY(4) = 16 bytes
        byte[] data = new byte[16];
        WriteFloat(data, 0, position.X);
        WriteFloat(data, 4, position.Y);
        WriteFloat(data, 8, velocity.X);
        WriteFloat(data, 12, velocity.Y);
        return data;
    }

    /// <summary>
    /// Unpack position and velocity from bytes
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void UnpackPosition(byte[] data, out Vector2 position, out Vector2 velocity)
    {
        position = new Vector2(ReadFloat(data, 0), ReadFloat(data, 4));
        velocity = new Vector2(ReadFloat(data, 8), ReadFloat(data, 12));
    }

    /// <summary>
    /// Pack tile change into bytes
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte[] PackTileChange(int x, int y, ushort oldType, ushort newType)
    {
        byte[] data = new byte[12];
        WriteInt(data, 0, x);
        WriteInt(data, 4, y);
        WriteUShort(data, 8, oldType);
        WriteUShort(data, 10, newType);
        return data;
    }

    /// <summary>
    /// Unpack tile change from bytes
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void UnpackTileChange(byte[] data, out int x, out int y, out ushort oldType, out ushort newType)
    {
        x = ReadInt(data, 0);
        y = ReadInt(data, 4);
        oldType = ReadUShort(data, 8);
        newType = ReadUShort(data, 10);
    }

    // ==================== Binary Helpers ====================

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteFloat(byte[] data, int offset, float value)
    {
        BitConverter.GetBytes(value).CopyTo(data, offset);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ReadFloat(byte[] data, int offset)
    {
        return BitConverter.ToSingle(data, offset);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteInt(byte[] data, int offset, int value)
    {
        BitConverter.GetBytes(value).CopyTo(data, offset);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadInt(byte[] data, int offset)
    {
        return BitConverter.ToInt32(data, offset);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteUShort(byte[] data, int offset, ushort value)
    {
        BitConverter.GetBytes(value).CopyTo(data, offset);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ushort ReadUShort(byte[] data, int offset)
    {
        return BitConverter.ToUInt16(data, offset);
    }
}