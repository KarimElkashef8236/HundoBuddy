using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Three small things that look wrong about a friend's Seamoth or Prawn Suit. None of them needs his game to help.
///
///   - Nitrox 1.8.1 mixes up two numbers of the Prawn Suit's steering: it takes up and down for left and right. So his
///     controls swung sideways when he looked up. Later versions have it right, and then this changes nothing.
///   - When he docks, Nitrox marks the vehicle as docked, but doesn't say from where and since when. The bay then takes
///     the pull upwards for finished, and the vehicle jumps to its place. Now it glides, as in his own game.
///   - SubmersedVR moves the seat of every Seamoth and Prawn Suit forward, and that of the suit also up, to put your
///     eyes in the right place. Nitrox hangs your friend on the same point, so he sat with his face at the glass. His
///     body goes back to where the seat was.
/// </summary>
internal static class FriendVehicles
{
    private const float CheckEvery = 1f;
    private const float Same = 0.001f;
    private const int MaxFailures = 5;

    // Where the seat was before SubmersedVR moved it, in the axes of what it hangs from.
    private static readonly Dictionary<Vehicle, Vector3> Seats = new();
    private static readonly List<Vehicle> Gone = new();
    private static readonly List<ushort> Friends = new();

    private static AccessTools.FieldRef<Vehicle, float> _steering;
    private static AccessTools.FieldRef<VehicleDockingBay, Vector3> _from;
    private static AccessTools.FieldRef<VehicleDockingBay, Quaternion> _fromRotation;
    private static AccessTools.FieldRef<VehicleDockingBay, float> _since;
    private static float _nextCheck;
    private static int _failures;

    public static void Register()
    {
        try
        {
            _steering = AccessTools.FieldRefAccess<Vehicle, float>("steeringWheelYaw");
            Hooks.Add(Hooks.Client, "NitroxClient.MonoBehaviours.Vehicles.ExosuitMovementReplicator", "ApplyNewMovementData",
                typeof(FriendVehicles), postfix: nameof(Steering_Postfix));
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"The controls of a friend's Prawn Suit still move the wrong way in this version of the game: {e.Message}");
        }
        try
        {
            _from = AccessTools.FieldRefAccess<VehicleDockingBay, Vector3>("startPosition");
            _fromRotation = AccessTools.FieldRefAccess<VehicleDockingBay, Quaternion>("startRotation");
            _since = AccessTools.FieldRefAccess<VehicleDockingBay, float>("timeDockingStarted");
            Hooks.Add(Hooks.Client, "NitroxClient.Communication.Packets.Processors.VehicleDockingProcessor", "DockRemoteVehicle",
                typeof(FriendVehicles), prefix: nameof(Dock_Prefix));
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"A friend's vehicle still jumps when it docks in this version of the game: {e.Message}");
        }
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "SeaMoth", "Start", typeof(FriendVehicles), prefix: nameof(Start_Prefix), priority: Priority.First);
            Hooks.Add(Hooks.Game, "Exosuit", "Start", typeof(FriendVehicles), prefix: nameof(Start_Prefix), priority: Priority.First);
        }
    }

    // ---------- Steering ----------

    // Postfix on Nitrox's ExosuitMovementReplicator.ApplyNewMovementData. It has just given the right number to the
    // animator, and the wrong one to the suit, which passes it to the animator in its next Update.
    public static void Steering_Postfix(Exosuit ___exosuit)
    {
        if (___exosuit && ___exosuit.mainAnimator)
        {
            _steering(___exosuit) = ___exosuit.mainAnimator.GetFloat(AnimatorHashID.view_yaw) / 70f; // 70 as in Vehicle.Update.
        }
    }

    // ---------- Docking ----------

    // Prefix on Nitrox's VehicleDockingProcessor.DockRemoteVehicle(VehicleDockingBay bay, Vehicle vehicle).
    public static void Dock_Prefix(VehicleDockingBay __0, Vehicle __1)
    {
        if (__0 && __1)
        {
            _from(__0) = __1.transform.position;
            _fromRotation(__0) = __1.transform.rotation;
            _since(__0) = Time.time;
        }
    }

    // ---------- The seat ----------

    // Prefix on SeaMoth.Start and Exosuit.Start. SubmersedVR moves the seat right after them.
    public static void Start_Prefix(Vehicle __instance)
    {
        if (__instance.playerPosition && !Seats.ContainsKey(__instance))
        {
            Seats[__instance] = __instance.playerPosition.transform.localPosition;
        }
    }

    /// <summary>Called when a friend gets in, right after Nitrox has put his body on the seat.</summary>
    public static void Settle(object remote, Vehicle vehicle)
    {
        if (_failures > MaxFailures || !vehicle || !Seats.TryGetValue(vehicle, out Vector3 before))
        {
            return;
        }
        try
        {
            GameObject body = NitroxBridge.BodyOf(remote);
            Transform seat = vehicle.playerPosition ? vehicle.playerPosition.transform : null;
            if (!body || !seat || !seat.parent || body.transform.parent != seat)
            {
                return;
            }
            Vector3 place = seat.InverseTransformPoint(seat.parent.TransformPoint(before));
            if ((body.transform.localPosition - place).sqrMagnitude > Same * Same)
            {
                body.transform.localPosition = place;
            }
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("friend-seat", $"Couldn't put a friend back in his seat: {e}");
        }
    }

    /// <summary>For a friend who already sat there when the vehicle was loaded, before SubmersedVR moved the seat.</summary>
    public static void Tick()
    {
        if (!Hooks.SubmersedVr || Seats.Count == 0 || Time.unscaledTime < _nextCheck)
        {
            return;
        }
        _nextCheck = Time.unscaledTime + CheckEvery;
        foreach (Vehicle vehicle in Seats.Keys)
        {
            if (!vehicle)
            {
                Gone.Add(vehicle);
            }
        }
        foreach (Vehicle vehicle in Gone)
        {
            Seats.Remove(vehicle);
        }
        Gone.Clear();
        if (!NitroxBridge.InSession(out _))
        {
            return;
        }
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            object friend = NitroxBridge.FindRemote(id);
            Settle(friend, NitroxBridge.Vehicles.Of(friend));
        }
    }
}
