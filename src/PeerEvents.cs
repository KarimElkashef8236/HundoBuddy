using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// One-off messages between HundoBuddy players, such as "our hands touched" or "look here".
///
/// They travel like the handshake: as an ItemPosition packet with a tagged id, which the unmodified server passes
/// on reliably to the other players. A game without HundoBuddy, or with one too old to know a type, ignores it.
/// Like the handshake, this trusts the other players.
/// </summary>
internal static class PeerEvents
{
    public const byte Touch = 0x20;
    public const byte Marker = 0x21;
    public const byte Door = 0x22;
    public const byte ShipHit = 0x23;
    public const byte AbandonShip = 0x24;
    public const byte EngineHeat = 0x26;
    public const byte Bite = 0x28;
    public const byte WheelHands = 0x2A;
    public const byte ShipDoor = 0x2D;
    public const byte Knock = 0x2E;
    public const byte Cruise = 0x2F;
    public const byte Creak = 0x31;
    public const byte LightMood = 0x32;
    public const byte InBed = 0x33;
    public const byte SeaMark = 0x34;
    public const byte LookoutLamp = 0x35;
    public const byte Carried = 0x36;
    public const byte Keeper = 0x37;
    public const byte GlideMotor = 0x38;
    public const byte Tow = 0x39;
    public const byte ToolWork = 0x3A;
    public const byte ToolShot = 0x3B;
    public const byte TankAir = 0x3C;
    public const byte VehicleWork = 0x3D;
    public const byte VehicleHit = 0x3E;
    public const byte WorldState = 0x3F;

    /// <param name="sender">The player it came from.</param>
    /// <param name="data">One byte with a meaning of the event's own.</param>
    public delegate void Handler(ushort sender, byte data, Vector3 position, Quaternion rotation);

    private static readonly Dictionary<byte, Handler> Handlers = new();
    private static readonly Dictionary<byte, int> Failures = new();
    private const int MaxFailures = 5;

    /// <summary>Sets who handles a type of event. Called once per type, at startup.</summary>
    public static void Listen(byte type, Handler handler) => Handlers[type] = handler;

    /// <summary>Tells every other player. False when nothing was sent: not in a session, or alone with HundoBuddy.</summary>
    public static bool Send(byte type, byte data, Vector3 position, Quaternion rotation)
    {
        if (!HandSync.AnyPeer || !NitroxBridge.InSession(out ushort me))
        {
            return false;
        }
        return NitroxBridge.SendEvent(HandCodec.EncodeEvent(type, me, data), position, rotation);
    }

    /// <summary>True when the packet was one of these events, so Nitrox has nothing to do with it.</summary>
    internal static bool Receive(object packet, byte[] id)
    {
        if (!HandCodec.TryDecodeEvent(id, out byte type, out ushort sender, out byte data))
        {
            return false;
        }
        if (!Handlers.TryGetValue(type, out Handler handler) || !NitroxBridge.InSession(out ushort me) || sender == me
            || (Failures.TryGetValue(type, out int failed) && failed > MaxFailures))
        {
            return true;
        }
        try
        {
            NitroxBridge.ReadEvent(packet, out Vector3 position, out Quaternion rotation);
            if (IsFinite(position.x + position.y + position.z) && IsFinite(rotation.x + rotation.y + rotation.z + rotation.w))
            {
                handler(sender, data, position, rotation);
            }
        }
        catch (Exception e)
        {
            Failures[type] = failed + 1;
            Plugin.LogOnce("event-" + type, $"Handling a message from another player's HundoBuddy failed: {e}");
        }
        return true;
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
