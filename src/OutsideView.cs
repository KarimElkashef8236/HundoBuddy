using UnityEngine;

namespace HundoBuddy;

/// <summary>The ways a Cyclops moves that nobody at the helm can see.</summary>
internal enum OutsideWay { None, Astern, Below, Above }

/// <summary>
/// Decides which way the outside screen looks, from how the ship really moves. Pure code, for testing.
///
/// It takes nearly half a second to be sure, so a wobble lights nothing, and it stays two seconds after the ship
/// stopped. Sailing forward you see where you go, so rising and sinking only count while the ship is slow.
/// </summary>
internal sealed class WayWatch
{
    private const float Moving = 0.4f, Sailing = 3f; // Metres a second.
    private const float SureAfter = 0.4f, StaysFor = 2f;

    private OutsideWay _shown, _next;
    private float _nextFor, _left;

    public void Clear()
    {
        _shown = _next = OutsideWay.None;
        _nextFor = _left = 0f;
    }

    /// <param name="speed">In the ship's axes: up is y, and z is towards the stern.</param>
    public OutsideWay Tick(Vector3 speed, float seconds)
    {
        OutsideWay wanted = Of(speed);
        if (wanted == _shown)
        {
            _next = OutsideWay.None;
            _left = StaysFor;
            return _shown;
        }
        _nextFor = wanted == _next ? _nextFor + seconds : 0f;
        _next = wanted;
        _left -= seconds;
        if (wanted != OutsideWay.None && _nextFor >= SureAfter)
        {
            _shown = wanted;
            _left = StaysFor;
        }
        else if (_left <= 0f)
        {
            _shown = OutsideWay.None;
        }
        return _shown;
    }

    /// <summary>Astern comes first, unless the ship hardly backs up while it sinks or rises fast.</summary>
    internal static OutsideWay Of(Vector3 speed)
    {
        float updown = Mathf.Abs(speed.y);
        if (speed.z > Moving && speed.z * 2f > updown)
        {
            return OutsideWay.Astern;
        }
        if (updown <= Moving || Mathf.Abs(speed.z) >= Sailing)
        {
            return OutsideWay.None;
        }
        return speed.y < 0f ? OutsideWay.Below : OutsideWay.Above;
    }
}

/// <summary>What the outside screen says, and where things are in its picture. Pure code, for testing.</summary>
internal static class OutsideView
{
    /// <summary>How far it looks, in metres.</summary>
    public const int Reach = 40;

    /// <summary>What Metres gives when there is nothing within reach.</summary>
    public const int Far = Reach + 1;

    private const float WakeWithin = 30f;
    private const int Careful = 15, Close = 7;
    private const float Settle = 0.3f;

    private static readonly Color Amber = new(1f, 0.72f, 0.2f), Red = new(1f, 0.32f, 0.26f);
    private static readonly string[] Numbers = MakeNumbers();

    /// <summary>
    /// Whether the screen is lit. Backing up always lights it, because nobody looks that way. Sinking and rising are part
    /// of every trip, so then only when there is something to hit. Once lit it stays until that is out of reach.
    /// </summary>
    /// <param name="known">Whether it has looked, and that part of the world is loaded.</param>
    public static bool Lit(bool lit, OutsideWay way, bool known, float clear) => way switch
    {
        OutsideWay.Astern => true,
        OutsideWay.None => false,
        _ => known ? clear <= (lit ? Reach : WakeWithin) : lit,
    };

    /// <summary>
    /// Whole metres, rounded down. When it grows, the number waits a little longer, so it doesn't flicker between two.
    /// </summary>
    /// <param name="shown">The number shown now, or -1.</param>
    public static int Metres(float clear, int shown)
    {
        if (clear > Reach)
        {
            return Far;
        }
        int metres = Mathf.FloorToInt(Mathf.Max(0f, clear));
        return shown >= 0 && metres == shown + 1 && clear < metres + Settle ? shown : metres;
    }

    public static string Text(int metres) => Numbers[Mathf.Clamp(metres, 0, Far)];

    public static Color Colour(int metres) => metres < Close ? Red : metres < Careful ? Amber : Color.white;

    public static string Name(OutsideWay way) => way switch
    {
        OutsideWay.Astern => "ASTERN",
        OutsideWay.Below => "BELOW",
        OutsideWay.Above => "ABOVE",
        _ => string.Empty,
    };

    /// <summary>Both ends of a line in the picture, as OnScreen gives them.</summary>
    internal readonly struct Line
    {
        public readonly Vector2 From, To;

        public Line(Vector2 from, Vector2 to)
        {
            From = from;
            To = to;
        }
    }

    /// <summary>The ship's two sides, from 10 to 40 metres behind it, and a line across at 10 and at 20 metres.</summary>
    public static Line[] SternLines(OutsideCamera.Pose camera, float aspect)
    {
        Vector2 At(float side, float behind) =>
            OnScreen(new Vector3(side * HullSide.Wide, HullSide.Keel, HullSide.Stern + behind), camera, aspect);
        return new[]
        {
            new Line(At(-1f, 10f), At(-1f, Reach)), new Line(At(1f, 10f), At(1f, Reach)),
            new Line(At(-1f, 10f), At(1f, 10f)), new Line(At(-1f, 20f), At(1f, 20f)),
        };
    }

    /// <summary>
    /// Where a point is in the picture of a camera that looks towards the stern: -1 to 1 from left to right and from
    /// bottom to top. The point has to be in front of it.
    /// </summary>
    internal static Vector2 OnScreen(Vector3 point, OutsideCamera.Pose camera, float aspect)
    {
        Vector3 to = point - camera.Place;
        float sin = Mathf.Sin(camera.Down * Mathf.Deg2Rad), cos = Mathf.Cos(camera.Down * Mathf.Deg2Rad);
        float ahead = to.z * cos - to.y * sin, up = to.y * cos + to.z * sin;
        float half = Mathf.Tan(camera.Fov * 0.5f * Mathf.Deg2Rad);
        return new Vector2(to.x / (ahead * half * aspect), up / (ahead * half));
    }

    private static string[] MakeNumbers()
    {
        var numbers = new string[Far + 1];
        for (int i = 0; i < Far; i++)
        {
            numbers[i] = i + " m";
        }
        numbers[Far] = "over " + Reach + " m";
        return numbers;
    }
}
