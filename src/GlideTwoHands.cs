using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The left hand on the Seaglide's left handle: it steadies the way you go, and changes nothing else.
///
/// One wrist trembles, and a stretched-out arm even more. With both hands on it the way is smoothed much more.
/// It still goes where the right hand points it, so taking the second hand to it or off it never throws you around.
/// </summary>
internal static class GlideTwoHands
{
    // The handle in the Seaglide's own axes.
    private static readonly Vector3 LeftHandle = new(-0.207f, 0f, 0.013f);

    // The left wrist when that hand is around its handle, as in the game's own animation. SubmersedVR hangs the hands on
    // other bones, so the animation doesn't reach them, and the right hand holds the Seaglide by its back.
    private static readonly Vector3 LeftWrist = new(-0.2341f, -0.013f, -0.0366f);
    private static readonly Quaternion LeftTurn = new(-0.4944f, 0.7191f, 0.2673f, 0.4087f);

    private static float _reach = 0.18f, _tooFar = 0.45f; // Metres.

    private static ConfigEntry<bool> _on;

    private sealed class Handle : Grab
    {
        // Less than a friend: with his back in reach as well, you mean him.
        public override int Rank => HandDesk.Thing;

        public override bool Ready(Player player) => _on.Value && CanHold(player) && GlideTogether.Held();

        public override float Distance(int hand, HandPlace at) =>
            hand == 0 && TryHandle(out Vector3 handle) ? HandReach.Within((handle - at.Palm).magnitude, _reach) : float.MaxValue;

        public override string Hint(int hand, out string key)
        {
            key = "glide-both";
            return "Close your grip to steady it";
        }

        public override string Missed(int hand, HandPlace at)
        {
            float away = hand == 0 && TryHandle(out Vector3 handle) ? (handle - at.Palm).magnitude : float.MaxValue;
            return away < _tooFar ? $"{away:0.00} m from the handle" : null;
        }

        public override bool Take(int hand, HandPlace at) => Holds = true;

        public override bool Hold(int hand, HandPlace at)
        {
            // Out of sight for a moment, the handle is still where the other hand has it.
            Holds = !TryHandle(out Vector3 handle) || (handle - at.Palm).sqrMagnitude <= _tooFar * _tooFar;
            if (!Holds)
            {
                Haptics.Buzz(Haptics.Hand.Left, 0.05f, 80f, 0.6f); // You didn't open your hand, so it should know.
                return false;
            }
            OwnHands.HangLeft(GlideTogether.Held().transform, LeftWrist, LeftTurn);
            OwnHands.CloseLeft();
            return true;
        }

        public override void LetGo(int hand, bool opened) => Holds = false;
    }

    public static void Bind(ConfigFile config) => _on = config.Bind("Seaglide", "BothHands", true,
        "VR: close your left hand at the Seaglide's left handle to hold it with both hands. It goes straighter then.");

    /// <summary>Only with SubmersedVR.</summary>
    public static void Register() => HandDesk.Add("the Seaglide's left handle", new Handle());

    /// <summary>Whether both hands hold it.</summary>
    public static bool Holds { get; private set; }

    private static bool CanHold(Player player) =>
        player.GetMode() == Player.Mode.Normal && !player.currentMountedVehicle && !(player.GetPDA() && player.GetPDA().isInUse);

    private static bool TryHandle(out Vector3 handle)
    {
        Seaglide glide = GlideTogether.Held();
        bool there = GlideHold.Try(glide, out GlidePose pose);
        handle = there ? pose.Point(glide.transform.TransformPoint(LeftHandle)) : default;
        return there;
    }

    public static void Reset() => Holds = false;
}
