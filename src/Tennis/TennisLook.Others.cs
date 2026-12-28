using HundoBuddy.Art;
using HundoBuddy.Halls;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// Who is at the other end: a friend with his bat and his gloves, the computer, who is a small drone, or the ball machine.
/// </summary>
internal static partial class TennisLook
{
    private static HallGlove _friendHand, _friendFree;
    private static MachineLook _machine;
    private static HallDrone _drone;
    private static double _droneAt;
    private static bool _isDressed;

    // The friend's body, and the colour that he has picked.
    private static RemoteVrHands _friendBody;
    private static Color _friendRing;

    // The glove is where his bat is, and his arm may be too short to get there. Farther apart than this it would only be a
    // hand that flies about, so his own hand stays. Metres, to begin with it and to end it.
    private static float _dressesFrom = 0.12f, _dressesTo = 0.25f;

    private static float _moodFor = 1.8f; // Seconds that the drone is happy or sad after a point.

    /// <summary>What is being played. Null: nobody feeds you, and the other bat is a friend's.</summary>
    public static TennisGame Game { get; set; }

    /// <summary>
    /// Has the models made ready while the table still hangs on the wall, or the first match begins with the plain shapes.
    /// Costs nothing when they are.
    /// </summary>
    public static void WantHands()
    {
        HallGlove.Want();
        HallBat.Want();
        HallDrone.Want();
        MachineLook.Want();
    }

    /// <summary>Whose bat the other one is, so that his own hands can wear the gloves. Null: nobody's, or he isn't seen.</summary>
    public static void MeetFriend(RemoteVrHands body)
    {
        if (!ReferenceEquals(body, _friendBody))
        {
            _friendBody = body;
            _friendRing = body ? body.RingColour : HallGlove.UsualRing;
        }
    }

    /// <summary>
    /// Where the wrist in the friend's glove is, so that the arm of his body ends in it. A glove holds a bat a little lower
    /// than the bare hand does, see FriendGrip.
    /// </summary>
    /// <returns>False while he wears none.</returns>
    public static bool TryGloveWrist(out Vector3 wrist, out Quaternion way)
    {
        wrist = _isDressed ? _friendHand.Wrist : Vector3.zero;
        way = _isDressed ? _friendHand.WristWay : Quaternion.identity;
        return _isDressed;
    }

    private static void BuildOthers()
    {
        _friendHand = new HallGlove(_root, HandsOrder);
        _friendFree = new HallGlove(_root, HandsOrder);
        _machine = new MachineLook(_root);
        _drone = new HallDrone(_root, HandsOrder);
    }

    private static void HideOthers()
    {
        _friendHand?.Hide();
        _friendFree?.Hide();
        _machine?.Hide();
        _drone?.Hide();
        _seenHim?.Hide();
        _seenOther?.Hide();
        _isDressed = false;
    }

    private static void ForgetOthers()
    {
        _friendHand?.Remove();
        _friendFree?.Remove();
        _machine?.Hide();
        _drone?.Remove();
        _friendHand = _friendFree = null;
        _machine = null;
        _drone = null;
        _friendBody = null;
        _isDressed = false;
        ForgetSeen();
    }

    private static void DrawFriend(in Picture picture)
    {
        HallLight light = HallRoom.Light;
        bool isComputer = Game != null && Game.TryRobot(Game.Shown, out _, out _), isFed = Game?.Feeder != null;
        // While you try out your bat, the machine stands where the computer was. It also comes when a friend is there, or its
        // balls would come out of him. He keeps his bat and his gloves: he really holds it, and an empty fist looks like a fault.
        bool hasBat = picture.HasFriendBat && !(isComputer && isFed);
        if (isFed)
        {
            _machine.Show(Game.Feeder, Game.Shown, light);
        }
        else
        {
            _machine.Hide();
        }
        Vector3 at = TennisAxes.ToTable(picture.FriendBat.Place);
        Quaternion way = TennisAxes.ToTable(picture.FriendBat.Way);
        if (hasBat && isComputer)
        {
            OverTable.Lift(ref at, ref way, TennisShapes.HandleEnd, TableSize);
            DrawDrone(in picture, at, way, light);
        }
        else
        {
            _drone.Hide();
        }
        float lit = picture.IsFriendFresh ? 1f : _lost;
        bool isModel = hasBat && _friendModel.Show(picture.FriendBatKind, at, way, light, lit);
        if (!isModel)
        {
            _friendModel.Hide();
        }
        _friendBat.Show(hasBat && !isModel);
        if (hasBat && !isModel)
        {
            _friendBat.Take(PlainBat(picture.FriendBatKind));
            _friendBat.Paint(new Color(1f, 1f, 1f, picture.IsFriendFresh ? 1f : 0.5f));
            _friendBat.Put(at, way);
        }
        DressFriend(in picture, hasBat && !isComputer, at, way, light, lit);
    }

    /// <summary>
    /// The gloves over his own two hands. The one with the bat is exactly where the bat is, and the other one on the wrist of
    /// his body. A hand that has a glove isn't drawn itself, see HandUnderGlove.
    /// </summary>
    private static void DressFriend(in Picture picture, bool isThere, Vector3 at, Quaternion way, HallLight light, float lit)
    {
        bool isLeft = picture.IsFriendLeft;
        _isDressed = isThere && TryWrist(isLeft, out Vector3 wrist, out _)
            && _friendHand.Show(picture.IsFriendPen ? GlovePose.Pen : GlovePose.Bat, isLeft, at, way, light, _friendRing, lit: lit)
            && (_friendHand.Wrist - wrist).magnitude < (_isDressed ? _dressesTo : _dressesFrom);
        if (_isDressed)
        {
            _friendBody.WearGlove(isLeft);
        }
        else
        {
            _friendHand.Hide();
        }
        if (_isDressed && TryWrist(!isLeft, out wrist, out Quaternion hand) && (picture.HasFriendPalm
            ? _friendFree.Show(GlovePose.Palm, !isLeft, TennisAxes.ToTable(picture.FriendPalm), hand, light, _friendRing, lit: lit)
            : _friendFree.ShowOnWrist(_friendBody.IsFist(!isLeft) ? GlovePose.Closed : GlovePose.Open, !isLeft, wrist, hand, light, _friendRing, lit)))
        {
            _friendBody.WearGlove(!isLeft);
        }
        else
        {
            _friendFree.Hide();
        }
    }

    /// <summary>Where a wrist of his body is, in the axes of the table: y out of the palm, z along the fingers.</summary>
    private static bool TryWrist(bool isLeft, out Vector3 wrist, out Quaternion way)
    {
        wrist = Vector3.zero;
        way = Quaternion.identity;
        if (!_friendBody || !_friendBody.TryWrist(isLeft, out wrist, out way))
        {
            return false;
        }
        wrist = _root.InverseTransformPoint(wrist);
        way = Quaternion.Inverse(_root.rotation) * way;
        return true;
    }

    /// <param name="at">Its bat as one sees it.</param>
    private static void DrawDrone(in Picture picture, Vector3 at, Quaternion way, HallLight light)
    {
        double shown = Game.Shown;
        Camera camera = MainCamera.camera;
        Vector3 eyes = camera ? _root.InverseTransformPoint(camera.transform.position) : Vector3.up;
        Game.TryRobot(shown + DroneFlight.Ahead, out V3 place, out Rot turn);
        Vector3 soon = TennisAxes.ToTable(place);
        Quaternion soonWay = TennisAxes.ToTable(turn);
        OverTable.Lift(ref soon, ref soonWay, TennisShapes.HandleEnd, TableSize);
        DroneTask task = DroneTask.Bat(at, way, soon, soonWay, TennisShapes.HandleEnd, new Vector3(0f, 0f, -(float)Sides.Sign(Game.Me)),
            picture.HasBall && !Game.IsBallDead ? TennisAxes.ToTable(picture.Ball) : eyes, TableSize);
        _drone.Show(in task, MoodOf(Game.LastPointTo, Game.Me, shown - Game.LastPointAt), (float)(shown - _droneAt), light);
        _droneAt = shown;
    }

    /// <summary>For the drone: half as wide and long as the table, and its top is the zero.</summary>
    internal static readonly Vector3 TableSize = new((float)Tennis.Ball.HalfWidth, 0f, (float)Tennis.Ball.HalfLength);

    /// <summary>How the computer feels so many seconds after the last point.</summary>
    internal static DroneMood MoodOf(Side wonBy, Side me, double since) =>
        !(since >= 0.0 && since < _moodFor) ? DroneMood.Calm : wonBy == me ? DroneMood.Sad : DroneMood.Happy;
}
