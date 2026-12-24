using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The Cyclops's reactor, sonar, silent running and power cells with two players, and one gone player who stops everyone's
/// walking. Where you are aboard is in ShipPlaces, and creatures that bite the ship are in ShipBites.
/// </summary>
internal static class ShipSystems
{
    /// <summary>Counts what goes wrong in one feature. Says it once, and says when to stop trying.</summary>
    internal sealed class Faults
    {
        private const int MaxFailures = 5;

        private readonly string _key, _message;
        private int _failures;

        public Faults(string key, string message)
        {
            _key = key;
            _message = message;
        }

        public bool Off => _failures > MaxFailures;

        public void Note(Exception e)
        {
            _failures++;
            Plugin.LogOnce(_key, $"{_message}: {e}");
        }
    }

    /// <summary>A Cyclops near enough for the game to run it.</summary>
    private sealed class Ship
    {
        public SubRoot Root;
        public bool Charges = true;
        public float NextLook;
    }

    private const float LookEvery = 1f;

    private static readonly List<Ship> Ships = new();
    private static readonly Faults Reactor = new("ship-reactor",
        "Couldn't tell whose game charges the Cyclops from its thermal reactor, so everyone's does");
    private static readonly Faults Sonar = new("ship-sonar",
        "Couldn't turn the sonar off before Nitrox tells the others, so it may keep pinging for them");
    private static readonly Faults Quiet = new("ship-silent-running",
        "Couldn't tell whose game pays for silent running, so everyone's does and it can cost double");
    private static readonly Faults Gone = new("ship-gone-player",
        "Couldn't take a player who is gone off the Cyclops's list of who is aboard");
    private static readonly Faults Cells = new("ship-cells",
        "Couldn't correct a battery's charge, so other players see it one step behind");

    private static Component _shipWithGonePlayer;
    private static MethodInfo _sonarOff;
    private static Battery _changing;
    private static float _newCharge;

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config) => ShipBites.Bind(config);

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
        Hooks.Add(Hooks.Game, "SubRoot", "UpdateThermalReactorCharge", typeof(ShipSystems),
            prefix: nameof(Reactor_Prefix));
        Hooks.Add(Hooks.Game, "CyclopsHelmHUDManager", "StopPiloting", typeof(ShipSystems), prefix: nameof(StopPiloting_Prefix));
        Hooks.Add(Hooks.Game, "CyclopsSilentRunningAbilityButton", "SilentRunningIteration", typeof(ShipSystems),
            prefix: nameof(SilentRunning_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.CyclopsPawn", "MaintainPosition", typeof(ShipSystems),
            prefix: nameof(MaintainPosition_Prefix));
        // First, because Nitrox makes its message in a prefix of its own.
        Hooks.Add(Hooks.Game, "Battery", "set_charge", typeof(ShipSystems),
            prefix: nameof(SetCharge_Prefix), postfix: nameof(SetCharge_Postfix), priority: Priority.First);
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Spawning.Metadata.Extractor.BatteryMetadataExtractor", "Extract", typeof(ShipSystems),
            postfix: nameof(ExtractBattery_Postfix));
        ShipPlaces.Register();
        ShipBites.Register();
    }

    /// <summary>Called every frame, once Nitrox has loaded.</summary>
    public static void Tick()
    {
        if (_shipWithGonePlayer is object)
        {
            RemoveGonePlayers(_shipWithGonePlayer);
            _shipWithGonePlayer = null;
        }
        ShipPlaces.Tick();
    }

    /// <summary>Called when a multiplayer session ends, before the next Tick.</summary>
    public static void Reset()
    {
        Ships.Clear();
        _shipWithGonePlayer = null;
        _changing = null;
        ShipPlaces.Reset();
        ShipBites.Reset();
    }

    /// <summary>The Cyclops that fits, out of those near enough for the game to run them. Null when there is none.</summary>
    public static SubRoot FindShip(Predicate<SubRoot> fits)
    {
        for (int i = Ships.Count - 1; i >= 0; i--)
        {
            if (!Ships[i].Root)
            {
                Ships.RemoveAt(i);
            }
            else if (fits(Ships[i].Root))
            {
                return Ships[i].Root;
            }
        }
        return null;
    }

    private static Ship Known(SubRoot root)
    {
        foreach (Ship ship in Ships)
        {
            if (ReferenceEquals(ship.Root, root))
            {
                return ship;
            }
        }
        var found = new Ship { Root = root };
        Ships.Add(found);
        return found;
    }

    // ---------- Thermal reactor ----------

    // Prefix on SubRoot.UpdateThermalReactorCharge(), every frame for each ship and base nearby. Every player's game
    // charges the same power cells from the heat outside and sends them to the others, so with two of you aboard each
    // game keeps setting the other back, and the ship hardly charges at all. Now one game does it: the one that decides
    // everything else about the ship.
    public static bool Reactor_Prefix(SubRoot __instance, bool ___thermalReactorUpgrade)
    {
        if (!__instance.isCyclops)
        {
            return true;
        }
        Ship ship = Known(__instance);
        if (!___thermalReactorUpgrade || Reactor.Off)
        {
            return true;
        }
        if (Time.unscaledTime >= ship.NextLook)
        {
            ship.NextLook = Time.unscaledTime + LookEvery;
            ship.Charges = true;
            try
            {
                if (NitroxBridge.InSession(out _) && !NitroxBridge.Systems.IsOurs(__instance.gameObject))
                {
                    NitroxBridge.Systems.CountOthers(__instance, out int others, out int aboard);
                    ship.Charges = ChargesHere(others, aboard);
                }
            }
            catch (Exception e)
            {
                Reactor.Note(e);
            }
        }
        return ship.Charges;
    }

    /// <summary>
    /// Whether to charge a ship that another game decides about. That game only charges while its player is near, and
    /// nobody is told which player that is. So leave it to them only when everyone else is aboard. Two games
    /// charging a little too slowly is better than none.
    /// </summary>
    internal static bool ChargesHere(int others, int aboard) => others == 0 || aboard < others;

    // ---------- Sonar ----------

    // Prefix on CyclopsHelmHUDManager.StopPiloting(). The sonar stops when you leave the helm, but a frame later than
    // Nitrox tells the others about the ship. So it told them the sonar was on, and it went on pinging for whoever stayed
    // aboard until someone took the helm again.
    public static void StopPiloting_Prefix(CyclopsHelmHUDManager __instance)
    {
        if (Sonar.Off)
        {
            return;
        }
        try
        {
            CyclopsSonarButton button = __instance.subRoot ? __instance.subRoot.GetComponentInChildren<CyclopsSonarButton>(true) : null;
            if (button)
            {
                _sonarOff ??= AccessTools.Method(typeof(CyclopsSonarButton), "TurnOffSonar")
                              ?? throw new MissingMethodException("CyclopsSonarButton.TurnOffSonar");
                _sonarOff.Invoke(button, null); // Does nothing when it is off already.
            }
        }
        catch (Exception e)
        {
            Sonar.Note(e);
        }
    }

    // ---------- Silent running ----------

    // Prefix on CyclopsSilentRunningAbilityButton.SilentRunningIteration(), every five seconds while silent running is on.
    // Nitrox runs it in every player's game, and each takes 5 power from the same cells. That used to undo itself, because
    // each game told the others the charge from before. They now hear the right charge (see SetCharge_Prefix), so everyone's
    // 5 would count. Only the game that decides about the ship pays now, which is how Nitrox does it for the shield.
    // When its cells are empty it switches silent running off, and Nitrox tells the others.
    public static bool SilentRunning_Prefix(CyclopsSilentRunningAbilityButton __instance)
    {
        if (Quiet.Off)
        {
            return true;
        }
        try
        {
            // A ship without a number isn't shared, as in single-player. This also counts while you are still loading in.
            GameObject ship = __instance.subRoot.gameObject;
            return !NitroxBridge.Systems.TryGetGuid(ship, out _) || NitroxBridge.Systems.IsOurs(ship);
        }
        catch (Exception e)
        {
            Quiet.Note(e);
            return true;
        }
    }

    // ---------- A player who is gone ----------

    // Prefix on NitroxClient.GameLogic.CyclopsPawn.MaintainPosition(), every frame for everyone aboard. If one player's
    // body has been destroyed but is still on the list, this fails, and nobody after them on the list is moved any more.
    // That can be you: you can't walk until you rejoin.
    public static bool MaintainPosition_Prefix(GameObject ___RealObject, GameObject ___Handle, Component ___cyclops)
    {
        if (___RealObject && ___Handle)
        {
            return true;
        }
        if (!___RealObject)
        {
            _shipWithGonePlayer = ___cyclops; // Nitrox is going through its list right now, so the next Tick cleans it up.
        }
        return false;
    }

    private static void RemoveGonePlayers(Component ship)
    {
        if (Gone.Off)
        {
            return;
        }
        try
        {
            int removed = NitroxBridge.Systems.RemoveGonePlayers(ship);
            if (removed > 0)
            {
                Plugin.Log.LogInfo($"Took {removed} player(s) who are gone off the Cyclops's list of who is aboard.");
            }
        }
        catch (Exception e)
        {
            Gone.Note(e);
        }
    }

    // ---------- Batteries and power cells ----------

    // Around Battery.set_charge(float value). Nitrox tells the others about each whole step, but does so just before the
    // battery changes. So everyone else, and the server, had the number from before the step: a cell you drained to 0
    // still had a bit in it for your friend, and after a restart.
    public static void SetCharge_Prefix(Battery __instance, float __0)
    {
        _changing = __instance;
        _newCharge = Mathf.Min(__0, __instance._capacity); // As the game does it.
    }

    public static void SetCharge_Postfix() => _changing = null;

    // Postfix on Nitrox's BatteryMetadataExtractor.Extract(Battery entity), which makes the message.
    public static void ExtractBattery_Postfix(Battery __0, object __result)
    {
        if (_changing is null || !ReferenceEquals(__0, _changing) || __result == null || Cells.Off)
        {
            return;
        }
        try
        {
            NitroxBridge.Systems.SetCharge(__result, _newCharge);
        }
        catch (Exception e)
        {
            Cells.Note(e);
        }
    }
}
