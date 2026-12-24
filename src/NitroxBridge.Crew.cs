using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

// Who moves a ship and who sits at its helm, the engine of a ship that someone else moves, and this player's own
// colour. Used by ShipCruise, HelmNews and CrewDots.
internal static partial class NitroxBridge
{
    /// <summary>What Nitrox calls this thing, or null when it doesn't share it.</summary>
    public static object SharedId(Component thing)
    {
        Component entity = ResolveCreatures() ? thing.GetComponent(_entityType) : null;
        return entity ? _entityId.GetValue(entity) : null;
    }

    /// <summary>Whether this game decides where the thing is. Always so when playing alone.</summary>
    public static bool Moves(object sharedId) => !InSession(out _) || (sharedId != null && IsCreatureOurs(sharedId));

    /// <summary>The helm another player sits at, or null.</summary>
    public static PilotingChair HelmOf(object remote) => ResolveRemote() && remote != null ? _rpChair.GetValue(remote) as PilotingChair : null;

    // ---------- A ship that someone else moves ----------

    private static bool _engineResolved;
    private static Type _engineType;
    private static FieldInfo _engineRuns, _enginePilot, _engineYaw, _engineReach;
    private static MethodInfo _soundOf, _setVolume;

    private static bool ResolveEngine()
    {
        if (_engineResolved)
        {
            return _engineType != null;
        }
        Type type = Hooks.FindType(Client, "NitroxClient.MonoBehaviours.Vehicles.CyclopsMovementReplicator");
        if (type == null)
        {
            return false; // Not loaded yet.
        }
        _engineResolved = true;
        const BindingFlags own = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        _engineRuns = type.GetField("throttleApplied", own);
        _enginePilot = type.GetField("drivingPlayer", own);
        _engineYaw = type.GetField("steeringWheelYaw", own);
        _engineReach = type.GetField("radiusRpmSound", own);
        _soundOf = typeof(FMOD_CustomLoopingEmitter).GetMethod("GetEventInstance", Type.EmptyTypes);
        _setVolume = _soundOf?.ReturnType.GetMethod("setVolume", new[] { typeof(float) });
        if (_engineRuns == null || _enginePilot == null || _engineYaw == null)
        {
            Plugin.Log.LogWarning("This Nitrox version shows a friend's Cyclops in another way, so its engine is silent while their cruise control is on.");
            return false;
        }
        _engineType = type;
        return true;
    }

    /// <summary>
    /// Runs or stops the engine of a ship that another player moves while nobody sits at its helm: its sound, propeller,
    /// wake and noise. With someone at the helm Nitrox does that by itself.
    /// </summary>
    public static void ShowEngine(SubRoot ship, bool runs)
    {
        if (!ship || !ResolveEngine() || !(ship.GetComponent(_engineType) is Component mover) || !mover || _enginePilot.GetValue(mover) != null)
        {
            return;
        }
        _engineRuns.SetValue(mover, runs);
        _engineYaw.SetValue(mover, 0f); // Nitrox leaves a side thruster on when they got up in a turn.

        // Nitrox sets how loud the engine is by how far away you are, but only while someone drives.
        var helm = ship.GetComponent<SubControl>();
        if (runs && helm && _setVolume != null && _engineReach?.GetValue(mover) is float reach && reach > 0f && Player.main)
        {
            float distance = Vector3.Distance(Player.main.transform.position, ship.transform.position);
            _setVolume.Invoke(_soundOf.Invoke(helm.engineRPMManager.engineRpmSFX, null), new object[] { Mathf.Clamp01(1f - distance / reach) });
        }
    }

    // ---------- Colours ----------

    /// <summary>The colour this player picked in Nitrox.</summary>
    public static bool OwnColor(out Color color)
    {
        color = Color.white;
        object me = Resolve() ? Locate(_localPlayerType, ref _localPlayer) : null;
        object settings = me?.GetType().GetProperty("PlayerSettings")?.GetValue(me);
        object value = settings?.GetType().GetProperty("PlayerColor")?.GetValue(settings);
        if (value == null)
        {
            return false;
        }
        Type type = value.GetType();
        if (!(type.GetProperty("R")?.GetValue(value) is float r) || !(type.GetProperty("G")?.GetValue(value) is float g)
            || !(type.GetProperty("B")?.GetValue(value) is float b))
        {
            return false;
        }
        color = new Color(r, g, b);
        return true;
    }
}
