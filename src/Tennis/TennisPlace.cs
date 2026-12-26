using System;
using TMPro;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// Where the table is in the ship you are in: the folded one at a wall, where you take a bat, and TableRoot in the middle
/// of the room, from which everything else is measured. All of it are children of the ship, so they go where it goes, and
/// the game's saves don't know them.
/// </summary>
internal static class TennisPlace
{
    /// <summary>No wall is free. Then there is only a sign with the two bats, over the doorway.</summary>
    internal const byte NoRoom = 3;

    private const float Reach = 0.12f;     // Metres from the palm to a bat's handle.
    private const float LookEvery = 1f;    // Seconds.

    // The middle of the table top in the ship, and the ship's floor in that room.
    private static readonly Vector3 Middle = new(-0.05f, -0.05f, -1.43f);
    private const float Floor = -0.81f;

    // Beside the opening in the front wall of the middle room, on either side of it. Then flat against the side wall.
    private static readonly Vector3[] Spots =
    {
        new(-1.80f, Floor, -10.88f), new(1.80f, Floor, -10.88f), new(2.97f, Floor, -1.43f), new(0.02f, Floor, -10.86f),
    };
    private static readonly float[] Turns = { 0f, 0f, 270f, 0f };
    private static readonly Collider[] InTheWay = new Collider[128];

    private static FoldedTable _folded;
    private static byte _spot;
    private static bool _isOpen, _areEndsChanged;
    private static int _batsOut, _takenBy = -1;
    private static string _words = "";
    private static float _nextLook;

    /// <summary>What a closing hand takes a bat with. Everything after that is somebody else's business.</summary>
    private sealed class BatReach : Grab
    {
        public override int Rank => HandDesk.Thing;

        public override bool Ready(Player player) => _folded != null && _folded.Exists && !TennisStand.IsHeld && player.currentSub == Ship;

        public override float Distance(int hand, HandPlace at)
        {
            float distance = _folded.DistanceToBat(at.Palm);
            return distance <= Reach ? distance : float.MaxValue;
        }

        public override bool Take(int hand, HandPlace at)
        {
            _takenBy = hand; // Told in Tick: taking a bat needs both hands, and the desk is still busy with this one.
            return false;
        }

        public override bool Hold(int hand, HandPlace at) => false;

        public override void LetGo(int hand, bool opened)
        {
        }
    }

    /// <summary>The middle of the table top, or null when there is no table.</summary>
    public static Transform TableRoot { get; private set; }

    /// <summary>The Cyclops you are in, or null.</summary>
    public static SubRoot Ship { get; private set; }

    /// <summary>Somebody takes a bat. Hand 0 is the left one.</summary>
    public static Action<int> OnBatTaken;

    /// <summary>The setting. Without it there is nothing at all.</summary>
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

    public static void Register() => HandDesk.Add("A table tennis bat", new BatReach());

    /// <summary>Every frame.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        SubRoot ship = IsOn ? ShipLife.Aboard() : null;
        if (ship != Ship || now >= _nextLook || !TableRoot)
        {
            _nextLook = now + LookEvery;
            Stand(ship && ShipHome.IsLivingShip(ship) ? ship : null);
        }
        _folded?.Tick(Time.unscaledDeltaTime);
        int hand = _takenBy;
        _takenBy = -1;
        if (hand >= 0 && Ship)
        {
            OnBatTaken?.Invoke(hand);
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
        if (_folded == null || !_folded.Exists)
        {
            RemoveFolded();
            CyclopsHelmHUDManager helm = ship.GetComponentInChildren<CyclopsHelmHUDManager>(true);
            TextMeshProUGUI letters = helm ? helm.depthText : null;
            _folded = new FoldedTable(ship.transform, Spots[_spot], Quaternion.Euler(0f, Turns[_spot], 0f), _spot == NoRoom, letters);
            _folded.Unfold(_isOpen);
            _folded.ShowBats(_batsOut);
            _folded.Say(_words);
        }
    }

    /// <summary>The table comes out of the folded one, or goes back into it.</summary>
    public static void Unfold(bool isOpen)
    {
        _isOpen = isOpen;
        _folded?.Unfold(isOpen);
    }

    /// <summary>How many of the two bats somebody has in the hand.</summary>
    internal static void ShowBats(int taken)
    {
        if (taken != _batsOut)
        {
            _batsOut = taken;
            _folded?.ShowBats(taken);
        }
    }

    /// <summary>The sign's second line.</summary>
    internal static void Say(string words)
    {
        _words = words ?? "";
        _folded?.Say(_words);
    }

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
        var half = new Vector3(FoldedTable.Width / 2f, FoldedTable.Height / 2f - 0.05f, FoldedTable.Depth / 2f);
        for (byte spot = 0; spot < NoRoom; spot++)
        {
            Quaternion turn = Quaternion.Euler(0f, Turns[spot], 0f);
            Vector3 middle = Spots[spot] + turn * new Vector3(0f, FoldedTable.Height / 2f, FoldedTable.Depth / 2f);
            int hits = Physics.OverlapBoxNonAlloc(Ship.transform.TransformPoint(middle), half, InTheWay, Ship.transform.rotation * turn, ~0,
                QueryTriggerInteraction.Ignore);
            bool isFree = true;
            for (int i = 0; i < hits; i++)
            {
                isFree = isFree && !InTheWay[i].GetComponentInParent<Constructable>();
                InTheWay[i] = null;
            }
            if (isFree)
            {
                return spot;
            }
        }
        return NoRoom;
    }

    /// <summary>Nothing is left of it. Safe to call at any time.</summary>
    public static void Reset()
    {
        Remove();
        Ship = null;
        _isOpen = _areEndsChanged = false;
        _batsOut = 0;
        _takenBy = -1;
        _spot = 0;
        _words = "";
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
