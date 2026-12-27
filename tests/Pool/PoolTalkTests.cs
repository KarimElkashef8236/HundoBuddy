using System;
using System.Collections.Generic;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>Who has a cue, and how a match begins.</summary>
internal static class PoolTalkTests
{
    private const double Picture = 1 / 30.0;

    /// <summary>One player: what he has heard, and the match that he believes to be in.</summary>
    private sealed class Player
    {
        public ushort Id;
        public PoolTalk Talk;
        public readonly List<PoolTalkNews> News = new();
        public bool IsAboard = true, IsOn = true, IsOld;
        public byte Newer; // By so many versions than this one.
        public byte Match;
        public PoolTalkNews Start;

        public int Count(PoolTalkKind kind) => News.FindAll(news => news.Kind == kind).Count;
    }

    /// <summary>A few players, and a line between them that loses, doubles and mixes.</summary>
    private sealed class Room
    {
        private readonly List<(double At, Player From, Player To, PoolTableMessage Message)> _way = new();
        private readonly Random _random;
        public readonly List<Player> Players = new();
        public double Time = 50, Loss, Doubled = 0, Slowest = 0.05;
        public int Sent;

        public Room(int seed, params ushort[] ids)
        {
            _random = new Random(seed);
            foreach (ushort id in ids)
            {
                Players.Add(new Player { Id = id, Talk = new PoolTalk(seed * 10 + id) { Me = id } });
            }
            foreach (Player player in Players)
            {
                player.Talk.SayHello(doesAsk: true);
            }
        }

        public Player this[int at] => Players[at];

        public Room Bad()
        {
            Loss = 0.2;
            Doubled = 0.1;
            Slowest = 0.2;
            return this;
        }

        public void Run(double seconds, Action each = null)
        {
            for (double end = Time + seconds; Time < end;)
            {
                Time += Picture;
                for (int i = 0; i < _way.Count; i++)
                {
                    (double at, Player from, Player to, PoolTableMessage message) = _way[i];
                    if (at > Time)
                    {
                        continue;
                    }
                    _way.RemoveAt(i--);
                    if (to.IsOn && !to.IsOld && PoolCodec.TryRead(PoolCodec.Pack(message), out PoolTableMessage heard))
                    {
                        to.Talk.Hear(from.Id, heard, to.IsAboard && from.IsAboard, Time);
                    }
                }
                foreach (Player player in Players)
                {
                    if (!player.IsOn)
                    {
                        continue;
                    }
                    player.Talk.Tick(Time);
                    while (player.Talk.TryMessage(out PoolTableMessage message))
                    {
                        Send(player, message);
                    }
                    while (player.Talk.TryNews(out PoolTalkNews news))
                    {
                        player.News.Add(news);
                        bool isGone = news.Kind == PoolTalkKind.FriendLeft;
                        player.Match = news.Kind == PoolTalkKind.Start ? news.Number : isGone ? (byte)0 : player.Match;
                        player.Start = news.Kind == PoolTalkKind.Start ? news : player.Start;
                    }
                }
                each?.Invoke();
            }
        }

        private void Send(Player from, in PoolTableMessage message)
        {
            Sent++;
            foreach (Player to in Players)
            {
                for (int i = _random.NextDouble() < Doubled ? 2 : 1; to != from && !from.IsOld && i > 0; i--)
                {
                    if (_random.NextDouble() >= Loss)
                    {
                        PoolTableMessage sent = message;
                        sent.Version = (byte)(message.Version + from.Newer - to.Newer); // To each of them his own version is the usual one.
                        _way.Add((Time + 0.03 + (Slowest - 0.03) * _random.NextDouble(), from, to, sent));
                    }
                }
            }
        }

        public void Deliver(Player from, Player to, in PoolTableMessage message) => to.Talk.Hear(from.Id, message, true, Time);
    }

    private static readonly PoolRules Eight = PoolRules.Usual(PoolGame.EightBall), Nine = PoolRules.Usual(PoolGame.NineBall);

    public static void Run()
    {
        Begins();
        SameCue();
        Places();
        SameMoment();
        Third();
        Comes();
        Switches();
        Strangers();
        OldStart();
        LateOffer();
        GoesOn();
        Anything();
    }

    /// <summary>How many of the two cues are in somebody's hand, as this PC sees it.</summary>
    private static int CuesOut(PoolTalk talk)
    {
        var friends = new List<ushort>();
        talk.FriendsAtTable(friends);
        return Math.Min(2, friends.Count + (talk.End != Side.None ? 1 : 0));
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("pool talk: " + name, ok, detail);

    /// <summary>Both at the table, each with a cue. The first one has the higher number in Nitrox.</summary>
    private static Room Two(int seed, bool isBad = false)
    {
        var room = new Room(seed, 9, 4);
        room.Run(1);
        room[0].Talk.Join(room.Time);
        room.Run(1);
        room[1].Talk.Join(room.Time);
        room.Run(1);
        return isBad ? room.Bad() : room;
    }

    private static bool IsAgreed(Room room) =>
        room[0].Match != 0 && room[0].Match == room[1].Match && room[0].Start.End == Sides.Other(room[1].Start.End)
        && room[0].Start.Rules.Equals(room[1].Start.Rules) && room[0].Talk.HasMatch && room[1].Talk.HasMatch;

    private static void Begins()
    {
        Room room = Two(1);
        bool isThere = room[0].Talk.End == Side.A && room[1].Talk.End == Side.B && room[0].Talk.Opponent == 4 && room[1].Talk.Opponent == 9
            && CuesOut(room[0].Talk) == 2 && room[1].Count(PoolTalkKind.FriendWaits) == 1 && room[0].Count(PoolTalkKind.FriendCame) == 1;
        Check("whoever takes a cue first is player A, and the other one is told", isThere);
        room[1].Talk.Help = new PoolHelp { Line = LineHelp.Path, HasTipDot = true };
        room[0].Talk.Offer(Eight, room.Time);
        room.Run(2);
        bool isAsked = room[1].Count(PoolTalkKind.FriendOffers) == 1 && room[1].Talk.DoesFriendOffer && room[0].Talk.IsMyOfferOpen
            && room[0].Match == 0;
        room[1].Talk.Answer(true, room.Time);
        room.Run(1);
        Check("one asks, the other one says yes, and it begins once for both", isAsked && IsAgreed(room) && room[0].Count(PoolTalkKind.Start) == 1
            && room[1].Count(PoolTalkKind.Start) == 1 && room[0].Start.End == Side.A && room[0].Start.Rules.Equals(Eight));
        Check("each knows what help the other one has", room[0].Talk.FriendsHelp.Line == LineHelp.Path && room[0].Talk.FriendsHelp.HasTipDot);
        room[1].Talk.Offer(Nine, room.Time);
        room.Run(1);
        room[0].Talk.Answer(false, room.Time);
        room.Run(1);
        Check("no means no, and the match goes on", IsAgreed(room) && room[1].Count(PoolTalkKind.FriendSaidNo) == 1 && !room[1].Talk.IsMyOfferOpen);
        room[1].Talk.Offer(Nine, room.Time);
        room.Run(1);
        room[1].Talk.Answer(false, room.Time);
        room.Run(1);
        Check("a question that is taken back is gone", !room[0].Talk.DoesFriendOffer && !room[1].Talk.IsMyOfferOpen);
        room[1].Talk.Offer(Nine, room.Time);
        room.Run(70);
        Check("a question without an answer ends after a minute",
            !room[0].Talk.DoesFriendOffer && !room[1].Talk.IsMyOfferOpen && room[1].Count(PoolTalkKind.FriendSaidNo) == 2 && IsAgreed(room));
        int sent = room.Sent;
        room.Run(60);
        Check("while nothing happens almost nothing is said", room.Sent - sent <= 45, $"{room.Sent - sent} messages in a minute");
    }

    private static void SameCue()
    {
        int right = 0, apart = 0;
        for (int i = 0; i < 100; i++)
        {
            var room = new Room(i, 9, 4);
            room.Run(1);
            _ = i % 2 == 0 ? room.Bad() : room;
            room[0].Talk.Join(room.Time);
            room[1].Talk.Join(room.Time);
            room.Run(12);
            right += room[1].Talk.End == Side.A && room[0].Talk.End == Side.B && room[0].Talk.HasOpponent && room[1].Talk.HasOpponent ? 1 : 0;
            apart += room[1].Talk.Place == Side.A && room[0].Talk.Place == Side.B && room[0].Count(PoolTalkKind.MoveToEnd) == 1
                && room[0].News.Find(news => news.Kind == PoolTalkKind.MoveToEnd).End == Side.B && room[1].Count(PoolTalkKind.MoveToEnd) == 0 ? 1 : 0;
        }
        Check("both take the same cue in the same moment, and the lower number has it", right == 100, $"{right} of 100");
        Check("they were put at the same end, one inside the other, so the higher number goes to the other end, once", apart == 100, $"{apart} of 100");
    }

    /// <summary>Whoever comes isn't put where somebody stands, and nobody is moved who stands alone.</summary>
    private static void Places()
    {
        foreach (bool isLowerFirst in new[] { true, false })
        {
            string wrong = "";
            foreach (Side stands in new[] { Side.A, Side.B, Side.None })
            {
                var room = new Room(40 + (int)stands, isLowerFirst ? (ushort)4 : (ushort)9, isLowerFirst ? (ushort)9 : (ushort)4);
                room.Run(1);
                room[0].Talk.Join(room.Time);
                Side first = room[0].Talk.Place;
                room[0].Talk.Place = stands; // He has walked there since.
                room.Run(5);
                room[1].Talk.Join(room.Time);
                Side second = room[1].Talk.Place;
                room.Run(5);
                bool isRight = first == Side.A && room[1].Talk.End == Side.B && second == (stands == Side.B ? Side.A : Side.B);
                isRight &= room[0].Talk.Place == stands && room[1].Talk.Place == second && room[0].Count(PoolTalkKind.MoveToEnd) + room[1].Count(PoolTalkKind.MoveToEnd) == 0;
                wrong += isRight ? "" : $"he stands at {stands}, I come to {second} ";
            }
            Check($"who comes to a friend is put where he doesn't stand, {(isLowerFirst ? "lower" : "higher")} number first", wrong.Length == 0, wrong);
        }

        var both = new Room(47, 9, 4);
        both.Run(1);
        both[0].Talk.Join(both.Time);
        both[1].Talk.Join(both.Time);
        both[0].Talk.Place = Side.None;
        both.Run(5);
        Check("who has walked away by then stays where he is", both[0].Talk.End == Side.B && both[0].Count(PoolTalkKind.MoveToEnd) == 0);

        Room left = Two(48);
        left[0].Talk.Leave();
        left.Run(1);
        left[0].Talk.Join(left.Time);
        Check("a place is free again when he has hung up his cue", left[0].Talk.End == Side.A && left[0].Talk.Place == Side.A && left[1].Talk.Place == Side.B);

        PoolTalk alone = new Room(49, 9, 4)[0].Talk;
        Check("somebody without a cue stands at an end: I am put at the other one", alone.FreePlace(isSeenAtHead: true) == Side.B
            && alone.FreePlace(isSeenAtFoot: true) == Side.A && alone.FreePlace(true, true) == Side.A && alone.FreePlace() == Side.A);
        Room told = new(50, 9, 4);
        told.Run(1);
        told[0].Talk.Join(told.Time);
        told.Run(1); // He has said that he stands at the head.
        Check("what is seen counts for more than what was said", told[1].Talk.FreePlace() == Side.B && told[1].Talk.FreePlace(isSeenAtFoot: true) == Side.A
            && told[1].Talk.FreePlace(isSeenAtHead: true) == Side.B);
        LateBody();
    }

    /// <summary>
    /// We go over from the table tennis, where he stood at the foot. He says that he is at the head now, and for a picture
    /// or two his body is still seen at the foot.
    /// </summary>
    private static void LateBody()
    {
        foreach (bool isLowerFirst in new[] { true, false })
        {
            ushort he = isLowerFirst ? (ushort)4 : (ushort)9, me = isLowerFirst ? (ushort)9 : (ushort)4;
            var room = new Room(51, he, me);
            room.Run(1);
            PoolTalk mine = room[1].Talk;
            bool isEarly = mine.HasJustCome(he, room.Time) || mine.HasJustCome(77, room.Time); // He has no cue yet, and nobody has this number.
            room[0].Talk.Join(room.Time);
            room.Run(0.1);
            mine.Place = mine.FreePlace(isSeenAtFoot: !mine.HasJustCome(he, room.Time));
            mine.Join(room.Time);
            room.Run(12);
            int moved = room[0].Count(PoolTalkKind.MoveToEnd) + room[1].Count(PoolTalkKind.MoveToEnd);
            Check($"what he has just said counts for more than a body that comes later, {(isLowerFirst ? "lower" : "higher")} number first",
                !isEarly && room[0].Talk.Place == Side.A && mine.Place == Side.B && moved == 0, $"he {room[0].Talk.Place}, I {mine.Place}, moved {moved}");
        }

        var later = new Room(52, 9, 4);
        later.Run(1);
        later[0].Talk.Join(later.Time);
        later.Run(0.5);
        bool isNew = later[1].Talk.HasJustCome(9, later.Time);
        later.Run(5); // He goes on saying that he is there.
        bool isOver = !later[1].Talk.HasJustCome(9, later.Time);
        later[0].Talk.Leave();
        later.Run(1);
        later[0].Talk.Join(later.Time);
        later.Run(0.2);
        bool isAgain = later[1].Talk.HasJustCome(9, later.Time);
        later[0].Talk.Leave();
        later.Run(0.2);
        Check("a second later his body counts again, and at once when he has hung up his cue", isNew && isOver && isAgain && !later[1].Talk.HasJustCome(9, later.Time));
    }

    private static void SameMoment()
    {
        int same = 0, other = 0;
        for (int i = 0; i < 200; i++)
        {
            Room room = Two(1000 + i, isBad: i % 2 == 0);
            bool isSame = i % 4 < 2;
            room[0].Talk.Offer(Eight, room.Time);
            PoolRules rules = isSame ? Eight : Nine;
            rules.RaceA = 7; // The same wish, though not in every detail.
            room[1].Talk.Offer(rules, room.Time);
            room.Run(10);
            if (isSame)
            {
                same += IsAgreed(room) && room[0].Start.Rules.RaceA == 7 ? 1 : 0; // Those of the lower number.
                continue;
            }
            bool isAsked = room[0].Talk.DoesFriendOffer && !room[0].Talk.IsMyOfferOpen && room[1].Talk.IsMyOfferOpen
                && !room[1].Talk.DoesFriendOffer;
            room[0].Talk.Answer(true, room.Time);
            room.Run(10);
            other += isAsked && IsAgreed(room) && room[0].Start.Rules.Game == PoolGame.NineBall ? 1 : 0;
        }
        Check("both ask for the same in the same moment: it begins", same == 100, $"{same} of 100");
        Check("both ask for something else: one of them is asked", other == 100, $"{other} of 100");
    }

    private static void Third()
    {
        var room = new Room(5, 9, 4, 6);
        room.Run(1);
        foreach (Player player in room.Players)
        {
            player.Talk.Join(room.Time);
        }
        room.Run(5);
        int ends = 0, taken = 0;
        foreach (Player player in room.Players)
        {
            ends += player.Talk.End != Side.None ? 1 : 0;
            taken += player.Count(PoolTalkKind.Taken);
        }
        Check("three take a cue in the same moment, and one is told that both are taken", ends == 2 && taken == 1 && CuesOut(room[0].Talk) == 2,
            $"{ends} have one, {taken} were told");
        Check("a fourth hand finds no cue", room.Players.Find(player => player.Talk.End == Side.None).Talk.Join(room.Time) == false);
    }

    private static void Comes()
    {
        Room room = Two(6);
        room[0].Talk.Offer(Eight, room.Time);
        room.Run(1);
        room[1].Talk.Answer(true, room.Time);
        room.Run(1);
        room[1].Talk.Leave();
        room.Run(1);
        bool isTold = room[0].Count(PoolTalkKind.FriendLeft) == 1 && !room[0].Talk.HasOpponent && !room[0].Talk.HasMatch
            && room[0].Talk.End == Side.A;
        room[1].Talk.Join(room.Time);
        room.Run(1);
        Check("he hangs up his cue, and comes back", isTold && room[0].Count(PoolTalkKind.FriendCame) == 2 && room[1].Talk.End == Side.B);

        // His goodbye gets lost.
        room = Two(7);
        room[0].Talk.Offer(Eight, room.Time);
        room.Run(1);
        room[1].Talk.Answer(true, room.Time);
        room.Run(1);
        room.Loss = 1;
        room[1].Talk.Leave();
        room.Run(0.5);
        room.Loss = 0;
        room.Run(5);
        Check("a goodbye that got lost is made good", !room[0].Talk.HasOpponent && room[0].Count(PoolTalkKind.FriendLeft) == 1);

        // His game crashes and is there again before anybody has noticed.
        room = Two(8);
        room[0].Talk.Offer(Eight, room.Time);
        room.Run(1);
        room[1].Talk.Answer(true, room.Time);
        room.Run(30);
        room[1].Talk = new PoolTalk(99) { Me = 4 };
        room[1].Match = 0;
        room[1].Talk.SayHello(doesAsk: true);
        room.Run(1);
        room[1].Talk.Join(room.Time);
        room.Run(6);
        Check("his game starts anew, and he counts as somebody who has just come",
            room[0].Count(PoolTalkKind.FriendLeft) == 1 && room[0].Count(PoolTalkKind.FriendCame) == 2 && room[1].Talk.HasOpponent
                && !room[0].Talk.HasMatch);
        room[1].Talk.Offer(Nine, room.Time);
        room.Run(1);
        room[0].Talk.Answer(true, room.Time);
        room.Run(2);
        Check("and a new match can begin with him", IsAgreed(room));

        room[1].IsAboard = false;
        room[0].Talk.SetAboard(4, false, room.Time);
        room.Run(1);
        Check("whoever leaves the ship isn't at my table", !room[0].Talk.HasOpponent && room[0].Count(PoolTalkKind.FriendLeft) == 2);
        room = Two(9);
        room[0].Talk.Keep(new List<ushort>());
        room.Run(0.01);
        Check("nor is whoever leaves the session", room[0].Count(PoolTalkKind.FriendLeft) == 1);
        room[0].Talk.Clear();
        Check("nothing is left after the session", !room[0].Talk.TryMessage(out _) && !room[0].Talk.TryNews(out _)
            && room[0].Talk.End == Side.None);
    }

    private static void Switches()
    {
        int right = 0, both = 0;
        for (int i = 0; i < 100; i++)
        {
            Room room = Two(2000 + i, isBad: true);
            // While they play tennis nobody has a cue, and still one of them can ask for pool.
            bool isTennis = i % 2 == 0;
            if (isTennis)
            {
                room[0].Talk.Leave();
                room[1].Talk.Leave();
                room.Run(8);
            }
            HallKind to = isTennis ? HallKind.Pool : HallKind.Tennis;
            room[0].News.Clear();
            room[1].News.Clear();
            room[0].Talk.AskSwitch(to, room.Time);
            if (i % 4 >= 2)
            {
                room[1].Talk.AskSwitch(to, room.Time);
                room.Run(8);
                both += room[0].Count(PoolTalkKind.SwitchAgreed) == 1 && room[1].Count(PoolTalkKind.SwitchAgreed) == 1 ? 1 : 0;
                continue;
            }
            room.Run(5);
            bool isAsked = room[1].Count(PoolTalkKind.FriendWantsSwitch) == 1 && room[1].News.Find(news => news.To == to).To == to;
            room[1].Talk.Answer(true, room.Time);
            // He goes to the other game at once. The one who asked may not have heard the answer yet.
            room[1].Talk.Leave();
            room.Run(6);
            right += isAsked && room[0].Count(PoolTalkKind.SwitchAgreed) == 1 && room[1].Count(PoolTalkKind.SwitchAgreed) == 1 ? 1 : 0;
        }
        Check("one wants to play the other game, and both hear the yes", right == 50, $"{right} of 50");
        Check("both want to play the other game in the same moment", both == 50, $"{both} of 50");

        Room late = Two(18);
        late[0].Talk.AskSwitch(HallKind.Tennis, late.Time);
        bool isOpen = late[0].Talk.IsMySwitchOpen;
        late.Run(1);
        bool isHeard = late[1].Talk.DoesFriendOffer;
        late[0].Talk.Answer(false, late.Time); // A window has come up on his PC.
        bool isClosed = !late[0].Talk.IsMySwitchOpen;
        late.Run(1);
        isClosed &= !late[1].Talk.DoesFriendOffer;
        late[0].Talk.AskSwitch(HallKind.Tennis, late.Time);
        late.Run(1);
        late[0].Talk.Answer(false, late.Time);
        late[1].Talk.Answer(true, late.Time); // Both on their way at once.
        late.Run(5);
        Check("the wish for the other game is taken back: the question goes, and a yes that comes too late counts for nothing",
            isOpen && isHeard && isClosed && late[0].Count(PoolTalkKind.SwitchAgreed) == 0);
        late[0].Talk.Offer(Eight, late.Time);
        Check("an offer to play a match is no wish for the other game", late[0].Talk.IsMyOfferOpen && !late[0].Talk.IsMySwitchOpen);
    }

    /// <summary>A friend with 0.7.0 or without the plugin, and one with a later version.</summary>
    private static void Strangers()
    {
        var room = new Room(12, 9, 4);
        room[1].IsOld = true;
        room.Run(1);
        room[0].Talk.Join(room.Time);
        room.Run(20);
        Check("a friend with an older version is just not there",
            !room[0].Talk.KnowsPool(4) && !room[0].Talk.HasOpponent && !room[0].Talk.IsFriendAtTable && room[0].News.Count == 0
                && CuesOut(room[0].Talk) == 1);

        room = Two(13);
        room[1].IsOn = false;
        room.Run(0.5);
        room.Deliver(room[1], room[0], new PoolTableMessage { Word = PoolTableWord.Join, Version = PoolCodec.Version + 1 });
        room.Run(0.05);
        Check("one with a newer version is known to be that", room[0].Talk.IsOther(4) && !room[0].Talk.KnowsPool(4) && !room[0].Talk.HasOpponent);

        // I still have the version before, and he this one. Both do all that begins a match, and nothing of it does.
        room = new Room(16, 9, 4);
        room[1].Newer = 1;
        room.Run(1);
        room[0].Talk.Join(room.Time);
        room[1].Talk.Join(room.Time);
        room.Run(3);
        room[0].Talk.Offer(Eight, room.Time);
        room[1].Talk.Offer(Nine, room.Time);
        room.Run(3);
        room[0].Talk.Answer(true, room.Time);
        room[1].Talk.Answer(true, room.Time);
        room.Run(20);
        bool isKnown = room.Players.TrueForAll(one => one.Talk.IsOther((ushort)(13 - one.Id)) && !one.Talk.KnowsPool((ushort)(13 - one.Id)) && !one.Talk.HasOpponent);
        Check("two with different versions both know it, and no match begins", isKnown && room.Sent > 5 && room.Players.TrueForAll(one => one.News.Count == 0
            && one.Match == 0), $"{room.Sent} messages, {room[0].News.Count} and {room[1].News.Count} news");

        room = Two(14);
        room[1].Talk.SayGone();
        room.Run(1);
        Check("he switches the pool table off", !room[0].Talk.KnowsPool(4) && !room[0].Talk.HasOpponent);
    }

    /// <summary>The start of the last match comes a second time, when the next one has begun long ago.</summary>
    private static void OldStart()
    {
        Room room = Two(15);
        room[0].Talk.Offer(Eight, room.Time);
        room.Run(1);
        room[1].Talk.Answer(true, room.Time);
        room.Run(1);
        var old = new PoolTableMessage
        {
            Word = PoolTableWord.Start, Version = PoolCodec.Version, Number = room[1].Match, Rules = Eight, Side = Side.B,
        };
        room[0].Talk.Offer(Nine, room.Time);
        room.Run(1);
        room[1].Talk.Answer(true, room.Time);
        room.Run(1);
        byte now = room[0].Match;
        room.Deliver(room[1], room[0], old);
        room.Run(1);
        Check("the start of an old match that comes late starts nothing", now != old.Number && room[0].Match == now && IsAgreed(room));
    }

    /// <summary>
    /// He offered his own balls, and then we agreed on something else. When that offer comes once more now, nobody has these
    /// balls any longer, so it mustn't be asked about. Later it is a new wish.
    /// </summary>
    private static void LateOffer()
    {
        Room room = Two(17);
        var late = new PoolTableMessage
        {
            Word = PoolTableWord.Offer, Version = PoolCodec.Version, Number = 201, Rules = PoolRules.Usual(PoolGame.Practice), Kept = 0xABCD1235, Side = Side.B,
        };
        room[0].Talk.Offer(Eight, room.Time);
        room.Run(1);
        room[1].Talk.Answer(true, room.Time);
        room.Run(1);
        int asked = room[0].Count(PoolTalkKind.FriendOffers);
        room.Deliver(room[1], room[0], late);
        room.Run(0.5);
        bool isQuiet = room[0].Count(PoolTalkKind.FriendOffers) == asked && !room[0].Talk.DoesFriendOffer && IsAgreed(room);
        room.Run(4);
        room.Deliver(room[1], room[0], late);
        room.Run(0.5);
        Check("an offer of balls that nobody has any more is not heard right after a start", isQuiet && room[0].Count(PoolTalkKind.FriendOffers) == asked + 1,
            $"{isQuiet}, asked {room[0].Count(PoolTalkKind.FriendOffers) - asked} times");
    }

    private static void GoesOn()
    {
        Room room = Two(16);
        room[0].Talk.Kept = 0xABCD1235;
        room[1].Talk.Kept = 0xABCD1235;
        room[0].Talk.SayHello(false);
        room[1].Talk.SayHello(false);
        room.Run(1);
        bool isKnown = room[0].Talk.FriendsKept == 0xABCD1235 && room[1].Talk.FriendsKept == 0xABCD1235;
        // At the wall he is A now, but in the match that they go on with he was B.
        room[0].Talk.Offer(Nine, Side.None, room[0].Talk.Kept, Side.B, room.Time);
        room.Run(1);
        bool isAsked = room[1].News[room[1].News.Count - 1].Kept == 0xABCD1235;
        room[1].Talk.Answer(true, room.Time);
        room.Run(1);
        Check("an old match goes on, and each has the side that he had in it",
            isKnown && isAsked && IsAgreed(room) && room[0].Start.End == Side.B && room[0].Start.Kept == 0xABCD1235
                && room[1].Start.Kept == 0xABCD1235);
        room[1].Talk.Offer(Eight, Side.B, 0, Side.None, room.Time);
        room.Run(1);
        room[0].Talk.Answer(true, room.Time);
        room.Run(1);
        Check("whoever lost the last one breaks, when that was asked for", IsAgreed(room) && room[0].Start.First == Side.B
            && room[0].Start.End == Side.A);
    }

    /// <summary>Two or three of them press anything at any time over a bad line. When they are done, everybody believes the same.</summary>
    private static void Anything()
    {
        int right = 0, matches = 0;
        string bad = "";
        for (int seed = 0; seed < 300; seed++)
        {
            Room room = seed % 3 == 0 ? new Room(seed, 9, 4, 6) : new Room(seed, 9, 4);
            var chance = new Random(seed);
            room.Bad();
            room.Run(60, () =>
            {
                foreach (Player player in room.Players)
                {
                    if (chance.NextDouble() > 0.03)
                    {
                        continue;
                    }
                    switch (chance.Next(8))
                    {
                        case 0: case 1: case 2: player.Talk.Join(room.Time); break;
                        case 3: if (chance.Next(3) == 0) { player.Talk.Leave(); } break;
                        case 4: player.Talk.Offer(chance.Next(2) == 0 ? Eight : Nine, room.Time); break;
                        case 5: player.Talk.Answer(chance.Next(4) > 0, room.Time); break;
                        case 6: player.Talk.Answer(true, room.Time); break;
                        default: player.Talk.AskSwitch(HallKind.Tennis, room.Time); break;
                    }
                }
            });
            room.Run(130);
            bool isRight = true;
            Player a = room.Players.Find(player => player.Talk.End == Side.A), b = room.Players.Find(player => player.Talk.End == Side.B);
            int cues = room.Players.FindAll(player => player.Talk.End != Side.None).Count;
            foreach (Player player in room.Players)
            {
                isRight &= CuesOut(player.Talk) == cues && !player.Talk.IsMyOfferOpen && !player.Talk.DoesFriendOffer;
                matches += player.Count(PoolTalkKind.Start);
            }
            if (a != null && b != null)
            {
                isRight &= a.Talk.Opponent == b.Id && b.Talk.Opponent == a.Id && a.Talk.HasMatch == b.Talk.HasMatch
                    && (!a.Talk.HasMatch || (a.Match == b.Match && a.Start.Rules.Equals(b.Start.Rules) && a.Start.End == Sides.Other(b.Start.End)));
            }
            else
            {
                isRight &= cues <= 1 && (a ?? b)?.Talk.HasOpponent != true;
            }
            right += isRight ? 1 : 0;
            foreach (Player player in room.Players)
            {
                PoolTalk talk = player.Talk;
                bad += isRight ? "" : $", {seed}: {player.Id} at {talk.End} sees {CuesOut(talk)}, plays {talk.Opponent} match {talk.HasMatch}"
                    + $" {player.Match}, asks {talk.IsMyOfferOpen} {talk.DoesFriendOffer}";
            }
        }
        Check("anything at any time over a bad line, and everybody believes the same afterwards", right == 300,
            $"{right} of 300, {matches} starts{bad}");
    }
}
