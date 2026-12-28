using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using TMPro;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// Where the table is in the ship you are in: the folded one at a wall, where you take a bat or a cue, and TableRoot in the
/// middle of the room, from which everything else is measured. All of it are children of the ship, so they go where it goes, and
/// the game's saves don't know them.
/// </summary>
internal static class TennisPlace
{
    /// <summary>No wall is free. Then the bats and the cues hang around the doorway, with a sign over it.</summary>
    internal const byte NoRoom = 3;

    private const float Reach = 0.18f;     // Metres from the palm to a bat's handle.
    private const float CueReach = 0.14f;  // And to the middle of a cue, of which there is more to miss.
    private const float LookEvery = 1f;    // Seconds.
    private const float RoomSaidFor = 2f;  // Seconds that the sign shows which room you have chosen.
    private const float FriendReach = 0.6f; // Metres. His hand has gone on by the time we hear of what it took.

    // The middle of the table top in the ship, and the ship's floor in that room.
    private static readonly Vector3 Middle = new(-0.05f, -0.05f, -1.43f);
    private const float Floor = -0.81f;

    // Beside the opening in the front wall of the middle room, on either side of it. Then flat against the side wall.
    internal static readonly Vector3[] Spots =
    {
        new(-1.80f, Floor, -10.88f), new(1.80f, Floor, -10.88f), new(2.97f, Floor, -1.43f), new(-0.06f, Floor, -10.86f),
    };
    internal static readonly float[] Turns = { 0f, 0f, 270f, 0f };

    // Where the folded table can roll to from each of them, the best first, in its own axes: x along the wall, z into the room.
    // Half a metre from the walls beside the door the floor begins to rise and the ship's side is near. At the side wall you
    // play right in front of it, so there it only goes along the wall.
    internal static readonly Vector3[][] Ways =
    {
        new[] { new Vector3(0f, 0f, 0.45f), new Vector3(-0.45f, 0f, 0f) }, new[] { new Vector3(0f, 0f, 0.45f), new Vector3(0.45f, 0f, 0f) },
        new[] { new Vector3(0.6f, 0f, 0f), new Vector3(-0.6f, 0f, 0f) }, new Vector3[0],
    };

    private static readonly Collider[] InTheWay = new Collider[128];

    private static FoldedTable _folded;
    private static byte _spot;
    private static bool _isOpen, _areEndsChanged;
    private static int _takenBy = -1, _cueTakenBy = -1;
    private static float _nextLook;

    private static readonly WallHooks Bats = new(), Cues = new();
    private static readonly SignWords Words = new();
    private static readonly List<ushort> Friends = new();
    private static readonly Func<ushort, int> BatOf = friend => PickOf(friend, isCue: false), CueOf = friend => PickOf(friend, isCue: true);
    private static int _batPicked = -1, _cuePicked = -1; // The one that my hand has closed around last.

    /// <summary>What a closing hand takes a bat or a cue with. Everything after that is somebody else's business.</summary>
    private sealed class WallReach : Grab
    {
        private readonly bool _isCue;

        public WallReach(bool isCue) => _isCue = isCue;

        public override int Rank => HandDesk.Thing;

        public override bool Ready(Player player) => (_isCue ? TakeCue != null : TableTennis.IsOn) && _folded != null && _folded.Exists
            && !TennisStand.IsHeld && player.currentSub == Ship;

        public override float Distance(int hand, HandPlace at)
        {
            float distance;
            _ = _isCue ? _folded.NearestCue(at.Palm, out distance) : _folded.NearestBat(at.Palm, out distance);
            return distance <= (_isCue ? CueReach : Reach) && !(_isCue && _folded.IsAtKey(at, Time.unscaledTime)) ? distance : float.MaxValue;
        }

        public override string Hint(int hand, out string key)
        {
            key = _isCue ? "pool-cue" : "tennis-bat";
            return $"Close your grip to play {(_isCue ? "pool" : "table tennis")},\nor point and pull the trigger.";
        }

        public override string Missed(int hand, HandPlace at)
        {
            float distance;
            _ = _isCue ? _folded.NearestCue(at.Palm, out distance) : _folded.NearestBat(at.Palm, out distance);
            return distance < 0.6f ? $"{distance:F2} m from it" : null;
        }

        public override bool Take(int hand, HandPlace at)
        {
            Pick(_isCue, _isCue ? _folded.NearestCue(at.Palm, out _) : _folded.NearestBat(at.Palm, out _), hand);
            return false;
        }

        public override bool Hold(int hand, HandPlace at) => false;

        public override void LetGo(int hand, bool opened)
        {
        }
    }

    /// <summary>
    /// A bat or a cue is taken. Told in Tick: both games need both hands, and the desk is still busy with this one.
    ///
    /// Whatever you take, you may get the other thing: your friend's game counts. Then either of them will do.
    /// </summary>
    private static void Pick(bool isCue, int which, int hand)
    {
        _batPicked = isCue ? -1 : which;
        _cuePicked = isCue ? which : -1;
        (_takenBy, _cueTakenBy) = isCue ? (-1, hand) : (hand, -1);
    }

    /// <summary>Whether a click on a bat or a cue would take it: when a closing hand would, too.</summary>
    internal static bool MayTake(bool isCue) => (isCue ? TakeCue != null : TableTennis.IsOn) && _folded != null && _folded.Exists
        && !TennisStand.IsHeld && !HandDesk.HasBoth && Player.main.currentSub == Ship;

    /// <summary>The same as closing a hand on it, with the hand that you played with last.</summary>
    internal static void TakeFromAfar(bool isCue, int which)
    {
        if (MayTake(isCue))
        {
            Pick(isCue, which, TennisHands.IsLeft ? 0 : 1);
        }
    }

    /// <summary>The middle of the table top, or null when there is no table.</summary>
    public static Transform TableRoot { get; private set; }

    /// <summary>The Cyclops you are in, or null.</summary>
    public static SubRoot Ship { get; private set; }

    /// <summary>Somebody takes a bat. Hand 0 is the left one.</summary>
    public static Action<int> OnBatTaken;

    /// <summary>Somebody takes a cue. While nobody listens there is no pool, and no cue hangs on the wall.</summary>
    public static Action<int> TakeCue;

    /// <summary>One of the two games is switched on. Without them there is nothing at all.</summary>
    internal static bool IsOn { get; set; }

    /// <summary>At which wall the folded table stands. Every game of the session has to say the same.</summary>
    public static byte Spot
    {
        get => _spot;
        set
        {
            byte spot = Math.Min(value, NoRoom);
            if (spot != _spot)
            {
                _spot = spot;
                RemoveFolded();
            }
        }
    }

    public static void Register()
    {
        HandDesk.Add("A table tennis bat", new WallReach(isCue: false));
        HandDesk.Add("A pool cue", new WallReach(isCue: true));
    }

    /// <summary>Every frame.</summary>
    public static void Tick()
    {
        if (IsOn)
        {
            ModelStock.Want(FoldedTable.Model); // Early, so that it is there when you step into the ship.
        }
        float now = Time.unscaledTime;
        SubRoot ship = IsOn ? ShipLife.Aboard() : null;
        if (ship != Ship || now >= _nextLook || !TableRoot)
        {
            _nextLook = now + LookEvery;
            Stand(ship && ShipHome.IsLivingShip(ship) ? ship : null);
        }
        LookWhoPlays();
        if (_folded != null)
        {
            _folded.Show(Bats, Cues, TableTennis.IsOn, TakeCue != null);
            _folded.Say(Words.At(now));
            Camera camera = MainCamera.camera;
            _folded.Tick(now, Time.unscaledDeltaTime, camera ? camera.transform.position : Vector3.positiveInfinity);
        }
        int bat = _takenBy, cue = _cueTakenBy;
        _takenBy = _cueTakenBy = -1;
        if (bat >= 0 && Ship)
        {
            OnBatTaken?.Invoke(bat);
        }
        else if (cue >= 0 && Ship)
        {
            TakeCue?.Invoke(cue);
        }
    }

    /// <summary>The table goes with you from ship to ship. Every living Cyclops has one.</summary>
    private static void Stand(SubRoot ship)
    {
        if (ship != Ship || (!ship && TableRoot))
        {
            Remove();
            Ship = ship;
        }
        if (!ship)
        {
            return;
        }
        if (!TableRoot)
        {
            TableRoot = new GameObject("HundoBuddy table tennis").transform;
            TableRoot.SetParent(ship.transform, false);
            TableRoot.localPosition = Middle;
            Turn();
        }
        if ((_folded == null || !_folded.Exists) && FoldedTable.IsReady)
        {
            RemoveFolded();
            CyclopsHelmHUDManager helm = ship.GetComponentInChildren<CyclopsHelmHUDManager>(true);
            TextMeshProUGUI letters = helm ? helm.depthText : null;
            _folded = new FoldedTable(ship, Spots[_spot], Quaternion.Euler(0f, Turns[_spot], 0f), _spot == NoRoom, _isOpen, letters, NextRoom);
            WallTouch.Dress(_folded);
        }
    }

    /// <summary>You are in the ship, and no further than this from its games wall.</summary>
    internal static bool IsNear(float metres) => Ship && MainCamera.camera
        && (Ship.transform.InverseTransformPoint(MainCamera.camera.transform.position) - Spots[_spot]).sqrMagnitude < metres * metres;

    /// <summary>The folded table makes room for the one in the middle of the ship, or comes back.</summary>
    public static void Unfold(bool isOpen)
    {
        _isOpen = isOpen;
        _folded?.Unfold(isOpen, _folded.IsAtRest ? FreeWay() : default);
    }

    private static Vector3 FreeWay()
    {
        foreach (Vector3 way in Ways[_spot])
        {
            if (Ship && IsFree(_spot, 0.05f, FoldedTable.Height - 0.05f, 0f, way))
            {
                return way;
            }
        }
        return Vector3.zero;
    }

    /// <summary>Which bat and which cue is in whose hand. What I hold myself, and who else plays, both conductors have told HallGames.</summary>
    private static void LookWhoPlays()
    {
        HallKind mine = HallGames.Mine;
        Friends.Clear();
        HallGames.FriendsAtTennis?.Invoke(Friends);
        Bats.Follow(mine == HallKind.Tennis, Friends, _batPicked, BatOf);
        Friends.Clear();
        HallGames.FriendsAtPool?.Invoke(Friends);
        Cues.Follow(mine == HallKind.Pool, Friends, _cuePicked, CueOf);
    }

    /// <summary>The one that a friend has just taken: whatever hangs next to one of his hands. -1: he is nowhere near.</summary>
    private static int PickOf(ushort friend, bool isCue)
    {
        int pick = -1;
        float nearest = FriendReach;
        if (_folded == null || !_folded.Exists || !HandSync.DrawnHands.TryGetValue(friend, out RemoteVrHands hands) || !hands)
        {
            return pick;
        }
        for (int hand = 0; hand < 2; hand++)
        {
            if (!hands.TryPalm(hand == 0, out Vector3 palm))
            {
                continue;
            }
            int there = isCue ? _folded.NearestCue(palm, out float distance) : _folded.NearestBat(palm, out distance);
            if (distance < nearest)
            {
                pick = there;
                nearest = distance;
            }
        }
        return pick;
    }

    /// <summary>The key on the wall. While nobody plays it only changes the setting.</summary>
    private static void NextRoom()
    {
        HallRoom.Next();
        Words.Tell(HallRoom.Word, Time.unscaledTime, RoomSaidFor);
    }

    /// <summary>The sign's second line.</summary>
    internal static void Say(string words) => Words.Usual = words ?? "";

    /// <summary>
    /// The players change ends: the whole table turns round, and both of them are put at the other side with it. So the
    /// first player always plays at the same end of the numbers, and no rule has to know which way round the ship is.
    /// </summary>
    public static void TurnEnds(bool areChanged)
    {
        _areEndsChanged = areChanged;
        Turn();
    }

    private static void Turn()
    {
        if (TableRoot)
        {
            TableRoot.localRotation = Quaternion.Euler(0f, _areEndsChanged ? 270f : 90f, 0f);
        }
    }

    /// <summary>
    /// The first wall with nothing built in front of it, in this game's view of your ship. Lockers and the like count, but
    /// not what lies around.
    /// </summary>
    internal static byte FreeSpot()
    {
        if (!Ship)
        {
            return 0;
        }
        for (byte spot = 0; spot < NoRoom; spot++)
        {
            if (IsFree(spot, 0.05f, FoldedTable.Height - 0.05f, 0f)
                && IsFree(spot, FoldedTable.RackLow, FoldedTable.RackTop, FoldedTable.RackBack))
            {
                return spot;
            }
        }
        return NoRoom;
    }

    /// <summary>Whether nothing is built at this wall between two heights over the floor.</summary>
    /// <param name="behind">How far back to look, too.</param>
    /// <param name="way">And from there how far to one side or into the room.</param>
    private static bool IsFree(byte spot, float low, float high, float behind, Vector3 way = default)
    {
        Quaternion turn = Quaternion.Euler(0f, Turns[spot], 0f);
        var half = new Vector3((FoldedTable.Width + Mathf.Abs(way.x)) / 2f, (high - low) / 2f, (FoldedTable.Depth + behind + way.z) / 2f);
        Vector3 middle = Spots[spot] + turn * new Vector3(way.x / 2f, (low + high) / 2f, (FoldedTable.Depth - behind + way.z) / 2f);
        int hits = Physics.OverlapBoxNonAlloc(Ship.transform.TransformPoint(middle), half, InTheWay, Ship.transform.rotation * turn, ~0,
            QueryTriggerInteraction.Ignore);
        bool isFree = true;
        for (int i = 0; i < hits; i++)
        {
            isFree = isFree && !InTheWay[i].GetComponentInParent<Constructable>();
            InTheWay[i] = null;
        }
        return isFree;
    }

    /// <summary>Nothing is left of it. Safe to call at any time.</summary>
    public static void Reset()
    {
        Remove();
        Ship = null;
        _isOpen = _areEndsChanged = false;
        _takenBy = _cueTakenBy = _batPicked = _cuePicked = -1;
        _spot = 0;
        Bats.Clear();
        Cues.Clear();
        Words.Usual = "";
    }

    private static void Remove()
    {
        RemoveFolded();
        if (TableRoot)
        {
            UnityEngine.Object.Destroy(TableRoot.gameObject);
        }
        TableRoot = null;
    }

    private static void RemoveFolded()
    {
        _folded?.Remove();
        _folded = null;
    }
}
