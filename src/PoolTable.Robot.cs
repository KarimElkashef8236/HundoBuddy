using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

// The computer as somebody who stands in the room: what it sees of you, and what you see of it.
internal sealed partial class PoolTable
{
    private static readonly RobotFace Face = new();
    private static readonly RoomShift Shift = new();
    private static string _asked; // What it wants of you.
    private static double _aboard;
    private static int _seenIn = -100;

    /// <summary>What it knows of you. Before its cue is asked for, so that it stands right in the very first picture.</summary>
    private static void SeeRobot()
    {
        if (Evening.Robot == null)
        {
            return;
        }
        _aboard = Shift.Step(PoolLook.IsInShip, Time.frameCount - _seenIn > 2 ? -1 : Time.unscaledDeltaTime);
        _seenIn = Time.frameCount;
        Evening.Robot.See(RoomOf(Views[PoolBalls.Cue].Place));
    }

    /// <summary>Its drone, after its cue has been drawn.</summary>
    private static void DrawRobot(in CueView robot, PoolMatch match, in HallFrame frame)
    {
        RobotSeat seat = Evening.Robot;
        BallView cueBall = Views[PoolBalls.Cue];
        RobotRoom room = RoomOf(cueBall.Place);
        string asks = seat.IsAsking ? "The computer would like to play from where you stand" : seat.IsHeld ? "The computer would like to get past you" : null;
        Face.Step(match, match.Me == Side.A ? Side.B : Side.A, asks != null, frame.Shown);
        // A cue ball that has gone down a pocket is nothing to look at.
        bool isAtYou = room.HasEyes && (Face.LooksAtYou || !cueBall.IsThere || cueBall.Place.z < 0);
        PoolLook.Drone(robot, room, seat.Jumps, isAtYou ? room.Eyes : cueBall.Place, Face.Mood, frame.Seconds);
        if (asks != null && asks != _asked)
        {
            PoolBoard.Tell(asks);
        }
        _asked = asks ?? (seat.IsAtBall ? _asked : null); // Once for each shot is enough.
    }

    private static RobotRoom RoomOf(V3 ball)
    {
        CueView mine = Cue.View;
        var room = new RobotRoom
        {
            Aboard = _aboard, Jumps = HallStand.Jumps, Ball = ball, Tip = mine.Tip, Way = mine.Way,
            HasCue = mine.State is CueState.Planted or CueState.OnRest,
            HasEyes = HallStand.TryEyes(out Vector3 eyes, out _), HasPanel = TennisPanel.TryAt(out Vector3 panel),
        };
        room.Eyes = PoolAxes.ToTable(eyes);
        room.Panel = PoolAxes.ToTable(panel);
        room.HasBoard = room.HasEyes;
        room.Board = PoolBoardLayout.Place(_plan.Table, room.Eyes.x < 0 ? 0 : 1, PoolLook.IsInShip, out _);
        return room;
    }
}
