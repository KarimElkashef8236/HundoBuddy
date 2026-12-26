using System;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Knock on the ship: rap with your fist on a wall, door, window or locker aboard, and everyone aboard hears it there.
///
/// It takes three things at once: a rap (see KnockDetector), a closed fist, and a surface of this ship right in front
/// of the knuckles. And you have to stand still, with the hand empty, so walking, steering and building don't knock.
/// The movement is checked first, because the other two are too much work for every frame.
///
/// The sound is the game's own tap on a rock. Nitrox doesn't pass that one on, so it is heard once.
/// </summary>
internal static class Knocking
{
    private sealed class Fist
    {
        public readonly KnockDetector Detector = new();
        public Vector3 Knuckles; // From the wrist, in its own directions.
        public float Next;
    }

    private const string Sound = "event:/loot/hit_breakable";
    private const float StandStill = 0.03f, StandFor = 0.25f;
    // Your real hand isn't stopped by the wall, so it may end up a little inside it.
    private const float RunUp = 0.25f, Inside = 0.15f, Before = 0.06f;
    private const float LeastBetween = 0.12f, LeastHeard = 0.05f;
    private const float InShip = 45f; // From one end to the other, and about as far as you could hear it.

    private static readonly Fist Left = new(), Right = new();
    private static readonly FingerCurls Curls = new();
    private static readonly RaycastHit[] Hits = new RaycastHit[24];
    private static FMODAsset _sound;
    private static SubRoot _ship;
    private static Rigidbody _hull;
    private static bool _ready;
    private static Vector3 _stoodAt;
    private static float _stoodSince, _nextHeard;

    public static void Register() => PeerEvents.Listen(PeerEvents.Knock, Received);

    public static void Tick()
    {
        if (!Hooks.SubmersedVr || !ShipInterior.Knock.Value || !XRSettings.enabled || !HandsFree(out bool left, out bool right)
            || !HandSync.LocalHands(out Transform leftHand, out Transform rightHand))
        {
            Left.Detector.Clear();
            Right.Detector.Clear();
            return;
        }
        Transform room = MainCamera.camera.transform.parent;
        if (room)
        {
            Follow(Left, left, leftHand, room);
            Follow(Right, right, rightHand, room);
        }
    }

    /// <summary>Which hands could knock now. Only when you stand still aboard a Cyclops.</summary>
    private static bool HandsFree(out bool left, out bool right)
    {
        left = right = false;
        Player player = Player.main;
        SubRoot ship = player ? player.currentSub : null;
        if (!ship || !ship.isCyclops || !Inventory.main || !MainCamera.camera || WaitScreen.IsWaiting
            || player.cinematicModeActive || player.isPiloting || player.currentMountedVehicle)
        {
            return false;
        }
        if (!ReferenceEquals(ship, _ship))
        {
            _ship = ship;
            _hull = ship.GetComponent<Rigidbody>();
            _ready = _hull && FindKnuckles(player);
        }
        Vector3 place = ship.transform.InverseTransformPoint(player.transform.position);
        if ((place - _stoodAt).sqrMagnitude > StandStill * StandStill)
        {
            _stoodAt = place;
            _stoodSince = Time.unscaledTime;
        }
        if (!_ready || Time.unscaledTime - _stoodSince < StandFor || Inventory.main.GetHeldTool() is BuilderTool)
        {
            return false;
        }
        PDA pda = player.GetPDA();
        left = !(pda && pda.isInUse) && !ShipHands.IsHolding(true) && !HandDesk.Busy(0);
        right = Inventory.main.GetHeld() == null && !ShipHands.IsHolding(false) && !HandDesk.Busy(1);
        return left || right;
    }

    /// <summary>Your own drawn hands say how far the knuckles are from the wrist. Looked up when you come aboard.</summary>
    private static bool FindKnuckles(Player player)
    {
        bool left = false, right = false;
        foreach (Transform bone in player.GetComponentsInChildren<Transform>(true))
        {
            if (!left && bone.name == "hand_L_midl_base")
            {
                left = true;
                Left.Knuckles = Quaternion.Inverse(bone.parent.rotation) * (bone.position - bone.parent.position);
            }
            else if (!right && bone.name == "hand_R_midl_base")
            {
                right = true;
                Right.Knuckles = Quaternion.Inverse(bone.parent.rotation) * (bone.position - bone.parent.position);
            }
        }
        if (!left || !right)
        {
            Plugin.LogOnce("knock-hands", "Your drawn hands have no knuckles in this version of the game, so you can't knock on the ship.");
        }
        return left && right;
    }

    private static void Follow(Fist fist, bool free, Transform wrist, Transform room)
    {
        if (!free)
        {
            fist.Detector.Clear();
            return;
        }
        Vector3 knuckles = wrist.position + wrist.rotation * fist.Knuckles;
        if (!fist.Detector.Step(Time.unscaledTime, room.InverseTransformPoint(knuckles)))
        {
            return;
        }
        bool left = ReferenceEquals(fist, Left);
        if (Time.unscaledTime < fist.Next || !FingerCapture.Read(Curls) || (Curls.Flags & (left ? HandCodec.FlagLeft : HandCodec.FlagRight)) == 0
            || !HighFives.IsFist(left ? Curls.Left : Curls.Right)
            || !Surface(knuckles, room.TransformDirection(fist.Detector.Direction), out Vector3 place))
        {
            return;
        }
        fist.Next = Time.unscaledTime + LeastBetween;
        byte data = Pack(fist.Detector.Speed);
        Play(place, Volume(data));
        Haptics.Buzz(left ? Haptics.Hand.Left : Haptics.Hand.Right, 0.04f, 90f, Volume(data));
        PeerEvents.Send(PeerEvents.Knock, data, _ship.transform.InverseTransformPoint(place), Quaternion.identity);
    }

    /// <summary>A hand closes around something of metal, such as a rung. Heard like a soft knock.</summary>
    /// <param name="place">In the ship's axes.</param>
    public static void Tap(SubRoot ship, Vector3 place)
    {
        if (!ShipInterior.Knock.Value)
        {
            return;
        }
        Play(ship.transform.TransformPoint(place), Volume(0));
        PeerEvents.Send(PeerEvents.Knock, 0, place, Quaternion.identity);
    }

    /// <summary>The part of this ship that the knuckles ran into. You, friends and docked vehicles aren't part of it.</summary>
    private static bool Surface(Vector3 knuckles, Vector3 direction, out Vector3 place)
    {
        place = default;
        float nearest = float.MaxValue;
        int count = Physics.RaycastNonAlloc(knuckles - direction * RunUp, direction, Hits, RunUp + Before, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = Hits[i];
            if (hit.distance < nearest && hit.distance >= RunUp - Inside && Vector3.Dot(hit.normal, direction) < -0.5f
                && hit.collider.attachedRigidbody == _hull
                // The locker doors have nothing solid, only the zone you click on.
                && (!hit.collider.isTrigger || hit.collider.GetComponentInParent<CyclopsLocker>()))
            {
                nearest = hit.distance;
                place = hit.point;
            }
        }
        return nearest < float.MaxValue;
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!ShipInterior.Knock.Value || Time.unscaledTime < _nextHeard || position.sqrMagnitude > InShip * InShip)
        {
            return;
        }
        SubRoot ship = NitroxBridge.SubRootOf(NitroxBridge.FindRemote(sender));
        if (!ship || !ship.isCyclops || !Player.main)
        {
            return;
        }
        Vector3 place = ship.transform.TransformPoint(position);
        if ((place - Player.main.transform.position).sqrMagnitude < InShip * InShip)
        {
            _nextHeard = Time.unscaledTime + LeastHeard;
            Play(place, Volume(data));
        }
    }

    private static void Play(Vector3 place, float volume)
    {
        if (!_sound)
        {
            _sound = ScriptableObject.CreateInstance<FMODAsset>();
            _sound.path = Sound;
        }
        FMODUWE.PlayOneShot(_sound, place, volume);
    }

    /// <summary>How hard the rap was: 0 for the softest that counts, 255 from 3 m/s on.</summary>
    internal static byte Pack(float speed) =>
        (byte)Math.Round(255 * Math.Max(0f, Math.Min(1f, (speed - KnockDetector.MinSpeed) / (3f - KnockDetector.MinSpeed))));

    internal static float Volume(byte data) => 0.5f + data / 255f * 0.5f;

    public static void Reset()
    {
        Left.Detector.Clear();
        Right.Detector.Clear();
        _ship = null;
        _hull = null;
        _ready = false;
        Left.Next = Right.Next = _nextHeard = 0f;
    }
}
