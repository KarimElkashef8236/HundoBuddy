using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Two Seamoth modules that do the same in your friend's game as in yours.
///
/// The perimeter defence: Nitrox only says "zap", not how far it was charged. The other game then looked at its own copy
/// of the Seamoth, where nobody had pressed anything, and made the smallest zap there is. Each game looks after some of
/// the creatures, so one of those hardly felt it, though it was the one that had grabbed you. Now the charge goes along,
/// just before Nitrox's own message.
///
/// The sonar: Nitrox says nothing about it. Now the wave runs through the water for everyone who is out there with
/// you, and everyone hears the ping from the Seamoth. The wave starts at your own eyes, because that is how the game
/// draws it, so it comes a little later the further away the Seamoth is. Aboard a ship or a base you only hear it.
///
/// Both need HundoBuddy in both games. Without it, everything is as before.
/// </summary>
internal static class SharedModules
{
    private const float ZapWithin = 5f;      // Seconds until a charge without a zap is forgotten.
    private const float SonarReach = 150f;
    private const float SonarEvery = 4f;     // The module itself takes 5 seconds to be ready again.
    private const float WaveSpeed = 75f;     // Metres a second. The wave takes 5 seconds to fade.
    private const int MaxFailures = 5;

    private struct Charge
    {
        public Vehicle Seamoth;
        public float Amount, Share, At;
    }

    private static readonly Dictionary<ushort, Charge> Charges = new();
    private static AccessTools.FieldRef<Vehicle, float[]> _charges;
    private static ConfigEntry<bool> _sonar;
    private static float _waveAt = float.PositiveInfinity, _nextSonar;
    private static int _failures;

    public static void Bind(ConfigFile config)
    {
        _sonar = config.Bind("Vehicles", "ShareSonar", true,
            "When another player pings with the Seamoth's sonar near you, you hear it and see the wave, too. "
            + "Aboard a ship or a base you only hear it.");
    }

    public static void Register()
    {
        try
        {
            _charges = AccessTools.FieldRefAccess<Vehicle, float[]>("quickSlotCharge");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"The Seamoth's perimeter defence and sonar aren't shared in this version of the game: {e.Message}");
            return;
        }
        // First, so that the charge is sent before Nitrox's own message. Both travel in order.
        Hooks.Add(Hooks.Game, "SeaMoth", "OnUpgradeModuleUse", typeof(SharedModules), prefix: nameof(Use_Prefix), priority: Priority.First);
        Hooks.Add(Hooks.Game, "ElectricalDefense", "Start", typeof(SharedModules), prefix: nameof(Zap_Prefix));
    }

    // Prefix on SeaMoth.OnUpgradeModuleUse(TechType techType, int slotID), for the module you use yourself.
    public static void Use_Prefix(SeaMoth __instance, TechType __0, int __1)
    {
        if (_failures > MaxFailures || (__0 != TechType.SeamothElectricalDefense && __0 != TechType.SeamothSonarModule))
        {
            return;
        }
        try
        {
            if (!__instance.GetPilotingMode())
            {
                return;
            }
            if (__0 == TechType.SeamothSonarModule)
            {
                PeerEvents.Send(PeerEvents.VehicleWork, VehiclesTogether.Sonar, __instance.transform.position, Quaternion.identity);
                return;
            }
            float[] charges = _charges(__instance);
            if (charges != null && __1 >= 0 && __1 < charges.Length)
            {
                var charge = new Vector3(charges[__1], __instance.GetSlotCharge(__1), 0f);
                PeerEvents.Send(PeerEvents.VehicleWork, VehiclesTogether.Zap, charge, Quaternion.identity);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // ---------- The perimeter defence ----------

    /// <param name="charge">How much energy went into it, and which part of a full charge that is.</param>
    public static void ZapReceived(ushort sender, Vector3 charge)
    {
        Vehicle vehicle = NitroxBridge.Vehicles.Of(NitroxBridge.FindRemote(sender));
        if (vehicle is SeaMoth && vehicle)
        {
            float full = TechData.GetMaxCharge(TechType.SeamothElectricalDefense);
            Charges[sender] = new Charge
            {
                Seamoth = vehicle, Amount = Mathf.Clamp(charge.x, 0f, full), Share = Mathf.Clamp01(charge.y), At = Time.unscaledTime,
            };
        }
    }

    // Prefix on ElectricalDefense.Start, which works out the reach and the damage. Nitrox has filled in zeros by then.
    public static void Zap_Prefix(ElectricalDefense __instance)
    {
        if (Charges.Count == 0 || __instance.charge > 0f || !__instance.transform.parent)
        {
            return;
        }
        foreach (KeyValuePair<ushort, Charge> known in Charges)
        {
            Charge charge = known.Value;
            if (charge.Seamoth && __instance.transform.parent == charge.Seamoth.transform)
            {
                if (Time.unscaledTime - charge.At < ZapWithin)
                {
                    __instance.charge = charge.Amount;
                    __instance.chargeScalar = charge.Share;
                }
                Charges.Remove(known.Key);
                return;
            }
        }
    }

    // ---------- The sonar ----------

    public static void SonarReceived(ushort sender, Vector3 from)
    {
        float now = Time.time;
        if (!_sonar.Value || !Player.main || WaitScreen.IsWaiting || now < _nextSonar)
        {
            return;
        }
        float distance = Vector3.Distance(from, Player.main.transform.position);
        if (distance > SonarReach)
        {
            return;
        }
        _nextSonar = now + SonarEvery;
        if (NitroxBridge.Vehicles.Of(NitroxBridge.FindRemote(sender)) is SeaMoth seamoth && seamoth && seamoth.sonarSound)
        {
            Emitters.Stop(seamoth.sonarSound); // As the game does.
            seamoth.sonarSound.Play();
        }
        _waveAt = now + distance / WaveSpeed;
    }

    /// <summary>In the water or in a vehicle of your own.</summary>
    private static bool IsOutside(Player player) =>
        !player.currentSub && !player.currentEscapePod && player.transform.position.y < Ocean.GetOceanLevel();

    public static void Tick()
    {
        if (Time.time < _waveAt)
        {
            return;
        }
        _waveAt = float.PositiveInfinity;
        if (Player.main && SNCameraRoot.main && IsOutside(Player.main))
        {
            SNCameraRoot.main.SonarPing();
        }
    }

    public static void Reset()
    {
        Charges.Clear();
        _waveAt = float.PositiveInfinity;
        _nextSonar = 0f;
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("shared-modules", $"Couldn't tell the others about a Seamoth module: {e}");
    }
}
