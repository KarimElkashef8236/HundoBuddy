using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What your hands on the two handles in a Seamoth ask for. Only sums, so it can be tested.
///
/// A handle in the headset gives no way: nothing pushes back, and a hand held in the air trembles by a millimetre or two.
/// So everything is measured from where the hand closed. Close to that nothing happens, then the turning starts gently and
/// grows. While the hands rest, that middle follows them slowly, because an arm sinks without you noticing.
///
/// Turning: move the hand to the side, turn it, or tilt it like a wheel. Nose up and down: tip the fist. These three add
/// up, because a forearm that swings on its elbow does the first two at once, and it takes some 12 degrees for a quick
/// turn. Pushing and pulling drives, raising and lowering the whole hand makes it rise and sink, like the grips do.
///
/// Everything is in the vehicle's axes: right, up, ahead.
/// </summary>
internal sealed class StickSteering
{
    // What counts as a full push, for each of the ways to turn. In metres and degrees.
    private static float _side = 0.11f, _yaw = 32f, _roll = 40f, _nose = 21f;

    // The middle in which nothing happens, how gently it starts after that, and what a full push gives. A right stick
    // pushed all the way gives 1.
    private static float _dead = 0.14f, _soft = 0.35f, _most = 1.25f;

    private static float _smooth = 0.07f;  // Seconds. What is left of the trembling goes here.
    private static float _settle = 4f;     // Seconds for the middle to follow a resting hand.
    private static float _go = 0.05f;      // Metres ahead, back, up or down until it drives.
    private static float _stop = 0.03f;    // And how near the middle it stops again.

    // Raising your hand on a resting elbow tips the fist as well. This many degrees per metre are only that.
    private static float _tipsWithLift = 180f;

    // Metres from the middle of the yoke to a handle. Turned like a wheel, one hand goes up and the other one down.
    private static float _handle = 0.26f;

    // A hand that is faster than this didn't move: your view was turned to the front, or SteamVR lost the controller.
    private static float _fastest = 4f, _jump = 0.03f;

    private sealed class Hold
    {
        public bool On;
        public Vector3 Place, From;
        public Quaternion FromTurn;
        public Vector3 Tipped, Rest; // Degrees around each axis since the hand closed, and which of that counts as still.
        public float Turn, Nose;
        public int Ahead, Up;
    }

    private readonly Hold[] _holds = { new(), new() };

    /// <summary>To the right and up, as the right stick gives it: 1 is a full push.</summary>
    public Vector2 Look { get; private set; }

    /// <summary>-1 back, 1 ahead.</summary>
    public float Ahead { get; private set; }

    /// <summary>-1 down, 1 up.</summary>
    public float Up { get; private set; }

    public bool Holds(int hand) => _holds[hand].On;

    public void Take(int hand, Vector3 place, Quaternion turn)
    {
        _holds[hand].On = true;
        Start(_holds[hand], place, turn);
    }

    public void LetGo(int hand)
    {
        _holds[hand].On = false;
        Clear(_holds[hand]);
    }

    /// <summary>Where a holding hand is now. Call it for each of them, then Step.</summary>
    /// <param name="still">The hand counts as resting, whatever it does.</param>
    public void Move(int hand, Vector3 place, Quaternion turn, bool still, float seconds)
    {
        Hold hold = _holds[hand];
        if (!hold.On)
        {
            return;
        }
        if (still || (place - hold.Place).magnitude > _fastest * seconds + _jump)
        {
            Start(hold, place, turn);
            return;
        }
        hold.Place = place;
        hold.Tipped = Degrees(turn * Turned(hold.FromTurn));
        Vector3 moved = place - hold.From, tipped = hold.Tipped - hold.Rest;
        float roll = -tipped.z, angle = roll * Mathf.Deg2Rad, handle = hand == 0 ? _handle : -_handle;
        // Where a wheel would have taken the hand counts neither as a move to the side nor as one up or down.
        float aside = Beyond(moved.x, handle * (1f - (float)Math.Cos(angle)));
        hold.Turn = aside / _side + tipped.y / _yaw + roll / _roll;
        hold.Nose = Beyond(-tipped.x, moved.y * _tipsWithLift) / _nose;
        hold.Ahead = Pushed(hold.Ahead, moved.z);
        hold.Up = Pushed(hold.Up, Beyond(moved.y, handle * (float)Math.Sin(angle)));
    }

    /// <summary>Works out what the hands ask for together. Once per frame, also after they let go.</summary>
    /// <returns>Whether it starts to drive, rise or sink, so that the hands can feel it.</returns>
    public bool Step(float seconds)
    {
        Hold left = _holds[0], right = _holds[1];
        var wanted = new Vector2(Curve(Both(left.Turn, right.Turn)), Curve(Both(left.Nose, right.Nose)));
        Look += (wanted - Look) * Share(seconds, _smooth);
        if (wanted == Vector2.zero && Look.sqrMagnitude < 0.0001f)
        {
            Look = Vector2.zero;
        }
        float ahead = Mathf.Clamp(left.Ahead + right.Ahead, -1f, 1f), up = Mathf.Clamp(left.Up + right.Up, -1f, 1f);
        bool starts = (ahead != 0f && ahead != Ahead) || (up != 0f && up != Up);
        Ahead = ahead;
        Up = up;
        if (wanted == Vector2.zero && left.Ahead == 0 && right.Ahead == 0 && left.Up == 0 && right.Up == 0)
        {
            float share = Share(seconds, _settle);
            foreach (Hold hold in _holds)
            {
                hold.From += (hold.Place - hold.From) * share;
                hold.Rest += (hold.Tipped - hold.Rest) * share;
            }
        }
        return starts;
    }

    public void Reset()
    {
        LetGo(0);
        LetGo(1);
        Look = Vector2.zero;
        Ahead = Up = 0f;
    }

    private static void Start(Hold hold, Vector3 place, Quaternion turn)
    {
        hold.Place = hold.From = place;
        hold.FromTurn = turn;
        hold.Tipped = hold.Rest = Vector3.zero;
        Clear(hold);
    }

    private static void Clear(Hold hold)
    {
        hold.Turn = hold.Nose = 0f;
        hold.Ahead = hold.Up = 0;
    }

    /// <summary>
    /// Two hands on one yoke. When both want the same way the stronger one counts, so a hand that joins or lets go changes
    /// little. When they pull against each other they cancel out.
    /// </summary>
    internal static float Both(float left, float right) =>
        left * right > 0f ? (Math.Abs(left) > Math.Abs(right) ? left : right) : left + right;

    /// <summary>From how far a hand is out of the middle, to a push of the right stick.</summary>
    internal static float Curve(float push)
    {
        float over = Mathf.Clamp01((Math.Abs(push) - _dead) / (1f - _dead));
        return Math.Sign(push) * over * (_soft + (1f - _soft) * over) * _most;
    }

    /// <summary>What is left of a movement when something else explains part of it.</summary>
    internal static float Beyond(float moved, float explained) =>
        moved * explained <= 0f ? moved : Math.Sign(moved) * Math.Max(0f, Math.Abs(moved) - Math.Abs(explained));

    /// <summary>Whether a hand drives, with some room so that it doesn't flicker at the edge.</summary>
    private static int Pushed(int was, float moved)
    {
        if (Math.Abs(moved) > _go)
        {
            return Math.Sign(moved);
        }
        return moved * was > _stop ? was : 0;
    }

    private static float Share(float seconds, float time) => 1f - (float)Math.Exp(-seconds / time);

    private static Quaternion Turned(Quaternion back) => new(-back.x, -back.y, -back.z, back.w);

    /// <summary>A turn as degrees around the three axes. Good for the small turns of a hand.</summary>
    internal static Vector3 Degrees(Quaternion turn)
    {
        var axis = new Vector3(turn.x, turn.y, turn.z);
        float size = axis.magnitude;
        if (size < 1e-6f)
        {
            return Vector3.zero;
        }
        float sign = turn.w < 0f ? -1f : 1f; // The same turn, the short way round.
        return axis * (sign * 2f * (float)Math.Atan2(size, sign * turn.w) * Mathf.Rad2Deg / size);
    }
}
