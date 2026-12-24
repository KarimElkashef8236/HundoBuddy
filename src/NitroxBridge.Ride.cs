using System;
using System.Reflection;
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
}
