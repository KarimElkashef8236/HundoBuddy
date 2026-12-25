using System;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// You hear and see when your friend's Seamoth or Prawn Suit is hit, and it smokes when it is nearly wrecked.
///
/// Nitrox applies the health it is sent as damage, so that the game shows a hit. But it passes the difference with a
/// minus sign. The game asks for damage above zero before it makes a sound or sparks, and for a moment even adds health,
/// so the smoke came a hit too late or never. The right number is written afterwards, so only what you notice was missing.
///
/// The sign stays as it is: with real damage, the last hit could wreck the vehicle here a second time. The sound, the
/// sparks and the smoke are added after it instead. The Cyclops goes the same way, but has its own alarm (see ShipAlarm).
/// It needs nothing from the other player's game.
/// </summary>
internal static class VehicleHits
{
    private const float InEarshot = 80f;
    private const float SparksEvery = 1f; // As in the game.
    private const int MaxFailures = 5;

    private static readonly string[] Crunches =
    {
        "event:/sub/seamoth/impact_solid_soft", "event:/sub/seamoth/impact_solid_medium", "event:/sub/seamoth/impact_solid_hard",
    };

    private static AccessTools.FieldRef<LiveMixin, GameObject> _smoke;
    private static readonly FMODAsset[] Sounds = new FMODAsset[3];
    private static float _nextSparks;
    private static int _failures;

    public static void Register()
    {
        try
        {
            _smoke = AccessTools.FieldRefAccess<LiveMixin, GameObject>("loopingDamageEffectObj");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Hits on a friend's vehicle stay silent in this version of the game: {e.Message}");
            return;
        }
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.LiveMixinManager", "SyncRemoteHealth", typeof(VehicleHits),
            prefix: nameof(Sync_Prefix), postfix: nameof(Sync_Postfix));
    }

    // Around Nitrox's LiveMixinManager.SyncRemoteHealth(LiveMixin liveMixin, float remoteHealth, Vector3, DamageType).
    public static void Sync_Prefix(LiveMixin __0, out float __state) => __state = __0 ? __0.health : 0f;

    public static void Sync_Postfix(LiveMixin __0, float __state)
    {
        if (_failures > MaxFailures || !__0 || !__0.TryGetComponent(out Vehicle vehicle))
        {
            return;
        }
        try
        {
            Smoke(__0);
            float lost = __state - __0.health;
            // While joining, a vehicle that was damaged long ago gets its health, too.
            if (lost > 0f && Player.main && !WaitScreen.IsWaiting && NitroxBridge.InSession(out _)
                && (vehicle.transform.position - Player.main.transform.position).sqrMagnitude < InEarshot * InEarshot)
            {
                Show(__0, vehicle, lost);
            }
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("vehicle-hits", $"Couldn't show that a friend's vehicle was hit: {e}");
        }
    }

    /// <summary>The game takes it away again by itself, when the vehicle is repaired.</summary>
    private static void Smoke(LiveMixin health)
    {
        if (health.loopingDamageEffect && !_smoke(health) && health.IsAlive() && health.GetHealthFraction() < health.loopEffectBelowPercent)
        {
            _smoke(health) = Utils.SpawnZeroedAt(health.loopingDamageEffect, health.transform);
        }
    }

    private static void Show(LiveMixin health, Vehicle vehicle, float lost)
    {
        if (vehicle.crushDamage && vehicle.crushDamage.GetDepth() > vehicle.crushDamage.crushDepth)
        {
            return; // Too deep. That creaks instead, and Nitrox passes the creaking on.
        }
        Vector3 at = vehicle.transform.position;
        if (health.damageClip)
        {
            if (lost >= health.minDamageForSound && !NitroxBridge.Vehicles.SharesSound(health.damageClip.path))
            {
                Utils.PlayEnvSound(health.damageClip, at);
            }
        }
        else
        {
            Crunch(Loudness(lost), at);
        }
        if (health.damageEffect && Time.time >= _nextSparks)
        {
            _nextSparks = Time.time + SparksEvery;
            Utils.SpawnPrefabAt(health.damageEffect, health.transform, at);
        }
    }

    private static void Crunch(int loudness, Vector3 at)
    {
        string path = Crunches[loudness];
        if (!Sounds[loudness])
        {
            Sounds[loudness] = GameSounds.Asset(path);
        }
        if (GameSounds.Exists(path) && !NitroxBridge.Vehicles.SharesSound(path))
        {
            Utils.PlayFMODAsset(Sounds[loudness], at);
        }
    }

    /// <summary>Which of the three sounds of a bump fits, soft to hard.</summary>
    internal static int Loudness(float lost) => lost < 10f ? 0 : lost < 35f ? 1 : 2;
}
