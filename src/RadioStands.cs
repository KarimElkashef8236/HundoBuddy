using System;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

/// <summary>One place where a radio stands now, and how it is turned there.</summary>
internal sealed class RadioStand
{
    private readonly float _turnsMost;

    /// <summary>The one at the helm.</summary>
    /// <param name="set">Null without the model.</param>
    public RadioStand(Transform on, Vector3 at, float size, RadioSet set)
    {
        On = on;
        At = at;
        Size = size;
        Set = set;
    }

    /// <summary>One by the games, on a short post and with the large keys below it.</summary>
    /// <param name="turnsMost">Degrees to either side.</param>
    public RadioStand(Transform on, Vector3 at, RadioSet set, float turnsMost) : this(on, at, RadioPlaces.Size, set)
    {
        HasBoard = true;
        _turnsMost = turnsMost;
        Set.StandLower(RadioPlaces.High, Size);
        Aim(RadioPlaces.Faces, RadioPlaces.LeansMost * 0.5f);
    }

    /// <summary>The ship, or the hall in it. Both have the ship's axes.</summary>
    public Transform On { get; }

    /// <summary>What it turns around.</summary>
    public Vector3 At { get; }

    public float Size { get; }

    public RadioSet Set { get; }

    public bool HasBoard { get; }

    public float Turn { get; private set; }

    public float Lean { get; private set; }

    /// <summary>Where the plane with its words is. A panel is read from the side its z points away from.</summary>
    public Quaternion Way => Quaternion.Euler(Lean, Turn, 0f);

    public Vector3 Front => At + Way * new Vector3(0f, 0f, -RadioFace.Front * Size);

    public bool Exists => On && (Set == null || Set.Exists);

    /// <summary>How it would look at these eyes, as far as it can. False from right above.</summary>
    public bool Towards(Vector3 eyes, out float turn, out float lean)
    {
        bool isThere = RadioFace.Aim(At - eyes, out turn, out lean);
        if (HasBoard)
        {
            turn = RadioPlaces.Turned(turn, _turnsMost);
            lean = RadioPlaces.Leans(lean);
        }
        return isThere;
    }

    public void Aim(float turn, float lean)
    {
        Turn = turn;
        Lean = lean;
        Set?.Aim(turn, lean);
    }
}

/// <summary>
/// The radios of the ship you are in: the one at the helm, one beside the folded table on the wall, and while you play one
/// at each side of the long wall behind the tables. They come and go here. What is on them, and what a key does, is
/// RadioPanel's.
///
/// Those in the hall hang on the hall itself, because nothing else of the ship is drawn while it is around you. They are
/// made anew when another room takes its place, as they stand in the light of that one, and are gone in the picture in
/// which the ship comes back.
/// </summary>
internal static class RadioStands
{
    private const float LookEvery = 2f;     // Seconds, for what the players have built.
    private const float SettlesIn = 0.15f;  // Seconds. One room takes the place of another within a few pictures.

    private static readonly RadioStand[] All = new RadioStand[RadioPlaces.Count];
    private static readonly float[] Away = new float[RadioPlaces.Count];

    private static SubRoot _ship;

    // What is around the game. In "your Cyclops" there are no walls, and the light is the ship's.
    private static bool _hasGame;
    private static HallWalls _walls;
    private static HallLight _light;
    private static Transform _hall;
    private static float _since, _lookAt;
    private static readonly int[] Choice = new int[RadioPlaces.Count];

    private static bool _isWallInSight;

    /// <summary>The one that stands there, or null.</summary>
    public static RadioStand Of(RadioAt where) => All[(int)where];

    /// <summary>Puts up the one at the helm. The others come when there is a place for them.</summary>
    public static void Open(SubRoot ship, RadioStand helm)
    {
        Remove();
        _ship = ship;
        All[(int)RadioAt.Helm] = helm;
    }

    public static void Remove()
    {
        for (int i = 0; i < All.Length; i++)
        {
            Remove((RadioAt)i);
        }
        ForgetHall();
        _ship = null;
        _lookAt = 0f;
    }

    /// <summary>Every frame while you are aboard.</summary>
    public static void Tick(float now)
    {
        if (!ModelStock.IsReady(RadioSet.Model))
        {
            return; // There is one of plain cards at the helm, and that has to do.
        }
        FollowHall(now);
        if (now < _lookAt)
        {
            return;
        }
        _lookAt = now + LookEvery;
        if (_hasGame && _walls == HallWalls.None && now - _since >= SettlesIn)
        {
            FindPlace(RadioAt.HallLeft);
            FindPlace(RadioAt.HallRight);
        }
        if (!TennisHall.HidesShip)
        {
            FindWall(); // Behind the walls of a hall there is time for that later.
        }
    }

    /// <summary>Which of them you are at, or would be.</summary>
    /// <param name="now">Where the words are.</param>
    /// <param name="eyes">In the axes of the ship.</param>
    public static RadioAt Nearest(RadioAt now, Vector3 eyes)
    {
        bool hidesShip = TennisHall.HidesShip;
        for (int i = 0; i < All.Length; i++)
        {
            bool isInShip = i is (int)RadioAt.Helm or (int)RadioAt.GamesWall;
            bool isSeen = All[i] != null && !(isInShip && hidesShip) && (i != (int)RadioAt.GamesWall || _isWallInSight);
            Away[i] = isSeen ? (All[i].At - eyes).magnitude : float.MaxValue;
        }
        int nearest = RadioPlaces.Nearest((int)now, Away);
        return All[nearest] != null ? (RadioAt)nearest : RadioAt.Helm;
    }

    /// <summary>What can be seen of them from afar: the lamp, and nothing of one that is behind a wall or on another deck.</summary>
    public static void Show(bool isOn, Vector3 eyes)
    {
        foreach (RadioStand stand in All)
        {
            stand?.Set?.Light(isOn);
        }
        _isWallInSight = RadioPlaces.SeesGamesWall(eyes);
        Of(RadioAt.GamesWall)?.Set.Show(_isWallInSight);
    }

    /// <summary>The set in the hall that you hear. False when there is none, and then the music comes from the bridge.</summary>
    /// <param name="ears">In the axes of the ship.</param>
    /// <param name="from">Where it comes from.</param>
    public static bool TryHear(Vector3 ears, out Vector3 from)
    {
        RadioStand left = Of(RadioAt.HallLeft), right = Of(RadioAt.HallRight), one = left ?? right;
        if (left != null && right != null)
        {
            one = (left.At - ears).sqrMagnitude <= (right.At - ears).sqrMagnitude ? left : right;
        }
        from = one != null ? one.At + new Vector3(0f, RadioPlaces.SpeakerUp, 0f) : default;
        return one != null;
    }

    // ---------- By the tables ----------

    private static void FollowHall(float now)
    {
        Transform hall = TennisHall.Place;
        HallWalls walls = hall && TennisHall.HidesShip ? HallRoom.Walls : HallWalls.None;
        HallLight light = walls != HallWalls.None ? HallRoom.Light : null;
        // While a hall fades in or out there is none of both.
        bool isAboard = hall && walls == HallWalls.None && (HallGames.Mine != HallKind.None || HallWatcher.Kind != HallKind.None) && HallRoom.Around == Surroundings.Cyclops && TennisHall.IsGone;
        bool hasGame = isAboard || light != null;
        if (hasGame != _hasGame || walls != _walls || !ReferenceEquals(light, _light) || !ReferenceEquals(hall, _hall))
        {
            ForgetHall();
            _hasGame = hasGame;
            _walls = walls;
            _light = light;
            _hall = hall;
            _since = now;
            _lookAt = Mathf.Min(_lookAt, now + SettlesIn);
        }
        if (light != null && now - _since >= SettlesIn)
        {
            PutInHall(RadioAt.HallLeft);
            PutInHall(RadioAt.HallRight);
        }
    }

    private static void ForgetHall()
    {
        Remove(RadioAt.HallLeft);
        Remove(RadioAt.HallRight);
        _hasGame = false;
        _walls = HallWalls.None;
        _light = null;
        _hall = null;
    }

    private static void PutInHall(RadioAt which)
    {
        if (Of(which) == null)
        {
            Put(which, _hall, RadioPlaces.InHall(which, _walls, 0), RadioPlaces.TurnsMost, _light);
        }
    }

    /// <summary>With the ship around the game: the first place where nobody has built anything. It stays there as long as that is so.</summary>
    private static void FindPlace(RadioAt which)
    {
        if (Of(which) != null)
        {
            if (IsFree(RadioPlaces.InHall(which, _walls, Choice[(int)which])))
            {
                return;
            }
            Remove(which);
        }
        for (int i = 0; i < RadioPlaces.ChoicesInHall(_walls); i++)
        {
            Vector2 at = RadioPlaces.InHall(which, _walls, i);
            if (IsFree(at))
            {
                Choice[(int)which] = i;
                Put(which, _hall, at, 180f); // You can also come from behind it.
                return;
            }
        }
    }

    // ---------- Beside the folded table ----------

    private static void FindWall()
    {
        Vector2[] places = RadioPlaces.BesideGames(TennisPlace.Ship == _ship ? TennisPlace.Spot : byte.MaxValue);
        RadioStand now = Of(RadioAt.GamesWall);
        if (now != null && Array.Exists(places, at => at.x == now.At.x && IsFree(at)))
        {
            return;
        }
        Remove(RadioAt.GamesWall);
        foreach (Vector2 at in places)
        {
            if (IsFree(at))
            {
                Put(RadioAt.GamesWall, _ship.transform, at, RadioPlaces.TurnsMost);
                return;
            }
        }
    }

    // ---------- Both ----------

    private static bool IsFree(Vector2 at) =>
        FreeWall.IsFree(_ship, new Vector3(at.x, HallRoom.Floor + RadioPlaces.RoomUp, at.y), RadioPlaces.Room, Quaternion.identity);

    private static void Put(RadioAt which, Transform on, Vector2 at, float turnsMost, HallLight light = null)
    {
        var middle = new Vector3(at.x, HallRoom.Floor + RadioPlaces.High, at.y);
        RadioSet set = light != null ? new RadioSet(on, middle, RadioPlaces.Size, light) : new RadioSet(on, middle, RadioPlaces.Size);
        All[(int)which] = new RadioStand(on, middle, set, turnsMost);
    }

    private static void Remove(RadioAt which)
    {
        All[(int)which]?.Set?.Remove();
        All[(int)which] = null;
    }
}
