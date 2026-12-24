using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Creatures that bite the Cyclops hurt it, whoever's game moves them.
///
/// With Nitrox one player's game moves a creature, and one player's game deals the damage to the ship: that of whoever was
/// last at the helm. When those are two different players, a bite is lost. The game that moves the creature sees it bite,
/// but isn't allowed to hurt the ship. The game that may hurt the ship isn't told what the creature is after, so there it
/// never bites. Nitrox does tell it for the big leviathans. But crabsquids and ampeels, the other creatures that go for the
/// ship, could chew on it for as long as they liked.
///
/// Now the game that sees the bite tells the others, and the one that decides about the ship deals the damage, as if the
/// creature had bitten there. Nitrox then shares the ship's health as always. The leviathans are left out, so
/// their bites don't count twice.
/// </summary>
internal static class ShipBites
{
    /// <summary>The quickest of these creatures bites every two seconds, and messages don't arrive perfectly in time.</summary>
    private const float LeastBetween = 1.2f;

    private const byte ElectricFlag = 0x80;
    private const int ShipBytes = 5;

    private static readonly ShipSystems.Faults Sending = new("bite-send",
        "Couldn't tell the others that a creature bit the Cyclops, so the bite doesn't count");
    private static readonly Dictionary<Guid, float> LastBites = new();

    private static ConfigEntry<bool> _countEveryBite;

    public static void Bind(ConfigFile config)
    {
        _countEveryBite = config.Bind("Cyclops", "CountEveryBite", true,
            "Crabsquids and ampeels hurt the Cyclops whoever's game moves them. Without this, many of their bites do nothing in multiplayer. "
            + "Both players need it on.");
    }

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "AttackCyclops", "OnMeleeAttack", typeof(ShipBites), postfix: nameof(OnMeleeAttack_Postfix));
        PeerEvents.Listen(PeerEvents.Bite, Received);
    }

    public static void Reset() => LastBites.Clear();

    // Postfix on AttackCyclops.OnMeleeAttack(GameObject target). A creature gets this message after each bite, also when the
    // bite wasn't allowed to do anything.
    public static void OnMeleeAttack_Postfix(AttackCyclops __instance, GameObject __0)
    {
        if (!_countEveryBite.Value || Sending.Off || !__0)
        {
            return;
        }
        try
        {
            var ship = __0.GetComponent<SubRoot>();
            var creature = __instance.GetComponent<Creature>();
            if (!ship || !ship.isCyclops || !creature || !NitroxBridge.InSession(out _) || NitroxBridge.Systems.IsOurs(__0)
                || !NitroxBridge.Systems.IsOurs(creature.gameObject) || NitroxBridge.Systems.ActsEverywhere(creature)
                || !NitroxBridge.Systems.TryGetGuid(creature.gameObject, out Guid biter)
                || !NitroxBridge.Systems.TryGetGuid(__0, out Guid bitten))
            {
                return;
            }
            float damage = Strength(creature, out bool electric);
            if (damage > 0f)
            {
                PackIds(biter, bitten, out Vector3 position, out Quaternion rotation);
                PeerEvents.Send(PeerEvents.Bite, Pack(damage, electric), position, rotation);
            }
        }
        catch (Exception e)
        {
            Sending.Note(e);
        }
    }

    // What the bite would have done. An ampeel doesn't bite a ship but shocks it.
    private static float Strength(Creature creature, out bool electric)
    {
        electric = false;
        float most = 0f;
        foreach (MeleeAttack attack in creature.GetComponents<MeleeAttack>())
        {
            if (attack is ShockerMeleeAttack shock)
            {
                electric = true;
                return shock.cyclopsDamage;
            }
            if (attack.canBiteCyclops)
            {
                most = Mathf.Max(most, attack.biteDamage);
            }
        }
        return most;
    }

    // Everyone gets the message. Only the game that decides about this ship acts on it. PeerEvents counts what goes wrong.
    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!_countEveryBite.Value || !UnpackIds(position, rotation, out Guid biter, out byte[] shipStart))
        {
            return;
        }
        SubRoot ship = ShipSystems.FindShip(s => NitroxBridge.Systems.TryGetGuid(s.gameObject, out Guid id) && StartsWith(id, shipStart));
        LiveMixin hull = ship ? ship.GetComponent<LiveMixin>() : null;
        if (!hull || ship.subDestroyed || !hull.IsAlive() || !NitroxBridge.Systems.IsOurs(ship.gameObject))
        {
            return;
        }
        GameObject creature = NitroxBridge.Systems.Find(biter);
        // If the creature has just become ours, it bites for real here. And nobody can bite faster than the game allows.
        if ((creature && NitroxBridge.Systems.IsOurs(creature)) || !InTime(LastBites, biter, Time.unscaledTime))
        {
            return;
        }
        Unpack(data, out float damage, out bool electric);
        // The game doesn't say who gave an electric shock.
        hull.TakeDamage(damage, default, electric ? DamageType.Electrical : DamageType.Normal, electric ? null : creature);
        Plugin.Verbose($"A creature another player's game moves bit the Cyclops for {damage}.");
    }

    /// <summary>Whether this creature can bite again, and if so, notes that it did.</summary>
    internal static bool InTime(Dictionary<Guid, float> last, Guid biter, float now)
    {
        if (last.TryGetValue(biter, out float before) && now - before < LeastBetween)
        {
            return false;
        }
        if (last.Count >= 32)
        {
            foreach (Guid old in last.Where(l => now - l.Value >= LeastBetween).Select(l => l.Key).ToList())
            {
                last.Remove(old);
            }
        }
        last[biter] = now;
        return true;
    }

    // ---------- The message ----------

    /// <summary>Damage from 2 to 254 in steps of 2, and what kind.</summary>
    internal static byte Pack(float damage, bool electric) =>
        (byte)(Math.Max(1, Math.Min(127, (int)Math.Round(damage / 2f))) | (electric ? ElectricFlag : 0));

    internal static void Unpack(byte data, out float damage, out bool electric)
    {
        electric = (data & ElectricFlag) != 0;
        damage = (data & ~ElectricFlag) * 2f;
    }

    /// <summary>
    /// The creature's whole id and the start of the ship's, in the seven numbers a message carries. A float holds whole
    /// numbers of three bytes exactly.
    /// </summary>
    internal static void PackIds(Guid biter, Guid ship, out Vector3 position, out Quaternion rotation)
    {
        byte[] b = biter.ToByteArray().Concat(StartOf(ship)).ToArray();
        float At(int i) => b[i * 3] | (b[i * 3 + 1] << 8) | (b[i * 3 + 2] << 16);
        position = new Vector3(At(0), At(1), At(2));
        rotation = new Quaternion(At(3), At(4), At(5), At(6));
    }

    internal static bool UnpackIds(Vector3 position, Quaternion rotation, out Guid biter, out byte[] shipStart)
    {
        float[] numbers = { position.x, position.y, position.z, rotation.x, rotation.y, rotation.z, rotation.w };
        biter = default;
        shipStart = null;
        var b = new byte[21];
        for (int i = 0; i < 7; i++)
        {
            if (!(numbers[i] >= 0f && numbers[i] <= 0xFFFFFF))
            {
                return false;
            }
            int number = (int)numbers[i];
            b[i * 3] = (byte)number;
            b[i * 3 + 1] = (byte)(number >> 8);
            b[i * 3 + 2] = (byte)(number >> 16);
        }
        biter = new Guid(b.Take(16).ToArray());
        shipStart = b.Skip(16).ToArray();
        return true;
    }

    internal static byte[] StartOf(Guid ship) => ship.ToByteArray().Take(ShipBytes).ToArray();

    internal static bool StartsWith(Guid id, byte[] start) => id.ToByteArray().Take(start.Length).SequenceEqual(start);
}
