using System;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

// What somebody sees who stands in the ship without a cue while a friend plays: the table, and near it also the balls, the
// cues, and what is on the board. PoolOnlooker knows how the balls lie.
internal sealed partial class PoolTable
{
    // Metres from the table. Further away nothing is asked for, and then the friend's PC sends nothing either.
    private static float _looksFrom = 9f, _looksUntil = 11f;

    // A count of its own: when it fails, the friend's balls aren't seen any more, and playing still works.
    private static readonly HookGuard Looking = new("looking on at the pool table");

    private static bool _isShownAboard, _isLooking;
    private static double _lookedAt;
    private static readonly RobotFace SeenFace = new();
    private static V3 _cueBallLay; // Before the shot: from there it is measured how far a cue is drawn back.

    /// <summary>Every frame. Friends play, and I am in the ship: I see it, and the board says what I can do.</summary>
    private static void ShowAboard(double now)
    {
        if (_isAt)
        {
            _isShownAboard = _isLooking = false; // The same table is mine now.
            return;
        }
        SubRoot ship = TennisPlace.Ship;
        // Never in the middle of a tennis table: a friend with an older HundoBuddy may play tennis while the others play pool.
        bool isThere = ship && Talk.IsFriendAtTable && HallGames.Running == HallKind.Pool;
        bool isNear = isThere && Looking.On && PoolWire.IsThere && (HallWatcher.Kind == HallKind.Pool || IsNearTable(ship));
        PoolMatch match = Evening.LookOn(now, isNear) ? Evening.Onlooker.Match : null;
        if (match == null)
        {
            LookAway();
        }
        if (!isThere)
        {
            if (_isShownAboard)
            {
                Safely(ClearTable);
            }
            return;
        }
        PoolRules rules = match?.Rules ?? Talk.FriendsRules;
        TablePlan table = TablePlan.Of(rules.Table);
        if (!_isShownAboard || _ship != ship || !_root || !ReferenceEquals(PoolLook.Table, table))
        {
            PutRoot(ship, table);
            PoolLook.Build(_root, table);
            PoolBoard.Build(_root, table);
            _isShownAboard = true;
        }
        PoolLook.For(match != null ? GameOf(match) : rules.Game);
        bool isInHall = HallWatcher.Kind == HallKind.Pool;
        PoolLook.ShowSeen(isInHall);
        string hint = isInHall ? "" : !CanPlayHere ? "You need a headset to play" : Talk.FreeEnd == Side.None ? "The table is taken" : "Take the other cue";
        if (match == null)
        {
            PoolBoard.Tell(hint);
            return;
        }
        try
        {
            LookOn(match, now, hint);
        }
        catch (Exception e)
        {
            Looking.Failed(e);
            LookAway();
        }
    }

    /// <summary>A friend plays pool in this ship. Any HundoBuddy that has the pool shows it to whoever looks on.</summary>
    private static bool TryLookAt(out SeenHall seen)
    {
        seen = default;
        ushort before = Evening.Onlooker.IsLooking ? Evening.Onlooker.Player : (ushort)0;
        if (_isAt || !IsOn || !Looking.On || !PoolWire.IsThere || !_root || !_isShownAboard || !Talk.TryPlayer(before, out ushort player, out _))
        {
            return false;
        }
        bool isNew = PeerCheck.Knows(player, TableTennis.FirstWithCrowd);
        seen.Player = player;
        seen.Table = _root;
        seen.Half = HallRoom.ForPool;
        seen.Room = RoomTalk.Of(player, TennisHub.Now) ?? (isNew ? Surroundings.DarkHall : null);
        seen.CanStepIn = isNew && CanPlayHere && Talk.FreeEnd != Side.None;
        return true;
    }

    private static bool IsNearTable(SubRoot ship)
    {
        Camera eyes = MainCamera.camera;
        if (!eyes)
        {
            return false;
        }
        Vector3 table = ship.transform.TransformPoint(new Vector3(HallRoom.MiddleX, HallRoom.Floor, HallRoom.MiddleZ));
        float most = _isLooking ? _looksUntil : _looksFrom;
        return (eyes.transform.position - table).sqrMagnitude < most * most;
    }

    /// <summary>One picture of the friend's match, in the same order as one of mine.</summary>
    private static void LookOn(PoolMatch match, double now, string hint)
    {
        PoolOnlooker onlooker = Evening.Onlooker;
        ushort player = onlooker.Player;
        var frame = new HallFrame { Now = now, Shown = now + TennisHub.Lead, Seconds = _isLooking ? (float)(now - _lookedAt) : 0f };
        _lookedAt = now;
        if (!_isLooking || !ReferenceEquals(match, _drawnMatch))
        {
            bool isNewRack = _isLooking && match.Version >> 8 == 0;
            _onAtStrike = isNewRack ? 0 : match.Layout.On; // Balls that lay there before I came aren't racked now.
            _isLooking = true;
            _drawnMatch = match;
            _racked = _onBefore = 0;
            _nextBoard = 0;
            Hearing.Restart();
            PoolSpeaker.Want();
            PoolBoard.Tell(null); // What I can do stood over everything else until now.
        }
        FriendCue his = onlooker.CueOf(player);
        bool hasCue = his.TryCue(frame.Shown, out CueMessage cue);
        bool hasHands = his.TryHands(frame.Shown, out HandsMessage hands);
        HoldHisBall(match, hasHands, hands);
        onlooker.Play(frame.Shown);
        Work(match, frame.Shown);

        match.Balls(frame.Shown, Views);
        PoolLook.Balls(Views, 0f);
        PoolLook.Potted(Potted(match));
        PoolLook.Pocket(match.CalledPocket);
        bool hasSecond = onlooker.OtherCueOf(player).TryCue(frame.Shown, out CueMessage second);
        // The drone holds what is drawn as the other cue, so then his own is the second one.
        bool isDrone = hasSecond && onlooker.IsAgainstComputer;
        PoolLook.OtherCue(isDrone ? second : cue, isDrone || hasCue);
        PoolLook.SecondCue(isDrone ? cue : second, isDrone ? hasCue : hasSecond);
        if (isDrone)
        {
            DrawSeenRobot(match, second, hasCue, cue, hasHands, hands, frame);
        }
        DrawFriendsLine(match, hasCue, cue, Talk.HelpOf(player));
        if (hasCue)
        {
            PoolFriend.Pose(player, _root, _plan.Table, cue, hands, hasHands);
            PoolLook.NoteFriendsHands(cue, hands, hasHands, HisBall(match, hasHands, hands));
        }
        else
        {
            PoolFriend.LetGo();
        }

        while (onlooker.TryNews(out PoolNews news))
        {
            HearBalls(match, news);
        }
        Listen(match, frame);
        PoolSpeaker.Tick();
        if (now >= _nextBoard)
        {
            _nextBoard = now + BoardEvery;
            bool isHisA = match.Me != Side.A;
            string help = PoolWords.Help(Talk.HelpOf(player));
            PoolBoard.Show(match.Now, Evening.SeenBoard(frame.Shown, hint), Evening.SeenName(Side.A), Evening.SeenName(Side.B),
                isHisA ? help : "", isHisA ? "" : help);
            PoolBoard.Clock(Evening.Clock);
        }
    }

    /// <summary>The computer that he plays against. Only its cue comes over the line, and its drone follows from that.</summary>
    private static void DrawSeenRobot(PoolMatch match, in CueMessage robot, bool hasCue, in CueMessage his, bool hasHands, in HandsMessage hands,
        in HallFrame frame)
    {
        BallView ball = Views[PoolBalls.Cue];
        if (match.Moment == PoolMoment.Rest && ball.IsThere)
        {
            _cueBallLay = ball.Place;
        }
        V3 to = _cueBallLay - robot.Tip;
        double behind = to.x * robot.Way.x + to.y * robot.Way.y + to.z * robot.Way.z - _plan.Table.Radius;
        var view = new CueView
        {
            Tip = robot.Tip, Way = robot.Way, State = robot.State, Grip = V3.Add(robot.Tip, robot.Way, -robot.Fist), Solid = 1,
            Behind = Math.Max(-PoolDrone.Swing, Math.Min(PoolDrone.Swing, behind)),
        };
        var room = new RobotRoom
        {
            Aboard = 1, Ball = ball.Place, Tip = his.Tip, Way = his.Way, HasCue = hasCue && his.State is CueState.Planted or CueState.OnRest,
            HasEyes = hasHands, Eyes = hands.Eyes,
        };
        SeenFace.Step(match, match.Me, false, frame.Shown); // Whom I look at is always the other side.
        bool isAtHim = hasHands && (SeenFace.LooksAtYou || !ball.IsThere || ball.Place.z < 0);
        PoolLook.Drone(view, room, 0, isAtHim ? hands.Eyes : ball.Place, SeenFace.Mood, frame.Seconds);
    }

    /// <summary>There is nothing to look at any more, or I am too far away. The table itself stays while friends are at it.</summary>
    private static void LookAway()
    {
        if (!_isLooking)
        {
            return;
        }
        _isLooking = false;
        _drawnMatch = null;
        Safely(PoolFriend.LetGo);
        Safely(PoolSpeaker.Clear);
        Safely(HideBalls);
    }

    private static void HideBalls()
    {
        Array.Clear(Views, 0, Views.Length);
        PoolLook.Balls(Views, 0f);
        PoolLook.Potted(0);
        PoolLook.Pocket(7);
        PoolLook.OtherCue(default, false);
        PoolLook.FriendsLine(default, default, false);
        PoolBoard.Show(default, default, "", "", "", "");
        PoolBoard.Clock(-1);
    }
}
