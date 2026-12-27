using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The two handles in the Seamoth, for your real hands: close your grip at one and that hand holds it.
///
/// What the hands do then is added to the sticks, through the same two values the game reads anyway. So everything that
/// comes after them stays as it is: the physics, the horizon that stays level, the turning yoke and what a friend sees.
///
/// The grips are "up" and "down" in here. Only a grip that closes at a handle takes it, the other hand's grip goes on as
/// before, and a hand on a handle makes you rise and sink by being raised or lowered. So nothing is lost to it.
/// </summary>
internal static class SeamothSticks
{
    private sealed class Handle : Grab
    {
        public override int Rank => HandDesk.Control;

        public override bool Ready(Player player) => Find(player);

        public override float Distance(int hand, HandPlace at)
        {
            HandBar bar = SeamothGrips.Bar(hand);
            Vector3 fist = at.Wrist + at.Turn * HandBar.InFist(hand == 0, bar.Thick);
            float distance = (Yoke.position + Yoke.rotation * bar.Middle - fist).magnitude;
            if (distance > _reach)
            {
                return float.MaxValue;
            }
            NearAt[hand] = Time.frameCount;
            return distance;
        }

        public override bool Take(int hand, HandPlace at)
        {
            Inside(at, out Vector3 place, out Quaternion turn);
            Steering.Take(hand, place, turn);
            TookAt[hand] = Time.unscaledTime;
            Settles[hand] = true;
            return true;
        }

        public override bool Hold(int hand, HandPlace at)
        {
            Inside(at, out Vector3 place, out Quaternion turn);
            bool still = CockpitSeat.Adjusting || (hand == 1 && Cockpits.WheelIsOpen);
            Steering.Move(hand, place, turn, still, Time.unscaledDeltaTime);
            return true;
        }

        public override void LetGo(int hand, bool opened)
        {
            Steering.LetGo(hand);
            Settles[hand] = false;
        }
    }

    private const float FullStick = 202.5f; // What the game reads from a right stick pushed all the way, per second.
    private const float FistTime = 0.5f;    // Seconds in which the index finger follows the others.

    // Metres between the middle of your fist and the middle of the grip.
    private static float _reach = 0.1f;

    // Seconds from taking hold until the hand has arrived on the grip, which you feel as a second, deeper knock.
    private static float _settles = 0.11f;

    private static readonly HookGuard Guard = new("your hands on the Seamoth's handles");
    private static readonly StickSteering Steering = new();
    private static readonly int[] NearAt = { -100, -100 };
    private static readonly float[] TookAt = { -100f, -100f };
    private static readonly bool[] Settles = new bool[2];
    private static ConfigEntry<bool> _on;
    private static AccessTools.FieldRef<Vector3> _move;
    private static SeaMoth _seamoth;

    /// <summary>What the two handles hang from, while you drive a Seamoth. Or null.</summary>
    public static Transform Yoke { get; private set; }

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Vehicles", "SeamothHandles", true,
            "In VR, close your grip at one of the Seamoth's two handles to steer with that hand. Move it to the side to turn, "
            + "tip it for the nose, push, pull, raise or lower it to drive. The sticks keep working.");

    /// <summary>Only with SubmersedVR.</summary>
    public static void Register()
    {
        HandDesk.Add("the Seamoth's handles", new Handle());
        // After HandDesk's own, which takes the grips of holding hands out.
        Hooks.Add(Hooks.Game, "GameInput", "UpdateMove", typeof(SeamothSticks), postfix: nameof(UpdateMove_Postfix), priority: Priority.Low);
    }

    public static bool Holds(int hand) => Steering.Holds(hand);

    /// <summary>The hand has just closed around a handle, index finger and all, so its trigger means nothing.</summary>
    public static bool JustTook(int hand) => Steering.Holds(hand) && Time.unscaledTime - TookAt[hand] < FistTime;

    /// <summary>An open hand that would get a handle if it closed now.</summary>
    public static bool AtHandle(int hand) => Time.frameCount - NearAt[hand] <= 1 && !HelmWheelInput.Closed(hand);

    /// <summary>What to add to the right stick while you drive this vehicle.</summary>
    public static Vector2 Look(Vehicle vehicle) =>
        Guard.On && ReferenceEquals(vehicle, _seamoth) ? Steering.Look * (FullStick * Time.deltaTime) : Vector2.zero;

    /// <summary>Called every frame, after the desk has moved the hands.</summary>
    public static void Tick()
    {
        if (!Yoke || !ReferenceEquals(Cockpits.Driven(Player.main), _seamoth))
        {
            Reset();
            return;
        }
        bool notch = Steering.Step(Time.unscaledDeltaTime);
        for (int hand = 0; hand < 2; hand++)
        {
            if (!Steering.Holds(hand))
            {
                continue;
            }
            SeamothGrips.Hold(hand, Yoke);
            if (Settles[hand] && Time.unscaledTime - TookAt[hand] >= _settles)
            {
                Settles[hand] = false;
                Haptics.Buzz((Haptics.Hand)hand, 0.03f, 55f, 0.9f);
            }
            else if (notch)
            {
                Haptics.Buzz((Haptics.Hand)hand, 0.03f, 90f, 0.5f);
            }
        }
    }

    public static void Reset()
    {
        Steering.Reset();
        Settles[0] = Settles[1] = false;
        Yoke = null;
        _seamoth = null;
    }

    private static bool Find(Player player)
    {
        if (!_on.Value || !Guard.On)
        {
            return false;
        }
        var driven = Cockpits.Driven(player) as SeaMoth;
        if (!ReferenceEquals(driven, _seamoth) || !Yoke)
        {
            bool fits = driven && driven.leftHandPlug && driven.rightHandPlug && driven.leftHandPlug.parent
                        && driven.leftHandPlug.parent == driven.rightHandPlug.parent;
            _seamoth = driven;
            Yoke = fits ? driven.leftHandPlug.parent : null;
        }
        return Yoke;
    }

    private static void Inside(HandPlace at, out Vector3 place, out Quaternion turn)
    {
        Transform seamoth = _seamoth.transform;
        Quaternion back = Quaternion.Inverse(seamoth.rotation);
        place = back * (at.Palm - seamoth.position);
        turn = back * at.Turn;
    }

    // Postfix on GameInput.UpdateMove(), which has just read the left stick and the grips: right, up, ahead.
    public static void UpdateMove_Postfix()
    {
        if (!Guard.On || (Steering.Ahead == 0f && Steering.Up == 0f) || CockpitSeat.Adjusting)
        {
            return;
        }
        try
        {
            _move ??= AccessTools.StaticFieldRefAccess<Vector3>(AccessTools.Field(typeof(GameInput), "moveDirection"));
            ref Vector3 move = ref _move();
            move.y = Mathf.Clamp(move.y + Steering.Up, -1f, 1f);
            move.z = Mathf.Clamp(move.z + Steering.Ahead, -1f, 1f);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}
