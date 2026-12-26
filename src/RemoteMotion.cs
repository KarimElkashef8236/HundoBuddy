using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Fixes remote players darting back and forth.
///
/// Nitrox moves a remote player by setting its rigidbody velocity to "close the whole gap in one physics
/// step": (target - position) / Time.fixedDeltaTime, and throws away the speed the other player is actually
/// moving at. That was tuned for Subnautica's 0.1 s physics step. The SteamVR plugin that SubmersedVR loads
/// forces the step to the headset refresh rate every frame (about 0.011 s at 90 Hz), so the same formula
/// is 9 times too aggressive. Any physics step without a fresh packet, which happens constantly at 90 Hz,
/// re-applies the full catch-up velocity and overshoots, and the next packet throws it back the other way.
///
/// This replaces that with a steady controller that runs every physics step: move at the other player's
/// real velocity, plus a correction that removes the remaining error over a fixed 0.15 s. Because the
/// correction time doesn't depend on the physics step, it is stable at any refresh rate.
///
/// Inside a Cyclops Nitrox moves an avatar differently: every frame it puts the avatar exactly where the last packet
/// said, in the Cyclops's own axes. That has no overshoot, but shows every uneven packet as a small jolt. It also
/// works out the walking speed by dividing one packet's step by one physics step, which is more than twice too fast
/// in VR, and forgets which way the Cyclops points, so a friend walking forward can appear to walk sideways or
/// backwards. There, the avatar glides toward the received place instead, and its legs get the real speed and direction.
/// </summary>
internal static class RemoteMotion
{
    internal struct Args
    {
        public bool Valid;
        public Vector3 Position;
        public Vector3 Velocity;
        public Quaternion Rotation;
    }

    private const int MaxFailures = 5;
    private static bool _reportedPhysics;
    private static int _failures, _cyclopsFailures, _followFailures;

    // Prefix on NitroxClient.GameLogic.RemotePlayer.UpdatePosition(position, velocity, bodyRotation, aimingRotation).
    // Inside a base Nitrox overwrites its own position and bodyRotation parameters before returning, so the
    // values have to be captured here, before the original body runs.
    // Skips a packet from before the player got into a vehicle, even with smoothing off (see VehicleSeats).
    public static bool UpdatePosition_Prefix(object __instance, Vector3 __0, Vector3 __1, Quaternion __2, out Args __state)
    {
        bool late = IsLate(__instance);
        __state = late ? default : new Args { Valid = true, Position = __0, Velocity = __1, Rotation = __2 };
        return !late;
    }

    private static bool IsLate(object remote)
    {
        if (!VehicleSeats.JustSeated(remote, Time.unscaledTime))
        {
            return false;
        }
        Plugin.Verbose("Ignored a movement packet from just before a player got into a vehicle.");
        return true;
    }

    // Postfix on the same method: after Nitrox has done its own work (SetVehicle, animation flags, SubRoot).
    public static void UpdatePosition_Postfix(object __instance, Args __state)
    {
        if (!__state.Valid || _failures > MaxFailures || !Plugin.SmoothRemotePlayers.Value)
        {
            return;
        }
        try
        {
            if (!NitroxBridge.RemoteReady)
            {
                Plugin.LogOnce("motion-resolve", "Movement smoothing is off: this Nitrox version's player members weren't found.");
                return;
            }
            GameObject body = NitroxBridge.BodyOf(__instance);
            if (!body)
            {
                return;
            }

            // The sender sends a world position. Inside a base, the body rotation is relative to the base,
            // and Nitrox converts it back exactly like this.
            Quaternion rotation = __state.Rotation;
            SubRoot sub = NitroxBridge.SubRootOf(__instance);
            if (sub && sub.isBase)
            {
                rotation = sub.transform.rotation * rotation;
            }

            RemoteMotionSmoother smoother = SmootherOn(body, __instance);
            if (smoother.Push(__state.Position, __state.Velocity, rotation))
            {
                // Drive the swim and walk animations from the real speed, not Nitrox's catch-up velocity.
                NitroxBridge.SetAnimationVelocity(__instance, smoother.Carried ? Vector3.zero : smoother.Velocity);
            }

            if (!_reportedPhysics)
            {
                _reportedPhysics = true;
                Plugin.Log.LogInfo($"Smoothing remote players. Physics step here is {Time.fixedDeltaTime * 1000f:F1} ms " +
                                   "(Subnautica's normal is 100 ms; SteamVR sets it to the headset refresh rate).");
            }
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("motion", $"Remote player smoothing failed; Nitrox's own movement is used instead after repeated failures. {e}");
        }
    }

    private static RemoteMotionSmoother SmootherOn(GameObject body, object remote)
    {
        RemoteMotionSmoother smoother = body.GetComponent<RemoteMotionSmoother>();
        if (!smoother)
        {
            smoother = body.AddComponent<RemoteMotionSmoother>();
            smoother.Remote = remote;
        }
        return smoother;
    }

    // Prefix on RemotePlayer.UpdatePositionInCyclops(localPosition, localRotation). Skips late packets, as above.
    public static bool InCyclops_Prefix(object __instance, out bool __state)
    {
        __state = !IsLate(__instance);
        return __state;
    }

    // Postfix on the same method: replaces the animation speed Nitrox just set with the real one.
    public static void InCyclops_Postfix(object __instance, Vector3 __0, bool __state)
    {
        if (!__state || _cyclopsFailures > MaxFailures || !Plugin.SmoothRemotePlayers.Value)
        {
            return;
        }
        try
        {
            GameObject body = NitroxBridge.BodyOf(__instance);
            SubRoot sub = NitroxBridge.SubRootOf(__instance);
            if (body && sub && !NitroxBridge.InVehicleOrChair(__instance))
            {
                SmootherOn(body, __instance).PushInCyclops(__0, sub.transform.rotation);
            }
        }
        catch (Exception e)
        {
            _cyclopsFailures++;
            Plugin.LogOnce("motion-cyclops", $"Couldn't correct the walk animation of a player in a Cyclops: {e}");
        }
    }

    // Postfix on NitroxClient.GameLogic.CyclopsPawn.MaintainPosition(), which has just put a body at the place from the
    // last packet. Runs every frame for everyone in a Cyclops, so smoothing here keeps the order of everything
    // after it. Nitrox's own record of where the player is stays exact. For yourself, see SmoothStride.
    public static void MaintainPosition_Postfix(GameObject ___RealObject, GameObject ___Handle, bool ___isLocalPlayer)
    {
        if (___isLocalPlayer)
        {
            SmoothStride.Show(___RealObject, ___Handle);
            return;
        }
        if (_followFailures > MaxFailures || !Plugin.SmoothRemotePlayers.Value)
        {
            return;
        }
        try
        {
            if (___RealObject && ___RealObject.TryGetComponent(out RemoteMotionSmoother smoother))
            {
                smoother.FollowInCyclops();
            }
        }
        catch (Exception e)
        {
            _followFailures++;
            Plugin.LogOnce("motion-follow", $"Couldn't smooth a player's movement in a Cyclops: {e}");
        }
    }
}

/// <summary>
/// Per remote player. Owns the rigidbody's velocity every physics step while packets are arriving, and smooths
/// the place Nitrox gives the body while the player walks inside a Cyclops.
/// </summary>
internal sealed class RemoteMotionSmoother : MonoBehaviour
{
    private const float PositionCorrectionTime = 0.15f;
    /// <summary>How quickly the avatar turns to a new body yaw. RemoteVrHands smooths the hands to match.</summary>
    internal const float RotationCorrectionTime = 0.12f;
    private const float MaxExtrapolation = 0.2f;
    private const float StaleAfter = 0.5f;
    private const float TeleportDistance = 20f;
    private const float MaxSpeed = 60f;

    public object Remote;

    private Rigidbody _rb;
    private Vector3 _position;
    private Vector3 _velocity;
    private Quaternion _rotation = Quaternion.identity;
    private float _receivedAt = -100f;
    private bool _stopped = true;

    // Walking inside a Cyclops, in its own axes.
    private readonly CyclopsWalk _walk = new();
    private Transform _cyclops;
    private Vector3 _shownPosition;
    private Quaternion _shownRotation = Quaternion.identity;
    private float _shownAt = -100f;
    private float _walkReceivedAt = -100f;
    private bool _walking;

    public Vector3 Velocity => _velocity;

    /// <summary>When the avatar was last put where its player hangs on to something. See HangFriends.</summary>
    public float CarriedAt = -100f;

    /// <summary>Then it only has to be turned here, and doesn't swim by itself.</summary>
    public bool Carried => Time.time - CarriedAt < 0.2f;

    /// <summary>
    /// True while this smoother, not Nitrox, is turning the avatar: smoothing on, body not kinematic, and either
    /// packets are fresh or the player is walking inside a Cyclops.
    /// </summary>
    public bool DrivesRotation => _rb && !_rb.isKinematic && Plugin.SmoothRemotePlayers.Value
                                  && (Time.time - _receivedAt <= StaleAfter || Time.time - _shownAt <= StaleAfter);

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
    }

    private static bool Finite(Vector3 v) => !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z)
                                             && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);

    public bool Push(Vector3 position, Vector3 velocity, Quaternion rotation)
    {
        float norm = rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w;
        if (!Finite(position) || !Finite(velocity) || float.IsNaN(norm) || float.IsInfinity(norm) || norm < 0.25f)
        {
            return false; // Ignore a malformed packet; the next one replaces it.
        }
        _position = position;
        _velocity = velocity.sqrMagnitude > MaxSpeed * MaxSpeed ? velocity.normalized * MaxSpeed : velocity;
        _rotation = Quaternion.Normalize(rotation);
        _receivedAt = Time.time;
        _stopped = false;
        return true;
    }

    /// <summary>
    /// Takes the position from a packet sent inside a Cyclops, and gives the walk animation the real speed. The
    /// position is in the Cyclops's axes and the animation wants the world's, so turn it by the Cyclops's rotation.
    /// </summary>
    public void PushInCyclops(Vector3 position, Quaternion cyclopsRotation)
    {
        if (!Finite(position))
        {
            return;
        }
        _walkReceivedAt = Time.time;
        _walking = true;
        NitroxBridge.SetAnimationVelocity(Remote, cyclopsRotation * _walk.Measure(position, Time.time));
    }

    /// <summary>
    /// Called every frame inside a Cyclops, right after Nitrox put the body where the last packet said. Shows it on
    /// the way there instead. It never runs ahead, so it can't put the player through a wall.
    /// </summary>
    public void FollowInCyclops()
    {
        if (!_rb || _rb.isKinematic)
        {
            return; // In a vehicle or chair.
        }
        // The last packet from outside no longer counts. FixedUpdate stops the body once it sees this.
        _receivedAt = -100f;

        float now = Time.time;
        Vector3 position = transform.localPosition;
        Quaternion rotation = transform.localRotation;
        if (_cyclops == transform.parent && CyclopsWalk.Continues(_shownPosition, _shownAt, position, now))
        {
            position = Vector3.Lerp(_shownPosition, position, CyclopsWalk.Share(Time.deltaTime, CyclopsWalk.FollowTime));
            rotation = Quaternion.Slerp(_shownRotation, rotation, CyclopsWalk.Share(Time.deltaTime, RotationCorrectionTime));
            transform.localPosition = position;
            transform.localRotation = rotation;
        }
        _cyclops = transform.parent;
        _shownPosition = position;
        _shownRotation = rotation;
        _shownAt = now;

        if (_walking && now - _walkReceivedAt > StaleAfter)
        {
            // Packets stopped (menu, lag). Don't leave the legs walking on the spot.
            _walking = false;
            NitroxBridge.SetAnimationVelocity(Remote, Vector3.zero);
        }
    }

    private void FixedUpdate()
    {
        if (!_rb || !Plugin.SmoothRemotePlayers.Value)
        {
            return;
        }
        if (_rb.isKinematic)
        {
            // Nitrox owns the body (vehicle, chair). Forget the old target, so we don't pull back toward it afterwards.
            _receivedAt = -100f;
            _stopped = true;
            return;
        }

        float age = Time.time - _receivedAt;
        if (age > StaleAfter)
        {
            // Packets stopped (Cyclops, menu, lag). Don't let the last velocity carry the avatar away.
            if (!_stopped)
            {
                _rb.velocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                NitroxBridge.SetAnimationVelocity(Remote, Vector3.zero);
                _stopped = true;
            }
            return;
        }

        // Where the other player most likely is now: their last position, moved on at their real speed for a
        // short while. Past that, hold the target and stop adding their speed, so we don't run past it.
        bool extrapolating = age <= MaxExtrapolation;
        Vector3 target = _position + _velocity * Mathf.Clamp(age, 0f, MaxExtrapolation);
        Vector3 error = target - _rb.position;
        if (Carried)
        {
            _rb.velocity = Vector3.zero;
        }
        else if (error.sqrMagnitude > TeleportDistance * TeleportDistance)
        {
            _rb.position = target;
            transform.position = target;
            _rb.velocity = extrapolating ? _velocity : Vector3.zero;
        }
        else
        {
            Vector3 velocity = (extrapolating ? _velocity : Vector3.zero) + error / PositionCorrectionTime;
            if (velocity.sqrMagnitude > MaxSpeed * MaxSpeed)
            {
                velocity = velocity.normalized * MaxSpeed;
            }
            _rb.velocity = velocity;
        }

        Quaternion delta = _rotation * Quaternion.Inverse(_rb.rotation);
        delta.ToAngleAxis(out float angle, out Vector3 axis);
        if (float.IsNaN(angle) || float.IsNaN(axis.x) || float.IsInfinity(axis.x) || Mathf.Abs(angle) < 0.01f)
        {
            _rb.angularVelocity = Vector3.zero;
        }
        else
        {
            if (angle > 180f)
            {
                angle -= 360f;
            }
            _rb.angularVelocity = axis * (angle * Mathf.Deg2Rad / RotationCorrectionTime);
        }
    }
}
