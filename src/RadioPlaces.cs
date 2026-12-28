using System;
using HundoBuddy.Halls;
using UnityEngine;

namespace HundoBuddy;

/// <summary>The places where one of the ship's radios can stand. All of them are the same radio.</summary>
internal enum RadioAt : byte
{
    Helm,
    /// <summary>At the long wall behind the tables, on the left and on the right for whoever stands before it.</summary>
    HallLeft, HallRight,
    /// <summary>In the ship, on the other side of the door from the folded table.</summary>
    GamesWall,
}

/// <summary>
/// Where the radios stand that aren't at the helm, which of them you are at, and when a hand that has a bat or a cue to look
/// after may press one. All places are in the axes of the ship, where the bow is at minus z. Pure code, for testing.
/// </summary>
internal static class RadioPlaces
{
    internal const int Count = 4;

    /// <summary>
    /// How much larger they are than the one at the helm, and how high the middle that they turn around is over the floor. A
    /// finger on a real hand is off by two or three centimetres, so the keys are large. With the keys below it, the whole of
    /// it is from 0.8 to 1.4 m high: also somebody who plays in a chair gets at all of it.
    /// </summary>
    internal const float Size = 1.4f, High = 1.18f;

    /// <summary>Which way they are read: from the stern. Degrees, as RadioFace.Aim has them.</summary>
    internal const float Faces = 180f;

    // Not constants, so they can be tried out while the game runs.
    internal static float TurnsMost = 40f, LeansMost = 30f; // Degrees. More would put a corner through the wall behind it.
    internal static float Opens = 1.5f, Closes = 2.2f;      // Metres from your eyes. The tables aren't much further away.
    internal static float ChangesBy = 0.5f;                 // Metres that another one has to be nearer.

    // From the wall behind them to what they turn around. The large rooms have more behind them than anybody needs, so there
    // they are nearer to where the players stand.
    private const float InSmall = -3.23f, InLarge = -3.70f, AtGamesWall = -10.68f;

    // In a hall there is nothing in the way. In the ship the players have built what they like, so there are a few to choose from.
    private static readonly Vector2[] Small = { new(-1.53f, InSmall) }, Large = { new(-1.53f, InLarge) };
    private static readonly Vector2[] Aboard = { new(-1.53f, InLarge), new(-2.10f, InLarge), new(-1.53f, -3.25f), new(-2.10f, -3.25f), new(-1.53f, -4.15f) };

    // Beside the door of the middle room, where the folded table isn't. When it has another place, both sides are tried.
    private static readonly Vector2[] Port = { new(-1.80f, AtGamesWall) }, Starboard = { new(1.80f, AtGamesWall) }, Either = { Starboard[0], Port[0] };

    /// <summary>What has to be free of anything built, from the middle of the floor under it: half of its size, and how high its middle is.</summary>
    internal static readonly Vector3 Room = new(0.31f, 0.66f, 0.24f);
    internal const float RoomUp = 0.76f;

    /// <summary>Where one of the two in a hall can stand, the best place first. x and z.</summary>
    /// <param name="walls">None: the ship itself is around the game.</param>
    internal static Vector2 InHall(RadioAt which, HallWalls walls, int choice)
    {
        Vector2 at = (walls == HallWalls.None ? Aboard : walls == HallWalls.Dark ? Small : Large)[choice];
        // The two are the same way from the middle of the table, which isn't quite in the middle of the ship.
        return which == RadioAt.HallRight ? new Vector2(2f * HallRoom.MiddleX - at.x, at.y) : at;
    }

    internal static int ChoicesInHall(HallWalls walls) => walls == HallWalls.None ? Aboard.Length : 1;

    /// <summary>Where the one beside the folded table can stand.</summary>
    /// <param name="folded">The place of the folded table (TennisPlace.Spot).</param>
    internal static Vector2[] BesideGames(byte folded) => folded == 0 ? Starboard : folded == 1 ? Port : Either;

    /// <summary>How far it turns towards you. One before a wall only goes as far as it has room.</summary>
    /// <param name="most">Degrees to either side. 180 where there is nothing behind it.</param>
    internal static float Turned(float turn, float most)
    {
        float off = (float)(turn - Faces - Math.Round((turn - Faces) / 360.0) * 360.0);
        return Faces + Mathf.Clamp(off, -most, most);
    }

    /// <summary>
    /// Never towards the floor: the keys below it would swing into its post. And not far up, because it hangs at the
    /// height of a hand and is read from above.
    /// </summary>
    internal static float Leans(float lean) => Mathf.Clamp(lean, 0f, LeansMost);

    /// <summary>
    /// What is done to the post of the one at the helm so that it reaches from this set to the floor: how much shorter it
    /// gets, and how far it moves up so that its top stays where the set hangs on it. In the axes and the size of the model.
    /// </summary>
    internal static void Post(float high, float size, out float shorter, out float up)
    {
        shorter = (high / size - PostTop) / (PostLow - PostTop);
        up = PostTop * (shorter - 1f);
    }

    internal const float PostTop = 0.192f, PostLow = 1.5705f; // Below the middle of the set, as in art/models/radio.py.

    /// <summary>Which of them the words are on. Between two it doesn't go back and forth.</summary>
    /// <param name="now">Where they are.</param>
    /// <param name="away">Metres to each. float.MaxValue for one that isn't there, or can't be seen.</param>
    internal static int Nearest(int now, float[] away)
    {
        int nearest = now;
        for (int i = 0; i < away.Length; i++)
        {
            nearest = away[i] < away[nearest] ? i : nearest;
        }
        return away[now] < float.MaxValue && away[now] < away[nearest] + ChangesBy ? now : nearest;
    }

    /// <summary>Whether the one beside the folded table can be in sight: it is behind the wall for whoever is before that, and on the upper deck.</summary>
    internal static bool SeesGamesWall(Vector3 eyes) => eyes.z > AtGamesWall - 0.6f && eyes.y > -0.6f;

    // ---------- How it sounds ----------

    /// <summary>Metres from the middle of a set up to where its sound comes from.</summary>
    internal const float SpeakerUp = 0.3f;

    // Not constants, so they can be tried out while the game runs.
    internal static float LoudNear = 0.75f, LoudFar = 0.55f, Near = 1.5f, Far = 6f;
    internal static float SwitchTime = 0.8f; // Seconds from the bridge to the hall, when one comes up around you.

    /// <summary>
    /// How loud a set in the hall is. It isn't at the other end of the ship but in the same room, so you hear all of it. A
    /// little less than on the bridge, because there is a ball to listen to.
    /// </summary>
    internal static float Loud(float metres) => Mathf.Lerp(LoudNear, LoudFar, Mathf.InverseLerp(Near, Far, metres));

    // ---------- Pressing it while you play ----------

    /// <summary>How fast a finger may be, and the end of a bat or a cue. Metres a second, and seconds since it was faster.</summary>
    internal static float FingerFastest = 2f, FingerCalm = 0.05f, ThingFastest = 1f, ThingCalm = 0.2f;

    /// <summary>The cosine of how far from the middle of your sight a hand may press it: 50 degrees.</summary>
    internal static float Looks = 0.64f;

    /// <summary>
    /// Whether a hand that comes to the set means it. Not while a ball is in play or the cue lies on its bridge, and not
    /// where the panel of the game is. Nobody presses what he doesn't look at: a backswing does.
    /// </summary>
    /// <param name="isSeen">The controller. One that isn't seen stays where it was, and comes back somewhere else.</param>
    /// <param name="looks">The cosine of the angle between the way you look and the way to the hand.</param>
    internal static bool MayPress(bool isSeen, bool isCalm, bool isInPlay, bool isAtPanel, float looks) =>
        isSeen && isCalm && !isInPlay && !isAtPanel && looks >= Looks;

    /// <summary>How far before the set a hand is on its way to it, in metres, and how far beside it, in millimetres of the front.</summary>
    internal const float ReachFrom = 0.25f, ReachBeside = 40f;

    /// <summary>Whether a fingertip is on its way to it.</summary>
    /// <param name="x">On the front, in millimetres from its middle, as y.</param>
    /// <param name="through">Metres behind the front, so below 0 before it.</param>
    internal static bool IsReached(float x, float y, float through) => through > -ReachFrom && through < 0.05f
        && Mathf.Abs(x) < RadioFace.Width * 0.5f + ReachBeside && y < RadioFace.Height * 0.5f + ReachBeside && y > RadioFace.BoardLow - ReachBeside;
}

/// <summary>
/// Whether what presses has been slow for long enough. A stroke goes through a key much faster than a finger that looks for
/// it. No game objects.
/// </summary>
internal sealed class RadioCalm
{
    private readonly FingerPace _pace = new();
    private float _fastAt = float.NegativeInfinity;

    /// <summary>Every frame.</summary>
    /// <param name="isThing">The end of the bat or the cue presses, and not a finger.</param>
    public bool Step(float now, Vector3 place, bool isThing)
    {
        if (_pace.Step(now, place) > (isThing ? RadioPlaces.ThingFastest : RadioPlaces.FingerFastest))
        {
            _fastAt = now;
        }
        return now - _fastAt >= (isThing ? RadioPlaces.ThingCalm : RadioPlaces.FingerCalm);
    }
}

/// <summary>
/// How fast a fingertip is. That counts over a stretch and not from one picture to the next: they come unevenly, and one
/// that comes too early or too late looks like a jump. No game objects.
/// </summary>
internal sealed class FingerPace
{
    private const float Forget = 0.1f, Stretch = 0.05f; // Seconds without a picture, and seconds over which its speed counts.

    private readonly Vector3[] _places = new Vector3[32];
    private readonly float[] _times = new float[32];
    private int _last, _known;
    private float _pace;

    /// <summary>Every frame. Metres a second, and infinity as long as nothing is known about it.</summary>
    public float Step(float now, Vector3 place)
    {
        if (_known > 0 && now <= _times[_last])
        {
            return _pace; // The same picture again.
        }
        _known = _known > 0 && now - _times[_last] <= Forget ? Mathf.Min(_known + 1, _places.Length) : 1;
        _last = (_last + 1) % _places.Length;
        _places[_last] = place;
        _times[_last] = now;
        int before = 0;
        while (before < _known - 1 && now - _times[Before(before)] < Stretch)
        {
            before++;
        }
        float seconds = now - _times[Before(before)];
        return _pace = seconds > 0f ? (place - _places[Before(before)]).magnitude / seconds : float.PositiveInfinity;
    }

    private int Before(int pictures) => (_last - pictures + _places.Length) % _places.Length;
}
