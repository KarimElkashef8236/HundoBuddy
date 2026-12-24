using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Makes riding along as smooth as driving.
///
/// Whoever drives a Cyclops, Seamoth or Prawn Suit sees it move evenly. Everyone else sees it placed, every frame, by the
/// PC's clock at whatever moment Nitrox's code happens to run in that frame. That moment moves by some milliseconds, so the
/// speed you see jumps up and down by a tenth or more from one frame to the next, and at every one of the 30 positions a
/// second it changes again. Aboard a Cyclops in VR, that is the whole sea shaking outside the windows.
///
/// It also gets worse with every hour a world is played: Nitrox counts the seconds since the world began, and rounds that
/// to a number format whose steps grow with it. After 18 hours they are 8 ms, most of a frame.
///
/// So positions are sent with an evenly running, unrounded time, and shown by the same kind of clock on a line with its
/// corners rounded off (see RideTrack). It helps already when only the rider has it. Nitrox still decides how late to show
/// things, who moves what, and everything else about the vehicle. The moment another player takes the helm is smooth too.
/// </summary>
internal static class SmoothRide
{
    private const string Replicator = "NitroxClient.MonoBehaviours.MovementReplicator";
    private const string Broadcaster = "NitroxClient.MonoBehaviours.MovementBroadcaster";
    private const double Interpolation = 4.0 / 30.0; // MovementReplicator.INTERPOLATION_TIME
    private const float GlideTime = 1.5f;
    private const float FurthestGlide = 25f;
    private const float FastestHandOver = 30f;
    /// <summary>The last few positions can be late just then. Longer than this without any, and it may have stopped.</summary>
    private const float HandOverWithin = 0.5f;
    private const int MaxFailures = 5;

    private sealed class Ride
    {
        public readonly RideTrack Track = new();
        public readonly RideDelay Delay = new();
        public bool Moving;             // Shown on its line in the last frame.
        public Vector3 Position;        // As last shown.
        public Quaternion Rotation;
        public Vector3 Speed, Spin;     // As last shown; Spin in radians a second.
        public Vector3 FromPosition;    // How far off the line it was when it got onto it.
        public Quaternion FromRotation;
        public float StartedAt, ShownAt = -100f;
    }

    private static readonly ConditionalWeakTable<object, Ride> Rides = new();
    private static readonly SteadyClock Clock = new();
    private static double _now;
    private static int _frame = -1;
    private static float _askedAt;
    private static double _packetTime = double.NaN;
    private static bool _broadcasting;
    private static int _failures;

    private static bool On => _failures <= MaxFailures && Plugin.SmoothRides.Value;

    public static void Register()
    {
        Hooks.Add(Hooks.Client, Broadcaster, "BroadcastLocalData", typeof(SmoothRide), prefix: nameof(Broadcast_Prefix), finalizer: nameof(Broadcast_Finalizer));
        Hooks.Add(Hooks.ModelSn, "Nitrox.Model.Subnautica.Packets.VehicleMovements", ".ctor", typeof(SmoothRide), prefix: nameof(NewPacket_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.Communication.Packets.Processors.VehicleMovementsProcessor", "Process", typeof(SmoothRide),
            prefix: nameof(Process_Prefix), finalizer: nameof(Process_Finalizer));
        Hooks.Add(Hooks.Client, Replicator, "AddSnapshot", typeof(SmoothRide), postfix: nameof(AddSnapshot_Postfix));
        Hooks.Add(Hooks.Client, Replicator, "ClearBuffer", typeof(SmoothRide), postfix: nameof(ClearBuffer_Postfix));
        Hooks.Add(Hooks.Client, Replicator, "Update", typeof(SmoothRide), prefix: nameof(Update_Prefix), postfix: nameof(Update_Postfix));
        Hooks.Add(Hooks.Client, Replicator, "OnDestroy", typeof(SmoothRide), postfix: nameof(OnDestroy_Postfix));
    }

    /// <summary>The time all players share, for this frame. False while there is none.</summary>
    private static bool Now(out double now)
    {
        if (_frame != Time.frameCount)
        {
            if (!NitroxBridge.SharedTime(out double shared))
            {
                now = 0;
                return false;
            }
            _now = Clock.Tick(shared, SteadyClock.Since(Time.frameCount - _frame, Time.unscaledDeltaTime, Time.unscaledTime, _askedAt));
            _frame = Time.frameCount;
            _askedAt = Time.unscaledTime;
        }
        now = _now;
        return true;
    }

    // ---------- Sending ----------

    // Around MovementBroadcaster.BroadcastLocalData(float time), the only place where Nitrox makes this packet to send.
    public static void Broadcast_Prefix() => _broadcasting = true;

    public static Exception Broadcast_Finalizer(Exception __exception)
    {
        _broadcasting = false;
        return __exception;
    }

    // Prefix on the constructor VehicleMovements(List<MovementData> data, double realTime). Also runs for received packets
    // and for HundoBuddy's own hand packets, which are left alone.
    public static void NewPacket_Prefix(ref double __1)
    {
        if (!_broadcasting || !On)
        {
            return;
        }
        try
        {
            // The driver's vehicle is drawn where it is at the start of the frame, so that is the time to send with it.
            if (Now(out double now) && Math.Abs(now - __1) < 0.25)
            {
                __1 = now;
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // ---------- Receiving ----------

    // Around VehicleMovementsProcessor.Process(packet): Nitrox rounds the packet's time before it hands it on.
    public static void Process_Prefix(object __0)
    {
        _packetTime = On && NitroxBridge.TimeOfMovements(__0, out double time) ? time : double.NaN;
    }

    public static Exception Process_Finalizer(Exception __exception)
    {
        _packetTime = double.NaN;
        return __exception;
    }

    // Postfix on MovementReplicator.AddSnapshot(MovementData movementData, float time).
    public static void AddSnapshot_Postfix(object __instance, object __0, float __1)
    {
        if (!On)
        {
            return;
        }
        try
        {
            double time = Math.Abs(_packetTime - __1) < 0.25 ? _packetTime : __1;
            NitroxBridge.ReadMovement(__0, out Vector3 position, out Quaternion rotation);
            Rides.GetOrCreateValue(__instance).Track.Add(time, position, rotation);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // Postfix on MovementReplicator.ClearBuffer(): it was just undocked.
    public static void ClearBuffer_Postfix(object __instance)
    {
        if (Rides.TryGetValue(__instance, out Ride ride))
        {
            ride.Track.Clear();
        }
    }

    // Prefix on MovementReplicator.Update(): notes where the vehicle is before Nitrox puts it anywhere.
    public static void Update_Prefix(MonoBehaviour __instance, out Pose __state) =>
        __state = new Pose(__instance.transform.position, __instance.transform.rotation);

    // Postfix on the same method, which has just put the vehicle where it belongs by its own reckoning.
    public static void Update_Postfix(MonoBehaviour __instance, float ___maxAllowedLatency, Rigidbody ___rigidbody, Pose __state)
    {
        if (!On || !Rides.TryGetValue(__instance, out Ride ride))
        {
            return;
        }
        try
        {
            if (!Now(out double now))
            {
                return;
            }
            double shown = now - ride.Delay.Tick(Interpolation + ___maxAllowedLatency, Time.unscaledDeltaTime);
            if (ride.Track.At(shown, out Vector3 position, out Quaternion rotation))
            {
                Move(__instance.transform, ride, __state, position, rotation);
            }
            else
            {
                Rest(__instance, ride, ___rigidbody);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void Move(Transform vehicle, Ride ride, Pose was, Vector3 position, Quaternion rotation)
    {
        float now = Time.unscaledTime;
        if (!ride.Moving)
        {
            ride.Moving = true;
            ride.StartedAt = now;
            // You have just handed over the helm. Your ship has coasted on, and the line starts further back, where it
            // was when the other player's game took over. Glide onto the line instead of being thrown there.
            ride.FromPosition = was.position - position;
            ride.FromRotation = Quaternion.Inverse(rotation) * was.rotation;
            if (ride.FromPosition.sqrMagnitude > FurthestGlide * FurthestGlide)
            {
                ride.StartedAt = now - GlideTime;
            }
        }
        float left = RideTrack.GlideLeft((now - ride.StartedAt) / GlideTime);
        if (left > 0f)
        {
            position += ride.FromPosition * left;
            rotation *= Quaternion.Slerp(Quaternion.identity, ride.FromRotation, left);
        }
        float frame = now - ride.ShownAt;
        if (frame > 0.001f && frame < 0.2f)
        {
            float share = 1f - Mathf.Exp(-frame / 0.1f);
            ride.Speed = Vector3.Lerp(ride.Speed, (position - ride.Position) / frame, share);
            ride.Spin = Vector3.Lerp(ride.Spin, Turn(ride.Rotation, rotation) / frame, share);
        }
        else
        {
            ride.Speed = ride.Spin = Vector3.zero;
        }
        ride.Position = position;
        ride.Rotation = rotation;
        ride.ShownAt = now;
        vehicle.SetPositionAndRotation(position, rotation);
    }

    // Nothing new has come: it stands still, or the connection hangs. Nitrox leaves it to the physics of this game, so a
    // fish, a rock or a docking Seamoth pushes the ship away on this screen only, until the next word from its owner
    // pulls it back. A Cyclops stays where its owner last said. Smaller vehicles are also moved by docking.
    private static void Rest(MonoBehaviour vehicle, Ride ride, Rigidbody body)
    {
        ride.Moving = false;
        if (ride.ShownAt < 0f || ride.Track.Count == 0 || !vehicle.TryGetComponent(out SubRoot sub) || !sub.isCyclops)
        {
            return;
        }
        // How fast it went is kept: whoever takes the helm in the next moment needs it, see OnDestroy_Postfix.
        vehicle.transform.SetPositionAndRotation(ride.Position, ride.Rotation);
        if (body && !body.isKinematic)
        {
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
    }

    // Postfix on MovementReplicator.OnDestroy(): this game takes over the vehicle. Nitrox forgets how fast it was going,
    // so a ship at full speed stopped dead when another player sat down at the helm. Keep it going.
    public static void OnDestroy_Postfix(MonoBehaviour __instance, Rigidbody ___rigidbody)
    {
        if (!On || !___rigidbody || ___rigidbody.isKinematic)
        {
            return;
        }
        bool known = Rides.TryGetValue(__instance, out Ride ride);
        Rides.Remove(__instance);
        if (known && Time.unscaledTime - ride.ShownAt < HandOverWithin && ride.Speed.sqrMagnitude < FastestHandOver * FastestHandOver)
        {
            ___rigidbody.velocity = ride.Speed;
            ___rigidbody.angularVelocity = ride.Spin;
        }
        else if (__instance.TryGetComponent(out SubRoot sub) && sub.isCyclops)
        {
            // It lay still. What speed it has here is from a bump that only this game saw, and nothing holds it any more.
            ___rigidbody.velocity = Vector3.zero;
            ___rigidbody.angularVelocity = Vector3.zero;
        }
        ShipSteady.Forget(__instance.gameObject);
    }

    /// <summary>The turn from one rotation to the other, as an axis times an angle in radians.</summary>
    private static Vector3 Turn(Quaternion from, Quaternion to)
    {
        (to * Quaternion.Inverse(from)).ToAngleAxis(out float angle, out Vector3 axis);
        return axis * (Mathf.DeltaAngle(0f, angle) * Mathf.Deg2Rad);
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("ride", $"Couldn't smooth a vehicle another player drives; Nitrox's own movement is used if this keeps happening. {e}");
    }
}
