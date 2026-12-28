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

    // Since 0.7.0. 0x40 is the mail.
    public const byte Hang = 0x50; // A friend hangs on to a vehicle, a hull or a creature, or lets go.
    public const byte HangPlace = 0x51; // Where they hang, in the axes of what they hold.
    public const byte Ski = 0x52; // The Prawn Suit on the rope behind the ship.
    public const byte WheelAsk = 0x53; // May I have the wheel?
    public const byte SpeedLever = 0x54; // The lever at the helm.
    public const byte SonarWave = 0x55; // A ping on the small map.
    public const byte Bunk = 0x56; // Whose bed is whose.
    public const byte HatchWheel = 0x57; // The wheel of the dive hatch.
    public const byte Welcome = 0x58; // Hello and good night.
    public const byte CockpitKey = 0x59; // A button on the dashboard.
    public const byte SteelFist = 0x5A; // Two Prawn Suits, knuckle to knuckle.
    public const byte Give = 0x5B; // Something held out to a friend.
    public const byte Medic = 0x5C; // First aid for a friend.
    public const byte Cheers = 0x5D; // Two bottles or cups meet.
    public const byte Meal = 0x5E; // Somebody eats or drinks.
    public const byte SecondTorch = 0x5F; // A torch in the other hand or on the shoulder.
    public const byte Blades = 0x60; // Two knives meet.
    public const byte Weld = 0x61; // Two repair tools on one thing.
    public const byte Blackout = 0x62; // Out of air, and being pulled out.
    public const byte HeadsetOff = 0x63; // Somebody took the headset off.
    public const byte ReaperHold = 0x64; // A Reaper has a friend.
    public const byte Voice = 0x65; // Finding each other for talking.
    public const byte FriendView = 0x66; // Somebody looks through your eyes.
    public const byte Shove = 0x67; // A push with the repulsion cannon.
    public const byte Foam = 0x68; // Foam on the mask.
    public const byte PdaCard = 0x69; // What the PDA shows.
    public const byte Radio = 0x6A; // The ship's radio.
    public const byte HullDock = 0x6B; // A vehicle on the hull.
    public const byte ShipPet = 0x6C; // Eggs, food and calls.
    public const byte BoardGame = 0x6D; // A move at the table.
    public const byte LaunchVote = 0x6E; // Leaving together.
    public const byte TennisTable = 0x6F; // The table tennis table and who plays.
    public const byte TennisHit = 0x70; // The ball leaves a bat.
    public const byte TennisSpin = 0x71; // Somebody asks for something: a pause, the ball, another call.
    public const byte TennisBall = 0x72; // The end of a rally, and why.
    public const byte TennisScore = 0x73; // What is decided between the rallies.
    public const byte TennisClock = 0x74; // A sign of life every two seconds.
    public const byte TennisBat = 0x75; // Not used. Bats go with the movements, see TennisWire.

    // Since 0.8.0. See PoolCodec for what is in them.
    public const byte PoolTable = 0x76; // The pool table and who plays.
    public const byte PoolStrike = 0x77; // A cue meets the ball.
    public const byte PoolAct = 0x78; // Everything else that somebody does or asks for.
    public const byte PoolBeat = 0x79; // How the match stands, every two seconds and after each change.
    public const byte PoolTouches = 0x7A; // The tip has met the ball again: a push or a double hit.
    public const byte PoolSeen = 0x7B; // Strikes and touches once more, for somebody who only looks on.

    // Since 1.0.0.
    public const byte Throw = 0x7C; // Something flies from hand to hand.
    public const byte TennisSeen = 0x7D; // The table tennis ball once more, for somebody who only looks on.
    public const byte FriendHold = 0x7E; // A hand has hold of a friend in the water.
    public const byte TableHand = 0x7F; // The bat or the cue changes hands.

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
