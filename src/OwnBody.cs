using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Where your real body is, guessed from the headset: hips and shoulders, for things that hang there.
///
/// All that is known is the head. It sits on a neck, so looking down moves the eyes forward and down, but not the body.
/// The body turns with the head only when that turns far, or stays turned: a glance at your belt must not move the belt.
/// And when you lean over, your hips stay behind for a while.
///
/// Everything is measured in the room you play in. There, up is up for your real body, also while the diver in the game
/// swims flat. Pure sums, so they can be tested without the game.
/// </summary>
internal sealed class BodyFrame
{
    // From the middle of the eyes to the top of the neck, in the head's own directions.
    private static readonly Vector3 ToNeck = new(0f, -0.1f, -0.09f);

    private const float Glance = 40f;   // Degrees the head turns without the body.
    private const float Settled = 12f;  // Within this the body stays as it is.
    private const float TurnTime = 4f;  // Seconds.
    private const float LeanTime = 1.5f, MostLean = 0.22f; // Seconds, metres.
    private const float Jump = 0.6f;    // Metres in one frame. The view was put somewhere else.

    private bool _known;
    private Vector3 _neck;

    /// <summary>Where the chest faces, level.</summary>
    public Vector3 Ahead { get; private set; }

    /// <summary>Where the eyes would be if you stood or sat upright, right above the hips. Only x and z follow slowly.</summary>
    public Vector3 Upright { get; private set; }

    /// <summary>The same right above the shoulders, which go along with the head.</summary>
    public Vector3 Level { get; private set; }

    /// <summary>Called once per frame.</summary>
    /// <param name="eyes">In the axes of the room.</param>
    /// <param name="ahead">Where the head looks.</param>
    /// <param name="up">Where its top is.</param>
    public void Step(Vector3 eyes, Vector3 ahead, Vector3 up, float time)
    {
        Vector3 right = Vector3.Cross(up, ahead);
        Vector3 neck = eyes + right * ToNeck.x + up * ToNeck.y + ahead * ToNeck.z;
        Vector3 facing = Facing(ahead, up);
        if (!_known || (neck - _neck).sqrMagnitude > Jump * Jump)
        {
            Ahead = facing;
        }
        else
        {
            Ahead = Follow(Ahead, facing, time);
        }
        Vector3 level = neck - Vector3.up * ToNeck.y - Ahead * ToNeck.z;
        if (!_known || (neck - _neck).sqrMagnitude > Jump * Jump)
        {
            Upright = level;
        }
        else
        {
            Vector3 behind = Upright - level;
            behind.y = 0f;
            behind = Vector3.ClampMagnitude(behind * Mathf.Exp(-time / LeanTime), MostLean);
            Upright = level + behind;
        }
        Level = level;
        _neck = neck;
        _known = true;
    }

    /// <summary>Where the head faces, level. Straight down the top of the head says it, and straight up the back of it.</summary>
    internal static Vector3 Facing(Vector3 ahead, Vector3 up)
    {
        Vector3 level = new Vector3(ahead.x, 0f, ahead.z) - new Vector3(up.x, 0f, up.z) * ahead.y;
        return level.sqrMagnitude > 1e-4f ? level.normalized : Vector3.forward;
    }

    /// <summary>Turns the chest after the head.</summary>
    internal static Vector3 Follow(Vector3 chest, Vector3 head, float time)
    {
        // Degrees to the right.
        float off = Mathf.Atan2(chest.z * head.x - chest.x * head.z, chest.x * head.x + chest.z * head.z) * Mathf.Rad2Deg;
        float size = Mathf.Abs(off), stays = size;
        if (size > Settled)
        {
            stays = Mathf.Min(Glance, Settled + (size - Settled) * Mathf.Exp(-time / TurnTime));
        }
        float turn = (size - stays) * Mathf.Sign(off) * Mathf.Deg2Rad;
        float sin = Mathf.Sin(turn), cos = Mathf.Cos(turn);
        return new Vector3(chest.x * cos + chest.z * sin, 0f, chest.z * cos - chest.x * sin).normalized;
    }

    /// <summary>A place at the hips.</summary>
    /// <param name="off">To the right, up, and ahead, from upright eyes.</param>
    public Vector3 Hip(Vector3 off) => Upright + Off(off);

    /// <summary>A place at the shoulders.</summary>
    public Vector3 Shoulder(Vector3 off) => Level + Off(off);

    private Vector3 Off(Vector3 off) => new Vector3(Ahead.z, 0f, -Ahead.x) * off.x + Vector3.up * off.y + Ahead * off.z;

    public void Forget() => _known = false;
}

/// <summary>Your own body, kept up to date for whoever asks.</summary>
internal static class OwnBody
{
    private static readonly BodyFrame Frame = new();
    private static int _at = -100;
    private static bool _here;
    private static Transform _room;

    /// <summary>False without a headset. In the axes of HelmWheelHands.Room.</summary>
    public static bool Try(out BodyFrame body)
    {
        body = Frame;
        if (_at == Time.frameCount)
        {
            return _here;
        }
        bool gap = Time.frameCount - _at > 5;
        _at = Time.frameCount;
        Transform room = HelmWheelHands.Room, eyes = MainCamera.camera ? MainCamera.camera.transform : null;
        _here = room && eyes && eyes.parent;
        if (!_here)
        {
            return false;
        }
        if (gap || !ReferenceEquals(room, _room))
        {
            Frame.Forget();
            _room = room;
        }
        // The eyes hang on the rig, which follows the room late in the frame. Inside it they are where they really are.
        Quaternion turn = eyes.localRotation;
        Frame.Step(eyes.localPosition, turn * Vector3.forward, turn * Vector3.up, Time.deltaTime);
        return true;
    }
}
