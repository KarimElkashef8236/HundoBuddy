using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Everyone aboard notices when something hits the Cyclops, not just one player.
///
/// The game starts the red lights, the siren, the crunch and "creature attack" when the ship takes damage. With Nitrox
/// only one player's game deals that damage: the pilot's, or whoever was last at the helm. The others are sent the new
/// health, which Nitrox applies as damage below zero, and the game ignores that. So your friend could stand in the
/// engine room while a leviathan chewed on the hull, with the lights calm and white.
///
/// The game that deals the damage now tells the others, and they start the same alarm. The alarm only: health, fires
/// and leaks stay Nitrox's business. Players in VR also feel the hit, harder on the side it came from. The game shakes
/// the camera instead, but not in VR, and rightly so.
/// </summary>
internal static class ShipAlarm
{
    private const float LeastBetween = 0.25f;
    private const float Reach = 200f;
    private const int MaxFailures = 5;
    private const byte CollisionFlag = 0x80;

    private static float _nextSend;
    private static int _failures;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "SubFire", "OnTakeDamage", typeof(ShipAlarm), postfix: nameof(OnTakeDamage_Postfix));
        PeerEvents.Listen(PeerEvents.ShipHit, Received);
    }

    // Postfix on SubFire.OnTakeDamage(DamageInfo damageInfo), which has just started the alarm in this game, if any.
    public static void OnTakeDamage_Postfix(SubRoot ___subRoot, DamageInfo __0)
    {
        if (_failures > MaxFailures || __0 == null || !(__0.damage > 0f) || !___subRoot || !___subRoot.isCyclops)
        {
            return;
        }
        bool collision = __0.type == DamageType.Collide;
        if (!collision && __0.type != DamageType.Normal && __0.type != DamageType.Electrical)
        {
            return; // Fire and pressure have alarms of their own, which everyone's game works out by itself.
        }
        try
        {
            Vector3 point = PointOn(___subRoot, __0.position);
            Feel(___subRoot, point, __0.damage, collision);
            if (Plugin.ShareShipAlarm.Value && Time.unscaledTime >= _nextSend)
            {
                _nextSend = Time.unscaledTime + LeastBetween;
                PeerEvents.Send(PeerEvents.ShipHit, Pack(__0.damage, collision), ___subRoot.transform.TransformPoint(point), Quaternion.identity);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!Plugin.ShareShipAlarm.Value)
        {
            return;
        }
        SubRoot ship = Nearest(position);
        if (!ship)
        {
            return;
        }
        Unpack(data, out float damage, out bool collision);
        if (collision)
        {
            ship.BroadcastMessage("OnTakeCollisionDamage", damage, SendMessageOptions.DontRequireReceiver);
        }
        else
        {
            ship.BroadcastMessage("OnTakeCreatureDamage", null, SendMessageOptions.DontRequireReceiver);
        }
        Feel(ship, ship.transform.InverseTransformPoint(position), damage, collision);
    }

    /// <summary>Damage from 1 to 127, and what kind. Whether it hurt a lot or a little is all the alarm needs.</summary>
    internal static byte Pack(float damage, bool collision) =>
        (byte)(Math.Max(1, Math.Min(127, (int)Math.Round(damage))) | (collision ? CollisionFlag : 0));

    internal static void Unpack(byte data, out float damage, out bool collision)
    {
        collision = (data & CollisionFlag) != 0;
        damage = data & ~CollisionFlag;
    }

    /// <summary>Where the hull was hit, in the ship's axes. The middle when the game doesn't say, which it often doesn't.</summary>
    private static Vector3 PointOn(SubRoot ship, Vector3 world)
    {
        Vector3 point = ship.transform.InverseTransformPoint(world);
        return point.sqrMagnitude < 40f * 40f ? point : Vector3.zero;
    }

    /// <summary>The Cyclops that was hit. There can be more than one, and the friend's game knows it by another number.</summary>
    private static SubRoot Nearest(Vector3 position)
    {
        SubRoot mine = Player.main ? Player.main.currentSub : null;
        if (mine && mine.isCyclops && (mine.transform.position - position).sqrMagnitude < 45f * 45f)
        {
            return mine;
        }
        SubRoot best = null;
        float least = Reach * Reach;
        foreach (CyclopsMotorMode ship in UnityEngine.Object.FindObjectsOfType<CyclopsMotorMode>())
        {
            SubRoot sub = ship.GetComponentInParent<SubRoot>();
            float distance = sub ? (sub.transform.position - position).sqrMagnitude : float.MaxValue;
            if (distance < least)
            {
                best = sub;
                least = distance;
            }
        }
        return best;
    }

    private static void Feel(SubRoot ship, Vector3 point, float damage, bool collision)
    {
        if (!Player.main || Player.main.currentSub != ship)
        {
            return;
        }
        Transform view = MainCamera.camera ? MainCamera.camera.transform : null;
        float side = view && point != Vector3.zero ? view.InverseTransformPoint(ship.transform.TransformPoint(point)).x : 0f;
        float strength = Strength(damage, collision);
        float hertz = collision ? 45f : 70f;
        Haptics.Buzz(Haptics.Hand.Left, 0.35f, hertz, side > 1.5f ? strength * 0.5f : strength);
        Haptics.Buzz(Haptics.Hand.Right, 0.35f, hertz, side < -1.5f ? strength * 0.5f : strength);
        Haptics.Buzz(Haptics.Hand.Both, 0.25f, 35f, strength * 0.4f, 0.4f);
    }

    /// <summary>0.35 for a bump, 1 for a bite that takes 80 or more.</summary>
    internal static float Strength(float damage, bool collision) =>
        Mathf.Clamp(0.35f + damage / (collision ? 160f : 120f), 0.35f, 1f);

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("ship-alarm", $"Couldn't tell the others that the Cyclops was hit: {e}");
    }
}
