using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The wheel of the dive hatch as everyone aboard sees and hears it.
///
/// Whoever turns it (see HatchSpot) says how far, a few times a second, and the other games turn their own wheel after
/// it and make the clicks themselves. Nothing here opens anything: leaving is the game's own business and Nitrox's. So
/// a message that gets lost, or a friend who drops out with a hand on the wheel, leaves nothing behind. A wheel nobody
/// has touched for a few seconds turns back by itself.
/// </summary>
internal static class HatchWheel
{
    /// <summary>One ship's wheel.</summary>
    internal sealed class Wheel
    {
        public SubRoot Ship;
        public long Id;
        public Vector3 Middle; // In the ship's axes.
        public HatchWheelBone Bone;
        public float Turned;   // Degrees, as it is shown.
        public float HeldAt = float.NegativeInfinity, OpenedAt = float.NegativeInfinity;

        // What a friend says.
        public ushort Friend;
        public float Theirs, HeardAt = float.NegativeInfinity;

        /// <summary>It was turned far enough a moment ago. A hand that is still closed doesn't start again.</summary>
        public bool Opening(float now) => now - OpenedAt < 1.5f;

        /// <summary>Whether you have a hand on it.</summary>
        public bool Mine(float now) => now - HeldAt < 0.2f;
    }

    private const byte Turning = 0, Opened = 1;
    private const float SendEvery = 0.1f, LeastSent = 1f; // Seconds and degrees.
    private const string Click = "event:/loot/hit_breakable", Clank = "event:/sub/cyclops/impact_solid_soft";

    // Seconds until it turns back, and degrees per second on the way back and after a friend's hand.
    private static float _restsFor = 4f, _back = 120f, _follow = 400f;
    private static float _clickVolume = 0.35f, _clankVolume = 0.6f;

    private static readonly List<Wheel> Wheels = new();
    private static ConfigEntry<bool> _on;
    private static FMODAsset _click, _clank;
    private static float _nextSend, _sent;

    public static ConfigEntry<bool> On => _on;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Cyclops", "HatchWheelByHand", true,
            "In VR, close your grip on the wheel of the Cyclops's lower dive hatch, or just above it, and turn it half round to leave. Clicking on the hatch still works.");

    public static void Register() => PeerEvents.Listen(PeerEvents.HatchWheel, Received);

    /// <summary>The wheel of this ship, or null when it isn't as expected. Looked up once.</summary>
    public static Wheel Of(SubRoot ship)
    {
        for (int i = Wheels.Count - 1; i >= 0; i--)
        {
            if (!Wheels[i].Ship || !Wheels[i].Bone)
            {
                Wheels.RemoveAt(i);
            }
            else if (ReferenceEquals(Wheels[i].Ship, ship))
            {
                return Wheels[i];
            }
        }
        CinematicModeTrigger trigger = HatchSpot.Find(ship);
        Transform bone = trigger ? HatchSpot.FindBone(trigger) : null;
        if (!bone)
        {
            return null;
        }
        var wheel = new Wheel
        {
            Ship = ship,
            Id = ShipId.Of(ship),
            Middle = ship.transform.InverseTransformPoint(bone.position),
            Bone = bone.gameObject.AddComponent<HatchWheelBone>(),
        };
        wheel.Bone.Ship = ship.transform;
        Wheels.Add(wheel);
        return wheel;
    }

    // ---------- Your own hands ----------

    /// <summary>Every frame while you have hold of it.</summary>
    public static void Turn(Wheel wheel, float turned, float now)
    {
        wheel.HeldAt = now;
        Show(wheel, turned);
        if (now >= _nextSend && Math.Abs(turned - _sent) >= LeastSent)
        {
            Send(wheel, turned, Turning, now);
        }
    }

    /// <summary>You turned it far enough.</summary>
    public static void Open(Wheel wheel, float now)
    {
        Send(wheel, wheel.Turned, Opened, now);
        Fly(wheel, now);
    }

    private static void Send(Wheel wheel, float turned, byte what, float now)
    {
        _nextSend = now + SendEvery;
        _sent = turned;
        PeerEvents.Send(PeerEvents.HatchWheel, what, ShipId.Pack(wheel.Id, 0), new Quaternion(turned, 0f, 0f, 0f));
    }

    // ---------- A friend's ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!_on.Value)
        {
            return;
        }
        SubRoot ship = ShipLife.Aboard();
        if (!ship)
        {
            // You are outside, maybe waiting below the hatch.
            ship = NitroxBridge.SubRootOf(NitroxBridge.FindRemote(sender));
        }
        if (!ship || !ShipId.Unpack(position, out long id, out _) || ShipId.Of(ship) != id)
        {
            return;
        }
        Wheel wheel = Of(ship);
        float now = Time.unscaledTime;
        if (wheel == null || wheel.Mine(now))
        {
            return; // You feel your own hands, not theirs.
        }
        wheel.Friend = sender;
        wheel.Theirs = Mathf.Clamp(rotation.x, -HatchTurn.Needed, HatchTurn.Needed);
        wheel.HeardAt = now;
        if (data == Opened)
        {
            Fly(wheel, now);
        }
    }

    // ---------- What it looks and sounds like ----------

    public static void Tick()
    {
        float now = Time.unscaledTime;
        for (int i = Wheels.Count - 1; i >= 0; i--)
        {
            Wheel wheel = Wheels[i];
            if (!wheel.Ship || !wheel.Bone)
            {
                Wheels.RemoveAt(i);
                continue;
            }
            if (wheel.Mine(now) || (wheel.Turned == 0f && now - wheel.HeardAt > _restsFor))
            {
                continue;
            }
            bool followed = now - wheel.HeardAt < _restsFor;
            if (followed || now - wheel.HeldAt > _restsFor)
            {
                Show(wheel, Mathf.MoveTowards(wheel.Turned, followed ? wheel.Theirs : 0f, (followed ? _follow : _back) * Time.unscaledDeltaTime));
            }
        }
    }

    public static void Reset()
    {
        foreach (Wheel wheel in Wheels)
        {
            if (wheel.Bone)
            {
                wheel.Bone.Turned = 0f;
                UnityEngine.Object.Destroy(wheel.Bone);
            }
        }
        Wheels.Clear();
        _nextSend = _sent = 0f;
    }

    private static void Show(Wheel wheel, float turned)
    {
        if (HatchTurn.Tooth(turned) != HatchTurn.Tooth(wheel.Turned))
        {
            Play(ref _click, Click, wheel, _clickVolume);
        }
        wheel.Turned = turned;
        wheel.Bone.Turned = turned;
    }

    /// <summary>The lock lets go. The hatch swings open with the game's own animation, which starts from a wheel at rest.</summary>
    private static void Fly(Wheel wheel, float now)
    {
        Play(ref _clank, Clank, wheel, _clankVolume);
        wheel.OpenedAt = now;
        wheel.HeldAt = wheel.HeardAt = float.NegativeInfinity;
        wheel.Turned = wheel.Theirs = wheel.Bone.Turned = 0f;
    }

    private static void Play(ref FMODAsset sound, string path, Wheel wheel, float volume)
    {
        Camera camera = MainCamera.camera;
        if (!camera)
        {
            return;
        }
        if (!sound)
        {
            sound = GameSounds.Asset(path);
        }
        Vector3 place = wheel.Ship.transform.TransformPoint(wheel.Middle);
        float heard = volume * FriendSound.Loudness((camera.transform.position - place).magnitude);
        if (heard > 0.01f)
        {
            FMODUWE.PlayOneShot(sound, place, heard);
        }
    }
}

/// <summary>
/// Turns the wheel's bone. After the animator, which sets every bone of the hatch in each frame that it is in view, and
/// so wiped away anything that was set earlier in the frame.
/// </summary>
internal sealed class HatchWheelBone : MonoBehaviour
{
    public Transform Ship;
    public float Turned;

    private Quaternion _rest;
    private bool _isTurned;

    private void LateUpdate()
    {
        if (!Ship || (Turned == 0f && !_isTurned))
        {
            return;
        }
        if (!_isTurned)
        {
            _isTurned = true;
            _rest = transform.localRotation;
        }
        Vector3 up = transform.parent.InverseTransformDirection(Ship.up);
        transform.localRotation = Turned == 0f ? _rest : Quaternion.AngleAxis(Turned, up) * _rest;
        _isTurned = Turned != 0f;
    }

    private void OnDestroy()
    {
        if (_isTurned)
        {
            transform.localRotation = _rest;
        }
    }
}
