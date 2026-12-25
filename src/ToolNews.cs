using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Tells friends what the tool in your hand is busy with, so that their game can draw it. See FriendTools.
///
/// Sparks and beams that only need "on" or "off" travel with the hands, see ToolEffects. The propulsion cannon and
/// the builder also need to say what they are pointed at, so they send Nitrox's id of that thing, once when it starts
/// and once when it stops. Somebody who joins in the middle of it is told again.
/// </summary>
internal static class ToolNews
{
    /// <summary>What a ToolWork message says. Never change a number: older versions know them.</summary>
    internal enum Work : byte
    {
        Nothing = 0,
        Holding = 1,  // With the propulsion cannon.
        Building = 2, // Or taking apart, with the habitat builder.
    }

    /// <summary>What a ToolShot message says. Never change a number: older versions know them.</summary>
    internal enum Shot : byte
    {
        Propulsion = 1,
        Repulsion = 2,
        Stasis = 3,
        TrailDisc = 4, // See SharedTrail.
        TrailGone = 5,
        HowAreYou = 6, // See DoctorScanner.
        ThisIsHow = 7,
    }

    private const int MaxFailures = 5;
    private const float Pause = 0.2f;         // Between two messages about work.
    private const float StillBuilding = 0.3f; // The builder lets go for a moment between two steps of taking apart.

    private static Work _told;
    private static Guid _toldId, _thingId;
    private static GameObject _thing, _building;
    private static float _buildingUntil, _nextNews;
    private static int _failures;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "BuilderTool", "LateUpdate", typeof(ToolNews), prefix: nameof(Builder_Prefix));
        Hooks.Add(Hooks.Game, "RepulsionCannon", "OnToolUseAnim", typeof(ToolNews), prefix: nameof(Repulsion_Prefix));
        Hooks.Add(Hooks.Game, "StasisRifle", "Fire", typeof(ToolNews), prefix: nameof(Stasis_Prefix));
        PeerEvents.Listen(PeerEvents.ToolWork, WorkReceived);
        PeerEvents.Listen(PeerEvents.ToolShot, ShotReceived);
        HandSync.PeerFound += () => _told = Work.Nothing; // Said again if it is still going on.
    }

    public static void Reset()
    {
        _told = Work.Nothing;
        _toldId = _thingId = default;
        _thing = _building = null;
    }

    public static void Tick()
    {
        if (!HandSync.AnyPeer || Time.time < _nextNews)
        {
            return;
        }
        Work work = Now(out GameObject thing);
        if (!ReferenceEquals(thing, _thing) || (thing && _thingId == default))
        {
            _thing = thing;
            _thingId = thing && NitroxBridge.TryGetId(thing, out Guid id) ? id : default;
            _nextNews = Time.time + Pause; // Something just placed can get its id a moment later.
        }
        if (_thingId == default)
        {
            work = Work.Nothing;
        }
        if (work == _told && (work == Work.Nothing || _thingId == _toldId))
        {
            return;
        }
        _told = work;
        _toldId = _thingId;
        _nextNews = Time.time + Pause;
        ItemId.Pack(_thingId, 0f, out Vector3 position, out Quaternion rotation);
        PeerEvents.Send(PeerEvents.ToolWork, (byte)work, position, rotation);
    }

    private static Work Now(out GameObject thing)
    {
        PlayerTool held = Inventory.main ? Inventory.main.GetHeldTool() : null;
        if (held is PropulsionCannonWeapon weapon && weapon.propulsionCannon.grabbedObject)
        {
            thing = weapon.propulsionCannon.grabbedObject;
            return Work.Holding;
        }
        if (held is BuilderTool && _building && Time.time < _buildingUntil)
        {
            thing = _building;
            return Work.Building;
        }
        thing = null;
        return Work.Nothing;
    }

    // Prefix on BuilderTool.LateUpdate. What the builder works on is only known until its end. For the one in a
    // friend's hand the game would turn off the beams again that FriendTools draws.
    public static bool Builder_Prefix(BuilderTool __instance, Constructable ___constructable)
    {
        if (___constructable)
        {
            _building = ___constructable.gameObject;
            _buildingUntil = Time.time + StillBuilding;
            return true;
        }
        return !FriendTools.IsBuilding(__instance);
    }

    /// <summary>Your propulsion cannon has just shot something away. Not the one on a Prawn Suit.</summary>
    public static void ShotFrom(PropulsionCannon cannon)
    {
        if (Inventory.main && Inventory.main.GetHeldTool() is PropulsionCannonWeapon weapon && weapon.propulsionCannon == cannon)
        {
            Tell(Shot.Propulsion, 1f);
        }
    }

    // Prefix on RepulsionCannon.OnToolUseAnim(GUIHand), which shoots when there is any power left.
    public static void Repulsion_Prefix(EnergyMixin ___energyMixin)
    {
        if (___energyMixin && ___energyMixin.charge > 0f)
        {
            Tell(Shot.Repulsion, 1f);
        }
    }

    // Prefix on StasisRifle.Fire, which also runs when it wasn't charged at all.
    public static void Stasis_Prefix(StasisRifle __instance, float ___chargeAmount)
    {
        if (___chargeAmount > 0f && __instance.energyCost > 0f)
        {
            Tell(Shot.Stasis, Mathf.Lerp(0.3f, 1f, ___chargeAmount / __instance.energyCost)); // As loud as in the game.
        }
    }

    private static void Tell(Shot shot, float strength)
    {
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            PeerEvents.Send(PeerEvents.ToolShot, (byte)shot, new Vector3(strength, 0f, 0f), Quaternion.identity);
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("tool-news", $"Couldn't tell friends that you fired a tool: {e}");
        }
    }

    private static void WorkReceived(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        Guid thing = default;
        var work = (Work)data;
        if (work is Work.Holding or Work.Building && !ItemId.Unpack(position, rotation, out thing, out _))
        {
            work = Work.Nothing;
        }
        FriendTools.Works(sender, work, thing);
    }

    private static void ShotReceived(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        switch ((Shot)data)
        {
            case Shot.Propulsion:
            case Shot.Repulsion:
            case Shot.Stasis:
                FriendTools.Shoots(sender, (Shot)data, Mathf.Clamp01(position.x));
                break;
            case Shot.TrailDisc:
            case Shot.TrailGone:
                SharedTrail.Received(sender, data == (byte)Shot.TrailGone, position, rotation);
                break;
            case Shot.HowAreYou:
                DoctorScanner.Asked(sender, position);
                break;
            case Shot.ThisIsHow:
                DoctorScanner.Answered(sender, position, rotation);
                break;
        }
    }
}
