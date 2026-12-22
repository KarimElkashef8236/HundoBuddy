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

    private static bool _reportedPhysics;
    private static int _failures;

    // Prefix on NitroxClient.GameLogic.RemotePlayer.UpdatePosition(position, velocity, bodyRotation, aimingRotation).
    // Inside a base Nitrox overwrites its own position and bodyRotation parameters before returning, so the
    // values have to be captured here, before the original body runs.
    public static void UpdatePosition_Prefix(Vector3 __0, Vector3 __1, Quaternion __2, out Args __state)
    {
        __state = new Args { Valid = true, Position = __0, Velocity = __1, Rotation = __2 };
    }

    // Postfix on the same method: after Nitrox has done its own work (SetVehicle, animation flags, SubRoot).
    public static void UpdatePosition_Postfix(object __instance, Args __state)
    {
        if (!__state.Valid || _failures > 5 || !Plugin.SmoothRemotePlayers.Value)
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

            RemoteMotionSmoother smoother = body.GetComponent<RemoteMotionSmoother>();
            if (!smoother)
            {
                smoother = body.AddComponent<RemoteMotionSmoother>();
                smoother.Remote = __instance;
            }
            if (smoother.Push(__state.Position, __state.Velocity, rotation))
            {
                // Drive the swim and walk animations from the real speed, not Nitrox's catch-up velocity.
                NitroxBridge.SetAnimationVelocity(__instance, smoother.Velocity);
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
}

/// <summary>Per remote player. Owns the rigidbody's velocity every physics step while packets are arriving.</summary>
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

    public Vector3 Velocity => _velocity;

    /// <summary>
    /// True while this smoother, not Nitrox, is turning the avatar: smoothing on, packets fresh, body not
    /// kinematic. Walking inside a Cyclops, for example, Nitrox sets the body's rotation directly instead.
    /// </summary>
    public bool DrivesRotation => _rb && !_rb.isKinematic && Plugin.SmoothRemotePlayers.Value && Time.time - _receivedAt <= StaleAfter;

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
        if (error.sqrMagnitude > TeleportDistance * TeleportDistance)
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
