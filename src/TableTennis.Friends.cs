using System.Collections.Generic;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

// Who else is at the table, what they want, and what the sign beside it says.
internal static partial class TableTennis
{
    private const double SignEvery = 1, HeardAfter = 12, SpotEvery = 5; // Seconds.

    private static readonly List<ushort> Players = new();
    private static readonly Dictionary<ushort, double> SeenSince = new();
    private static readonly PlayCall Calls = new();
    private static readonly System.Predicate<ushort> IsAtTable = player => Talk.EndOf(player) != Side.None;
    private static bool _isSomebodyNew, _isAnnounced;
    private static double _nextLook, _nextSign, _nextSpot;
    private static SubRoot _announcedShip;
    private static string _sign;

    /// <summary>The match with this player, for whoever brings his messages.</summary>
    private static TennisMatch MatchWith(ushort player) =>
        _isAt && Talk.HasMatch && Talk.Opponent == player && Game.Kind is GameKind.WarmUp or GameKind.Points ? Game.Match : null;

    /// <summary>A friend said something about the table. Carried out at once: the first stroke may be right behind it.</summary>
    private static void HeardTable(ushort sender, TableMessage message)
    {
        if (!_table.Value || _isBroken)
        {
            Talk.HearWhileOff(message);
            SendAll(); // There may be no Tick any more that would do it.
            return;
        }
        double now = TennisHub.Now;
        Talk.Hear(sender, message, IsAboard(sender), now);
        CarryOut(now);
    }

    private static bool IsAboard(ushort player)
    {
        SubRoot ship = TennisPlace.Ship;
        return ship && NitroxBridge.SubRootOf(NitroxBridge.FindRemote(player)) == ship;
    }

    /// <summary>A few times a second: who is in the session and in this ship, and who hasn't heard of my table yet.</summary>
    private static void LookAround(double now, bool isOn)
    {
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        Players.Clear();
        if (NitroxBridge.InSession(out ushort me))
        {
            NitroxBridge.RemotePlayerIds(Players);
        }
        Talk.Me = me;
        Talk.Keep(Players);
        foreach (ushort player in Players)
        {
            Talk.SetAboard(player, IsAboard(player), now);
            if (!SeenSince.ContainsKey(player))
            {
                SeenSince[player] = now;
                _isSomebodyNew = true;
            }
            if (isOn && IsAtTable(player))
            {
                Invite(player, now); // Also when he plays already and it is I who has come.
            }
        }
        Calls.Keep(IsAtTable);
        if (SeenSince.Count > Players.Count)
        {
            ForgetGone();
        }
        Announce(now, isOn);
        if (now >= _nextSign)
        {
            _nextSign = now + SignEvery;
            string sign = isOn ? SignFor(now) : null;
            if (sign != _sign)
            {
                _sign = sign;
                TennisPlace.Say(sign);
            }
        }
    }

    private static void ForgetGone()
    {
        foreach (ushort player in new List<ushort>(SeenSince.Keys))
        {
            if (!Players.Contains(player))
            {
                SeenSince.Remove(player);
            }
        }
    }

    /// <summary>Tells the others that I have a table, and where. When somebody has come, they shall say the same.</summary>
    private static void Announce(double now, bool isOn)
    {
        SubRoot ship = TennisPlace.Ship;
        if (!isOn)
        {
            if (_isAnnounced)
            {
                Talk.SayGone();
            }
            _isAnnounced = false;
            _isSomebodyNew = true; // While it is off we listen to nobody, so ask again who stands where.
            return;
        }
        if (ship != _announcedShip)
        {
            _announcedShip = ship;
            _isAnnounced = false;
            _nextSpot = 0;
        }
        if (ship && !_isTableShown && now >= _nextSpot) // Never in the middle of a match.
        {
            _nextSpot = now + SpotEvery;
            byte free = TennisPlace.FreeSpot();
            if (free != Talk.MySpot)
            {
                Talk.MySpot = free;
                _isAnnounced = false;
            }
        }
        if (Players.Count > 0 && (!_isAnnounced || _isSomebodyNew))
        {
            Talk.Help = _help.Value;
            Talk.SayHello(doesAsk: _isSomebodyNew);
            _isAnnounced = true;
            _isSomebodyNew = false;
        }
        if (!_isTableShown)
        {
            TennisPlace.Spot = Talk.Spot;
        }
    }

    private static void SendAll()
    {
        while (Talk.TryMessage(out TableMessage message))
        {
            TennisWire.SendTable(message); // To nobody when nobody is there.
        }
    }

    /// <summary>What the sign says under "Table tennis": how you two stand, or why he can't play.</summary>
    private static string SignFor(double now)
    {
        foreach (ushort player in Players)
        {
            if (!IsAboard(player))
            {
                continue;
            }
            if (Talk.IsOther(player))
            {
                return "Your friend has another version of HundoBuddy";
            }
            if (!Talk.HasTable(player))
            {
                bool hadTime = SeenSince.TryGetValue(player, out double since) && now - since > HeardAfter;
                return hadTime ? WithoutTable(player) : "";
            }
            string me = MyName, friend = NameOf(player);
            Book.Standing(me, friend, out int won, out int lost);
            return won + lost > 0 ? $"{me} {won} : {lost} {friend}" : HowToPlay;
        }
        return HowToPlay;
    }

    /// <summary>
    /// Why somebody aboard doesn't say that he has a table. An older HundoBuddy knows of none, and without HundoBuddy
    /// there is nothing that he could do, so the sign only says what you can do yourself.
    /// </summary>
    private static string WithoutTable(ushort player) => PeerCheck.Knows(player, FirstWithTable) ? "Your friend has the table switched off"
        : PeerCheck.Knows(player, default) ? "Your friend needs the newest HundoBuddy to play" : HowToPlay;

    private static readonly ModVersion FirstWithTable = new(0, 7, 0);

    private const string NeedsHeadset = "You need a headset to play";

    /// <summary>Only a hand in the headset can take a bat. On a monitor nothing here reacts, so the table has to say why.</summary>
    private static bool CanPlayHere => Hooks.SubmersedVr && XRSettings.enabled;

    private static string HowToPlay => CanPlayHere ? "Take a bat to play" : NeedsHeadset;

    /// <summary>As the ship's log writes them. Never put into HundoBuddy's own log.</summary>
    private static string MyName => WallBook.PlayerName(NitroxBridge.MyName() ?? "You");

    private static string NameOf(ushort player) => WallBook.PlayerName(NitroxBridge.NameOf(NitroxBridge.FindRemote(player), player));

    private static string FriendsName => Talk.HasOpponent ? NameOf(Talk.Opponent) : "Your friend";

    // ---------- What the talk has decided ----------

    private static void CarryOut(double now)
    {
        Talk.Tick(now, Game.IsBallDead);
        while (Talk.TryNews(out TalkNews news))
        {
            switch (news.Kind)
            {
                case TalkKind.FriendWaits:
                    Invite(news.Who, now);
                    break;
                case TalkKind.FriendCame when _isAt:
                    Say($"{FriendsName} is at the table"); // The computer still plays its rally to the end.
                    break;
                case TalkKind.Start when _isAt:
                    Begin(news);
                    break;
                case TalkKind.MoveToEnd when _isAt:
                    PutMatchAway();
                    ArriveAt(news.End);
                    KnockUp();
                    break;
                case TalkKind.Taken when _isAt:
                    Leave("The table is taken.");
                    break;
                case TalkKind.FriendLeft when _isAt:
                    FriendLeft();
                    break;
                case TalkKind.FriendSaidNo when _isAt:
                    Say($"{FriendsName}: not yet");
                    break;
                case TalkKind.FriendOffers when _isAt:
                    _offer = news;
                    _titleShown = null; // The page may be up already, with what they wanted a moment ago.
                    Buttons.Open(PageKind.None);
                    break;
            }
        }
    }

    /// <summary>One line each time that a friend begins to play, and never one while I play myself.</summary>
    private static void Invite(ushort player, double now)
    {
        if (TennisPlace.Ship && Calls.Begins(player, now) && HallGames.Mine == HallKind.None)
        {
            GameMessages.Show($"{NameOf(player)} plays table tennis. {HallRules.Invitation(IsNewEnough(player), CanPlayHere, "bat")}",
                "A friend is at the table tennis table.");
        }
    }

    /// <summary>The bat hangs at the table again. What isn't finished is kept, and the computer takes over.</summary>
    private static void FriendLeft()
    {
        PutMatchAway();
        bool isKept = Game.Kind == GameKind.Points && Keeper.IsKept(Game.Match, _nameA, _nameB);
        Say(isKept ? "Your friend has left. The match is kept." : "Your friend has left.");
        KnockUp();
    }

    // ---------- The friend's arm ----------

    /// <summary>
    /// Before the avatars are posed: his hand goes to where his bat is drawn, and the other one under the ball.
    /// </summary>
    private static void PoseFriend()
    {
        Transform table = TennisPlace.TableRoot;
        if (!Talk.HasMatch || !table || !HandSync.DrawnHands.TryGetValue(Talk.Opponent, out RemoteVrHands hands) || !hands)
        {
            TennisLook.MeetFriend(null);
            return;
        }
        TennisLook.MeetFriend(hands);
        Picture picture = Game.Picture;
        if (!picture.HasFriendBat)
        {
            hands.LetGoOfBat();
            return;
        }
        if (!TennisLook.TryGloveWrist(out Vector3 wrist, out Quaternion way))
        {
            FriendGrip.Wrist(picture.FriendBat, picture.IsFriendLeft, picture.IsFriendPen, out wrist, out way);
        }
        hands.HoldBat(table, picture.IsFriendLeft, wrist, way);
        if (picture.HasFriendPalm)
        {
            hands.HoldBall(table, !picture.IsFriendLeft, TennisAxes.ToTable(picture.FriendPalm));
        }
    }
}
