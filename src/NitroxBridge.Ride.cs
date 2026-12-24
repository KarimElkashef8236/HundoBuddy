using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

// Nitrox's shared clock, and the positions of vehicles. Used by SmoothRide.
internal static partial class NitroxBridge
{
    private static bool _clockResolved;
    private static Type _timeManagerType;
    private static MethodInfo _realTimeElapsed;
    private static object _timeManager;
    private static Func<double> _sharedTime;

    /// <summary>Seconds since the world began, the same for every player. False outside a session.</summary>
    public static bool SharedTime(out double seconds)
    {
        seconds = 0;
        if (!Resolve())
        {
            return false;
        }
        if (!_clockResolved)
        {
            _clockResolved = true;
            _timeManagerType = Need(Client, "NitroxClient.GameLogic.TimeManager");
            _realTimeElapsed = Prop(_timeManagerType, "RealTimeElapsed").GetGetMethod() ?? throw Missing("TimeManager.RealTimeElapsed");
            SessionEnded += () => { _timeManager = null; _sharedTime = null; };
        }
        if (_sharedTime == null)
        {
            object manager = _timeManagerType == null ? null : Locate(_timeManagerType, ref _timeManager);
            if (manager == null)
            {
                return false;
            }
            // Called every frame, so without the cost of reflection.
            _sharedTime = (Func<double>)Delegate.CreateDelegate(typeof(Func<double>), manager, _realTimeElapsed);
        }
        seconds = _sharedTime();
        return true;
    }

    /// <summary>The time in a VehicleMovements packet, before Nitrox rounds it.</summary>
    public static bool TimeOfMovements(object packet, out double time)
    {
        time = 0;
        if (packet == null || !Resolve())
        {
            return false;
        }
        time = (double)_vmRealTime.GetValue(packet);
        return true;
    }

    /// <summary>Reads one entry (MovementData) of a VehicleMovements packet.</summary>
    public static void ReadMovement(object movement, out Vector3 position, out Quaternion rotation)
    {
        if (!Resolve())
        {
            throw Missing("MovementData");
        }
        object p = _mdPosition.GetValue(movement), r = _mdRotation.GetValue(movement);
        position = new Vector3((float)_v3X.GetValue(p), (float)_v3Y.GetValue(p), (float)_v3Z.GetValue(p));
        rotation = new Quaternion((float)_qX.GetValue(r), (float)_qY.GetValue(r), (float)_qZ.GetValue(r), (float)_qW.GetValue(r));
    }

    private static bool _throttleResolved;
    private static Type _cyclopsReplicator;
    private static AccessTools.FieldRef<Component, bool> _throttleApplied;

    /// <summary>Whether another player is at this Cyclops's helm and pushing the stick. Asked several times a frame.</summary>
    public static bool FriendPushesThrottle(GameObject ship) =>
        ResolveThrottle() && ship && ship.GetComponent(_cyclopsReplicator) is Component replicator && replicator && ThrottleApplied(replicator);

    /// <summary>Reads the field without the cost of reflection.</summary>
    internal static bool ThrottleApplied(Component replicator) => _throttleApplied(replicator);

    internal static bool ResolveThrottle()
    {
        if (!_throttleResolved)
        {
            _cyclopsReplicator = Hooks.FindType(Client, "NitroxClient.MonoBehaviours.Vehicles.CyclopsMovementReplicator");
            if (_cyclopsReplicator == null)
            {
                return false; // No Nitrox, or not loaded yet.
            }
            _throttleResolved = true;
            FieldInfo applied = _cyclopsReplicator.GetField("throttleApplied", BindingFlags.Instance | BindingFlags.NonPublic);
            if (applied?.FieldType == typeof(bool))
            {
                _throttleApplied = AccessTools.FieldRefAccess<Component, bool>(applied);
            }
            else
            {
                Plugin.Log.LogWarning("Couldn't find how Nitrox marks a friend's throttle, so the Cyclops's noise reads too low while they drive.");
            }
        }
        return _throttleApplied != null;
    }
}
