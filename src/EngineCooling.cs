using System;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Cools the Cyclops's engine with a fire extinguisher.
///
/// At flank speed the engine gets one step hotter every five seconds, up to ten. From four the ship warns you, and any
/// moment after that the engine room may catch fire. The only cure was to slow down. Now one player can push the ship
/// while another stands at the engine: a second of spraying takes one step off.
///
/// Every game counts the heat for itself, and the one of the pilot starts the fires. So the others are told of each
/// step, and take it off as well.
/// </summary>
internal static class EngineCooling
{
    private const float SecondsPerStep = 1f;
    private const int MostHeat = 10;
    private const float Reach = 3f;       // As far as the game itself shows the foam landing.
    private const float NoteEvery = 60f;
    private const int MaxFailures = 5;

    private static AccessTools.FieldRef<SubFire, int> _heat;
    private static bool _resolved;
    private static float _sprayed, _nextNote;
    private static int _failures;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "FireExtinguisher", "UseExtinguisher", typeof(EngineCooling), postfix: nameof(UseExtinguisher_Postfix));
        PeerEvents.Listen(PeerEvents.EngineHeat, Received);
    }

    public static void Reset() => _sprayed = _nextNote = 0f;

    /// <summary>Whether this version of the game has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            try
            {
                _heat = AccessTools.FieldRefAccess<SubFire, int>("engineOverheatValue");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't find how hot the Cyclops's engine is, so an extinguisher doesn't cool it: {e.Message}");
            }
        }
        return _heat != null;
    }

    // Postfix on FireExtinguisher.UseExtinguisher, which runs every frame while it sprays.
    public static void UseExtinguisher_Postfix(FireExtinguisher __instance)
    {
        if (_failures > MaxFailures || !ShipFires.CoolTheEngine.Value)
        {
            return;
        }
        try
        {
            SubRoot ship = Player.main ? Player.main.currentSub : null;
            if (!ship || !ship.isCyclops || !__instance.fxControl || Inventory.main.GetHeldTool() != __instance)
            {
                return;
            }
            Transform nozzle = __instance.fxControl.transform, hull = ship.transform;
            if (!HitsEngine(hull.InverseTransformPoint(nozzle.position), hull.InverseTransformDirection(nozzle.forward)))
            {
                return;
            }
            _sprayed += Time.deltaTime;
            if (_sprayed < SecondsPerStep)
            {
                return;
            }
            _sprayed = 0f;
            int before = Cool(ship, 1);
            // Told in any case: the pilot's engine may be hotter than the one here, if you came aboard later.
            PeerEvents.Send(PeerEvents.EngineHeat, 1, ship.transform.position, Quaternion.identity);
            if (before > 0)
            {
                Haptics.Buzz(Haptics.Hand.Right, 0.15f, 60f, 0.3f);
            }
            if (before == 1 && Time.unscaledTime >= _nextNote)
            {
                _nextNote = Time.unscaledTime + NoteEvery;
                GameMessages.Show("The engine has cooled down.");
            }
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("engine-cooling", $"Couldn't cool the Cyclops's engine: {e}");
        }
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        SubRoot ship = NitroxBridge.SubRootOf(NitroxBridge.FindRemote(sender));
        if (ship && ship.isCyclops && ShipFires.CoolTheEngine.Value)
        {
            Cool(ship, Mathf.Min(data, MostHeat));
        }
    }

    /// <summary>How hot the engine is, from 0 to 10. 0 when this version of the game doesn't say.</summary>
    internal static int Heat(SubRoot ship) => Cool(ship, 0);

    /// <summary>Takes some heat off, and says how much there was.</summary>
    private static int Cool(SubRoot ship, int steps)
    {
        SubFire engine = Resolve() ? ship.GetComponent<SubFire>() : null;
        if (!engine)
        {
            return 0;
        }
        ref int heat = ref _heat(engine);
        int before = heat;
        heat = Mathf.Max(0, before - steps);
        return before;
    }

    /// <summary>
    /// Whether a jet from here lands on the engine. In the ship's axes, where the bow is at minus z: the engine fills the
    /// middle of the upper room at the stern. From the deck below, its floor is in the way.
    /// </summary>
    internal static bool HitsEngine(Vector3 nozzle, Vector3 direction)
    {
        if (nozzle.y < -1.2f)
        {
            return false;
        }
        const float step = 0.25f;
        for (float along = 0f; along <= Reach; along += step)
        {
            Vector3 p = nozzle + direction * along;
            if (p.x > -1.15f && p.x < 1.1f && p.y > -0.8f && p.y < 2f && p.z > 4f && p.z < 13.5f)
            {
                return true;
            }
        }
        return false;
    }
}
