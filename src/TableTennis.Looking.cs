using System;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

// What somebody sees who has no bat while a friend plays: the friend, whoever is at the other end, the ball and the score. And
// the other way round: what my game says for friends who look on. TennisCrowd is what goes out, TennisOnlooker what comes in.
internal static partial class TableTennis
{
    /// <summary>An older HundoBuddy doesn't say what happens at its table, so there is nothing to look on at.</summary>
    internal static readonly ModVersion FirstWithCrowd = new(1, 0, 0);

    // Metres from the table. Further away nothing is asked for, and then the friend's PC sends nothing either.
    private static float _looksFrom = 9f, _looksUntil = 11f;
    private const double AsksAfter = 2.5; // Seconds without a word while his game still runs. He says something every two.

    // Counts of their own: when one of them fails, nobody sees the other's ball any more, and playing still works.
    private static readonly HookGuard Looking = new("looking on at the table tennis"), Showing = new("showing your table tennis to a friend");
    private static readonly Predicate<ushort> IsNewEnough = player => PeerCheck.Knows(player, FirstWithCrowd);
    private static readonly TennisCrowd Crowd = new(new CrowdLink());

    private static TennisOnlooker _onlooker = new();
    private static bool _isLooking;
    private static ushort _looksAt;
    private static RemoteVrHands _him, _other; // Whose arms have a bat in this picture.
    private static double _seenCallAt = double.NegativeInfinity;
    private static string _seenLine;
    private static int _seenKmh = -1, _seenTurns, _seenFed = -1, _seenLanded;

    private static void RegisterLooking()
    {
        TennisWire.OnlookerOf = player => _isLooking && player == _looksAt ? _onlooker : null;
        TennisHub.Shown = Show;
        HallGames.SeenTennis = TryLookAt;
    }

    // ---------- Friends look on at my game ----------

    /// <summary>Right after each picture of my game. Nothing is sent while nobody looks on.</summary>
    private static void Show(in FrameInput input, in Picture picture)
    {
        if (!Showing.On)
        {
            return;
        }
        try
        {
            if (!_isAt || !Talk.HasOnlooker(input.Now) || !TennisWire.IsThere)
            {
                Crowd.Rest();
                return;
            }
            var about = new SeenGame
            {
                HasOther = Talk.HasMatch && Game.Kind is GameKind.WarmUp or GameKind.Points, Other = Talk.Opponent,
                Room = (byte)HallRoom.Chosen, IsRoomShown = _isHallShown,
            };
            Crowd.Frame(Game, in input, in picture, about, Talk.TakeNewOnlooker());
        }
        catch (Exception e)
        {
            Showing.Failed(e);
        }
    }

    // ---------- I look on at theirs ----------

    /// <summary>A friend plays table tennis in this ship, and his HundoBuddy can show it.</summary>
    private static bool TryLookAt(out SeenHall seen)
    {
        seen = default;
        if (_isAt || !IsOn || !Looking.On || !TennisWire.IsThere || !TennisPlace.TableRoot || !Talk.TryPlayer(_looksAt, IsNewEnough, out ushort player))
        {
            return false;
        }
        seen.Player = player;
        seen.Table = TennisPlace.TableRoot;
        seen.Half = HallRoom.ForTennis;
        seen.CanStepIn = CanPlayHere && Talk.FreeEnd != Side.None;
        // Until his first word about it: my own choice would come and go again at once.
        seen.Room = !_isLooking || !_onlooker.IsThere ? Surroundings.DarkHall : RoomOf(_onlooker.Game);
        return true;
    }

    private static Surroundings RoomOf(in SeenGame game) => game.IsRoomShown ? (Surroundings)Math.Min(game.Room, (byte)Surroundings.GamesRoom)
        : Surroundings.Cyclops;

    /// <summary>Every frame, after the table was set up for a friend: I see his game, and the board says what I can do.</summary>
    private static void LookOn(double now)
    {
        if (!_isTableShown || _isAt)
        {
            LookAway();
            return;
        }
        bool isNear = HallWatcher.Kind == HallKind.Tennis || IsNearTable();
        if (!isNear || !TryLookAt(out SeenHall his))
        {
            LookAway();
            TennisBoard.Tell(JoinHint);
            return;
        }
        ushort player = his.Player;
        try
        {
            if (!_isLooking || player != _looksAt)
            {
                LookAway();
                _isLooking = true;
                _looksAt = player;
                _onlooker = new TennisOnlooker();
                _seenKmh = _seenFed = -1;
                TennisSound.Build();
                TennisSound.Me = Side.None;
            }
            Talk.SayLooksOn(player, _onlooker.IsLacking || now - _onlooker.HeardAt > AsksAfter, now);
            double shown = now + TennisHub.Lead;
            if (!_onlooker.Frame(shown, out SeenPicture seen))
            {
                TennisBoard.Tell(JoinHint);
                return;
            }
            TennisPlace.TurnEnds(_onlooker.Referee.AreEndsChanged);
            PoseSeen(in seen);
            TennisLook.DrawSeen(in seen, _onlooker, _him, _other, shown);
            HearSeen(now, shown);
            ShowSeenScore(in seen, now);
        }
        catch (Exception e)
        {
            Looking.Failed(e);
            LookAway();
        }
    }

    /// <summary>What to do with the table for whoever has no bat.</summary>
    private static string JoinHint => !CanPlayHere ? NeedsHeadset : Talk.FreeEnd == Side.None ? "The table is taken" : "Take the other bat";

    private static bool IsNearTable()
    {
        Camera eyes = MainCamera.camera;
        float most = _isLooking ? _looksUntil : _looksFrom;
        return eyes && TennisPlace.TableRoot && (eyes.transform.position - TennisPlace.TableRoot.position).sqrMagnitude < most * most;
    }

    /// <summary>Before the avatars are posed: the arms of both players go to where their bats are drawn.</summary>
    private static void PoseSeen(in SeenPicture seen)
    {
        SeenGame game = _onlooker.Game;
        RemoteVrHands him = BodyOf(_looksAt), other = game.HasOther ? BodyOf(game.Other) : null;
        if (!ReferenceEquals(him, _him) || !ReferenceEquals(other, _other))
        {
            LetGoOfSeen();
            _him = him;
            _other = other;
        }
        TennisLook.SeenHands his = TennisLook.HisHands(in seen), others = TennisLook.OthersHands(in seen);
        Pose(_him, seen.HasBat, in his, isOther: false);
        Pose(_other, seen.Picture.HasFriendBat, in others, isOther: true);
    }

    private static RemoteVrHands BodyOf(ushort player) => HandSync.DrawnHands.TryGetValue(player, out RemoteVrHands hands) && hands ? hands : null;

    private static void Pose(RemoteVrHands body, bool hasBat, in TennisLook.SeenHands hands, bool isOther)
    {
        if (!body)
        {
            return;
        }
        if (!hasBat)
        {
            body.LetGoOfBat();
            return;
        }
        Transform table = TennisPlace.TableRoot;
        if (!TennisLook.TrySeenWrist(isOther, out Vector3 wrist, out Quaternion way))
        {
            FriendGrip.Wrist(hands.Bat, hands.IsLeft, hands.IsPen, out wrist, out way);
        }
        body.HoldBat(table, hands.IsLeft, wrist, way);
        if (hands.HasPalm)
        {
            body.HoldBall(table, !hands.IsLeft, TennisAxes.ToTable(hands.Palm));
        }
    }

    private static void LetGoOfSeen()
    {
        if (_him)
        {
            _him.LetGoOfBat();
        }
        if (_other)
        {
            _other.LetGoOfBat();
        }
        _him = _other = null;
    }

    private static void HearSeen(double now, double shown)
    {
        while (_onlooker.TryNews(out News news, out Side by))
        {
            TennisSound.FriendBat = _onlooker.BatOf(by);
            TennisSound.Play(in news, shown);
            if (news.Kind == NewsKind.NetTouch)
            {
                TennisLook.NetHit((float)news.Strength);
            }
            else if (news.Kind == NewsKind.Call)
            {
                _seenCallAt = now;
            }
        }
        TennisSound.Tick();
    }

    private static void ShowSeenScore(in SeenPicture seen, double now)
    {
        SeenGame game = _onlooker.Game;
        string his = HallGames.NameOf(_looksAt), others = game.Kind == GameKind.Machine ? "Ball machine"
            : game.HasOther ? HallGames.NameOf(game.Other) : "Computer";
        bool isHisA = game.Side != Side.B;
        TennisBoard.Show(_onlooker.Referee, isHisA ? his : others, isHisA ? others : his, SeenLine(in seen, in game, now));
    }

    /// <summary>The one line on the board that isn't the score.</summary>
    private static string SeenLine(in SeenPicture seen, in SeenGame game, double now)
    {
        if (seen.Picture.IsWaiting)
        {
            return "Waiting for your friend";
        }
        SeenReferee referee = _onlooker.Referee;
        if (game.Kind == GameKind.Machine)
        {
            SeenFeed feed = _onlooker.Feed;
            if (feed.Fed != _seenFed || feed.Landed != _seenLanded)
            {
                _seenFed = feed.Fed;
                _seenLanded = feed.Landed;
                _seenLine = $"{game.Program}: {feed.Landed} of {feed.Fed}";
            }
            return _seenLine;
        }
        if (now - _seenCallAt < StrokeFor && referee.LastCall.Verdict == Verdict.Point && referee.Kmh > 0)
        {
            if (referee.Kmh != _seenKmh || referee.Turns != _seenTurns)
            {
                _seenKmh = referee.Kmh;
                _seenTurns = referee.Turns;
                _seenLine = $"{referee.Kmh} km/h, {referee.Turns} turns a second";
            }
            return _seenLine;
        }
        return TennisPages.IsRally(referee.Phase) || HallWatcher.Kind == HallKind.Tennis ? null : JoinHint;
    }

    /// <summary>There is nothing to look at any more, or I am too far away. The table itself stays while friends are at it.</summary>
    private static void LookAway()
    {
        if (!_isLooking)
        {
            return;
        }
        _isLooking = false;
        _looksAt = 0;
        Talk.StopLooking();
        Safely(LetGoOfSeen);
        Safely(TennisLook.HideSeen);
        Safely(TennisSound.Clear);
        if (!_isAt)
        {
            TennisPlace.TurnEnds(false);
        }
    }
}
