using System.Collections.Generic;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

// Who else is there, and what they want.
internal sealed partial class PoolTable
{
    private const double LookEvery = 0.25, HeardAfter = 12, SpotEvery = 5; // Seconds.
    private const float NearWall = 4f; // Metres.
    private const string TakenBack = "A window is open. Ask your friend again later.";
    private static readonly ModVersion FirstWithPool = new(0, 9, 0);

    private static readonly List<ushort> Players = new(), Ids = new();
    private static readonly Dictionary<ushort, double> SeenSince = new();
    private static readonly Dictionary<ushort, string> Names = new();
    private static readonly Queue<PoolTalkNews> Outside = new(); // News that wait for Tick.
    private static bool _isSomebodyNew, _isAnnounced, _isOldSaid, _isSwitchAsked, _isFetched;
    private static double _nextLook, _nextSpot;
    private static readonly PlayCall Calls = new();
    private static readonly System.Predicate<ushort> IsAtTable = player => Talk.EndOf(player) != Side.None;
    private static SubRoot _announcedShip;
    private static ushort _cueOf;

    private static void ForgetFriends()
    {
        Players.Clear();
        SeenSince.Clear();
        Names.Clear();
        Outside.Clear();
        Calls.Clear();
        _isSomebodyNew = _isAnnounced = _isOldSaid = _isSwitchAsked = _isFetched = false;
        _announcedShip = null;
    }

    /// <summary>A friend said something about the table. Heard at once: the first strike may be right behind it.</summary>
    private static void HeardTable(ushort sender, PoolTableMessage message)
    {
        if (!IsOn)
        {
            if (message.DoesAsk)
            {
                SayGone(); // There may be no Tick any more that would do it.
            }
            return;
        }
        double now = TennisHub.Now;
        Talk.Hear(sender, message, IsAboard(sender), now);
        while (Evening.TryStep(now, out PoolTalkNews news))
        {
            Outside.Enqueue(news); // Coming, going and other tables wait for the next frame.
        }
        SendAll();
    }

    private static FriendCue CueOf(ushort player)
    {
        if (!Talk.HasOpponent || Talk.Opponent != player)
        {
            return Evening.Onlooker.CueOf(player);
        }
        if (_cueOf != player)
        {
            _cueOf = player;
            FriendsCue.Clear(); // Another PC has another clock.
        }
        return FriendsCue;
    }

    private static bool IsAboard(ushort player)
    {
        SubRoot ship = TennisPlace.Ship;
        return ship && NitroxBridge.SubRootOf(NitroxBridge.FindRemote(player)) == ship;
    }

    /// <summary>As the ship's log writes it. Never put into HundoBuddy's own log.</summary>
    private static string NameOf(ushort player)
    {
        if (Names.TryGetValue(player, out string name))
        {
            return name;
        }
        object remote = NitroxBridge.FindRemote(player);
        name = WallBook.PlayerName(NitroxBridge.NameOf(remote, player));
        if (remote != null)
        {
            Names[player] = name; // Only a real one: a match is kept under it.
        }
        return name;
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
            Evening.MyName = WallBook.PlayerName(NitroxBridge.MyName() ?? "You");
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
        Announce(isOn);
        if (isOn && !_isFetched && TennisPlace.IsNear(NearWall))
        {
            _isFetched = true; // The first break shall be seen and heard, and both take a second or two.
            PoolSpeaker.Want();
            PoolArt.Want(TablePlan.Of(Evening.RulesFor(Evening.LastGame).Table).Kind);
        }
        if (isOn && !TableTennis.IsOn && !_isAt && TennisPlace.Ship && now >= _nextSpot)
        {
            _nextSpot = now + SpotEvery;
            TennisPlace.Spot = TennisPlace.FreeSpot(); // Otherwise the tennis agrees with the friend's about the wall.
        }
    }

    private static void ForgetGone()
    {
        foreach (ushort player in new List<ushort>(SeenSince.Keys))
        {
            if (!Players.Contains(player))
            {
                SeenSince.Remove(player);
                Names.Remove(player); // His number may belong to somebody else later.
            }
        }
    }

    /// <summary>Tells the others that I have a pool table. When somebody has come, they shall say the same.</summary>
    private static void Announce(bool isOn)
    {
        if (!isOn)
        {
            if (_isAnnounced)
            {
                Talk.SayGone();
            }
            _isAnnounced = false;
            _isSomebodyNew = true; // While it is off we listen to nobody, so ask again who is there.
            return;
        }
        SubRoot ship = TennisPlace.Ship;
        if (ship != _announcedShip)
        {
            _announcedShip = ship;
            _isAnnounced = false;
        }
        if (Players.Count > 0 && (!_isAnnounced || _isSomebodyNew))
        {
            Settle();
            Talk.SayHello(doesAsk: _isSomebodyNew);
            _isAnnounced = true;
            _isSomebodyNew = false;
        }
    }

    private static void SendAll()
    {
        while (Talk.TryMessage(out PoolTableMessage message))
        {
            PoolWire.SendTable(message); // To nobody when nobody is there.
        }
    }

    // ---------- What the talk has decided ----------

    private static void CarryOut(double now)
    {
        TakeBackSwitch(now);
        while (Evening.TryStep(now, out PoolTalkNews news))
        {
            Outside.Enqueue(news);
        }
        while (Outside.Count > 0)
        {
            Hear(Outside.Dequeue(), now);
        }
        _isSwitchAsked &= Talk.DoesFriendOffer;
    }

    /// <summary>
    /// I have asked for the other game, and now a window of the game is open, or I have gone. With his yes I would lose my
    /// place here and get none there, so there may be no yes to it any more.
    /// </summary>
    private static void TakeBackSwitch(double now)
    {
        HallKind mine = HallGames.Mine;
        if (!Talk.IsMySwitchOpen || (mine != HallKind.None && !HallGames.AskWindow()))
        {
            return;
        }
        Talk.Answer(false, now);
        if (mine == HallKind.Tennis)
        {
            HallGames.SayAtTennis?.Invoke(TakenBack);
        }
        else if (mine == HallKind.Pool)
        {
            PoolBoard.Tell(TakenBack);
        }
    }

    private static void Hear(in PoolTalkNews news, double now)
    {
        switch (news.Kind)
        {
            case PoolTalkKind.FriendWaits:
                Invite(news.Who, now);
                break;
            case PoolTalkKind.Taken when _isAt:
                Leave("The table is taken.");
                break;
            case PoolTalkKind.MoveToEnd when _isAt && !Cue.IsPlanted: // Nobody is thrown to the other end while he aims.
                _plan.StandAt(news.End);
                HallStand.MoveTo(_plan.Spot, _plan.Yaw, byHead: false);
                FetchPanel();
                break;
            case PoolTalkKind.FriendWantsSwitch when HallGames.Mine == HallKind.Tennis:
                _isSwitchAsked = true; // The panel of the tennis asks.
                break;
            case PoolTalkKind.FriendWantsSwitch:
                Talk.Answer(false, now); // He believes that I play. I have just gone.
                break;
            case PoolTalkKind.FriendSaidNo when HallGames.Mine == HallKind.Tennis:
                HallGames.SayAtTennis?.Invoke(NameOf(news.Who) + ": not yet");
                break;
            case PoolTalkKind.SwitchAgreed:
                SendAll(); // My yes goes out before I do.
                HallGames.Switch(news.To);
                break;
        }
    }

    /// <summary>The panel comes to where I stand now, as when I arrived. It would stay behind at the other end of the table.</summary>
    private static void FetchPanel()
    {
        _titleShown = null;
        _nextPanel = 0;
    }

    /// <summary>The button "Pool" or "Table tennis" on a panel, while a friend may be at the table.</summary>
    /// <returns>False: nobody has to be asked.</returns>
    private static bool AskFriend(HallKind to)
    {
        Ids.Clear();
        (HallGames.Mine == HallKind.Pool ? Talk.FriendsAtTable : HallGames.FriendsAtTennis)?.Invoke(Ids);
        if (Ids.Count == 0)
        {
            return false;
        }
        if (!Ids.Exists(Talk.KnowsPool))
        {
            string why = WhyNoPool(Ids[0]);
            HallGames.SayAtTennis?.Invoke(why);
            GameMessages.Show(why + ".");
            return true;
        }
        Talk.AskSwitch(to, TennisHub.Now);
        SendAll();
        return true;
    }

    /// <summary>Only a hand in the headset can take a cue. On a monitor the wall doesn't react, so somebody has to say why.</summary>
    private static bool CanPlayHere => Hooks.SubmersedVr && XRSettings.enabled;

    /// <summary>One line each time that a friend begins to play, and never one while I play myself.</summary>
    private static void Invite(ushort player, double now)
    {
        if (TennisPlace.Ship && Calls.Begins(player, now) && HallGames.Mine == HallKind.None)
        {
            GameMessages.Show($"{NameOf(player)} plays pool. {HallRules.Invitation(canWatch: true, CanPlayHere, "cue")}", "A friend is at the pool table.");
        }
    }

    /// <summary>Somebody aboard has a HundoBuddy that knows no pool: said once, or I would wait for him.</summary>
    private static void TellOfOldFriend()
    {
        if (_isOldSaid)
        {
            return;
        }
        double now = TennisHub.Now;
        foreach (ushort player in Players)
        {
            bool hadTime = SeenSince.TryGetValue(player, out double since) && now - since > HeardAfter;
            if (!hadTime || !IsAboard(player) || Talk.KnowsPool(player) || !PeerCheck.Knows(player, default))
            {
                continue;
            }
            _isOldSaid = true;
            GameMessages.Show(WhyNoPool(player) + ".");
            return;
        }
    }

    private static string WhyNoPool(ushort player) => Talk.IsOther(player) || !PeerCheck.Knows(player, FirstWithPool)
        ? "Your friend needs the newest HundoBuddy for pool" : "Your friend has the pool table switched off";

    // ---------- What is seen of him ----------

    /// <summary>Before the avatars are posed: his hands go to his cue, and he isn't in the way when I aim.</summary>
    private static void PoseFriend(double shown)
    {
        if (!Talk.HasOpponent || !FriendsCue.TryCue(shown, out CueMessage cue))
        {
            PoolFriend.LetGo();
            return;
        }
        bool hasHands = FriendsCue.TryHands(shown, out HandsMessage hands);
        PoolFriend.Pose(Talk.Opponent, _root, _plan.Table, cue, hands, hasHands, isCueDrawn: Evening.Robot == null);
        PoolFriend.ClearLine(Talk.Opponent, Cue.IsPlanted && Cue.Scene.MayStrike, Cue.View.Grip, Cue.Aim.IsThere ? Cue.Aim.To : Cue.View.Tip);
    }
}
