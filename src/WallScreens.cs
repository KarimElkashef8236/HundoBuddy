using System;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The larger video screen on a wall of the ship: at the first of a few places where the players haven't built anything. It
/// turns a little to whoever stands before it, like the one at the helm. It is only there while a video plays.
/// </summary>
internal static class WallScreen
{
    private const float LookEvery = 2f; // Seconds, for what the players have built.

    // Not constants, so they can be tried out while the game runs.
    private static float _turnsAt = 10f, _turnTime = 0.5f; // Degrees that you go round it before it turns after you, and seconds.


    private static SubRoot _ship;
    private static ModelThing _bracket;
    private static Transform _turns, _holds;
    private static ScreenLook _screen;
    private static int _place = -1;
    private static float _lookAt, _turn, _down;
    private static bool _isTurning;

    /// <summary>Null when there is none.</summary>
    public static ScreenLook Screen => _screen is { Exists: true } ? _screen : null;

    /// <summary>Every frame while a video plays and you are aboard.</summary>
    public static void Tick(SubRoot ship, float now)
    {
        if (!ReferenceEquals(ship, _ship))
        {
            Remove();
            _ship = ship;
        }
        if (TennisHall.HidesShip)
        {
            return; // What is made now would stand in the middle of the hall.
        }
        if (now >= _lookAt)
        {
            _lookAt = now + LookEvery;
            int free = FirstFree();
            if (free != _place || (free >= 0 && Screen == null))
            {
                Remove();
                _ship = ship;
                _lookAt = now + LookEvery;
                _place = free;
                if (free >= 0)
                {
                    Build();
                }
            }
        }
        if (Screen != null)
        {
            Turn();
        }
    }

    public static void Remove()
    {
        if (_ship is null)
        {
            return;
        }
        _screen?.Remove();
        _bracket?.Remove();
        _screen = null;
        _bracket = null;
        _ship = null;
        _place = -1;
        _lookAt = 0f;
        _isTurning = false;
    }

    private static int FirstFree()
    {
        int place = 0;
        while (place < ScreenArm.Walls.Length && !IsFree(ScreenArm.Walls[place].At, ScreenArm.Walls[place].Turn))
        {
            place++;
        }
        return place < ScreenArm.Walls.Length ? place : -1;
    }

    private static bool IsFree(Vector3 at, float turned)
    {
        Quaternion turn = Quaternion.Euler(0f, turned, 0f);
        return FreeWall.IsFree(_ship, at + turn * ScreenArm.WallRoom, ScreenArm.WallRoomHalf, turn);
    }

    private static void Build()
    {
        (_, Vector3 at, float turned) = ScreenArm.Walls[_place];
        _bracket = ModelStock.Make(ScreenArm.Model, _ship.transform, "Wall").LitByPlace();
        _bracket.Root.name = "HundoBuddyVideoWall";
        _bracket.Root.localPosition = at;
        _bracket.Root.localRotation = Quaternion.Euler(0f, turned, 0f);
        _bracket.Root.localScale = Vector3.one * ScreenArm.WallSize;
        _turns = _bracket.Find("Turn");
        _holds = _bracket.Find("WallHolds");
        _screen = ScreenLook.InShip(_holds);
        _isTurning = false;
        (_turn, _down) = HasReader(at, turned, out Vector3 eyes) ? Wanted(at, turned, eyes) : (0f, 0f);
        Draw();
    }

    private static (float Turn, float Down) Wanted(Vector3 at, float turned, Vector3 eyes) =>
        ScreenArm.OnWall(at, turned, eyes, ScreenArm.Walls[_place].Name == "Bridge" ? ScreenArm.TurnMostOnBridge : ScreenArm.TurnMost);

    private static bool HasReader(Vector3 at, float turned, out Vector3 eyes) =>
        ShipLife.EyesIn(_ship, out eyes) && ScreenMoves.IsBeforeWall(at, turned, eyes);

    private static void Turn()
    {
        (_, Vector3 at, float turned) = ScreenArm.Walls[_place];
        if (!HasReader(at, turned, out Vector3 eyes))
        {
            _isTurning = false;
            return;
        }
        (float turn, float down) = Wanted(at, turned, eyes);
        float off = Math.Max(Math.Abs(turn - _turn), Math.Abs(down - _down));
        _isTurning = off > (_isTurning ? 0.3f : _turnsAt);
        if (_isTurning)
        {
            float share = 1f - Mathf.Exp(-Time.deltaTime / _turnTime);
            _turn += (turn - _turn) * share;
            _down += (down - _down) * share;
            Draw();
        }
    }

    private static void Draw()
    {
        _turns.localRotation = Quaternion.Euler(0f, _turn, 0f);
        _holds.localRotation = Quaternion.Euler(-_down, 0f, 0f);
    }
}

/// <summary>
/// The same screens for whoever plays in one of the halls, where nothing of the ship can be seen: one at each end, on the wall
/// or beside the score board. They are there while a video plays, and gone as soon as the ship can be seen again.
/// </summary>
internal static class HallScreens
{
    private const float SettlesIn = 0.15f; // Seconds. One room takes the place of another within a few pictures.

    private static readonly ScreenLook[] Both = new ScreenLook[2];

    private static Transform _place;
    private static HallLight _light;
    private static HallWalls _walls;
    private static float _since;

    /// <summary>Null when there is none. end: 0 or 1.</summary>
    public static ScreenLook Screen(int end) => Both[end] is { Exists: true } ? Both[end] : null;

    /// <summary>Every frame while a video plays and you are aboard.</summary>
    public static void Tick(float now)
    {
        HallWalls walls = TennisHall.HidesShip ? HallRoom.Walls : HallWalls.None;
        HallLight light = walls == HallWalls.None ? null : HallRoom.Light;
        if (walls != _walls || !ReferenceEquals(light, _light) || !ReferenceEquals(TennisHall.Place, _place))
        {
            Remove();
            _walls = walls;
            _light = light;
            _place = TennisHall.Place;
            _since = now;
        }
        if (light != null && Both[0] == null && now - _since >= SettlesIn)
        {
            Build();
        }
    }

    public static void Remove()
    {
        for (int end = 0; end < Both.Length; end++)
        {
            Both[end]?.Remove();
            Both[end] = null;
        }
        _walls = HallWalls.None;
        _light = null;
        _place = null;
    }

    private static void Build()
    {
        for (int end = 0; end < Both.Length; end++)
        {
            ScreenMoves.Spot spot = ScreenMoves.InHall(end, isOnWall: _walls != HallWalls.Dark);
            ScreenLook made = Both[end] = ScreenLook.InHall(_place, _light);
            made.Root.name = "HundoBuddyVideoInHall";
            made.Root.localPosition = new Vector3(HallRoom.MiddleX, HallRoom.Floor, HallRoom.MiddleZ) + spot.At;
            made.Root.localRotation = Quaternion.Euler(-spot.Lean, spot.Turn, 0f);
            made.Root.localScale = Vector3.one * spot.Size;
        }
    }
}
