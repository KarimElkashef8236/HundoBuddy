using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>
/// Two or three games that talk to each other over a slow line, while their players do anything at any moment. However they
/// fall over each other, in the end all of them must agree on who stands where and what is played.
/// </summary>
internal static partial class TalkTests
{
    private const double Tick = 0.05;

    public static void Run()
    {
        CheckOneByOne();
        CheckBothAtOnce();
        CheckOffers();
        CheckWishes();
        CheckLost();
        CheckHelp();
        CheckLot();
        CheckThird();
        CheckGone();
        CheckAnything(TableTennisTests.IsLong ? 20000 : 600);
    }

    private static readonly MatchRules Points = new() { Mode = PlayMode.Match, BestOf = 5, Serve = ServeRules.Easy, ChangeEnds = true };

    /// <summary>How many friends this player knows to have a bat in the hand.</summary>
    private static int AtTable(Player player)
    {
        var ids = new List<ushort>();
        player.Talk.FriendsAtTable(ids);
        return ids.Count;
    }

    private static void CheckOneByOne()
    {
        var room = new Room(1, 2);
        room.Run(1);
        Player ann = room[0], ben = room[1];
        ann.Talk.Join(room.Now);
        room.Run(2);
        bool isInvited = ben.Invited == 1 && ben.Talk.IsFriendAtTable && AtTable(ben) == 1 && ben.Talk.FreeEnd == Side.B && !ann.Talk.HasOpponent;
        ben.IsBallDead = false;
        ann.IsBallDead = false;
        ben.Talk.Join(room.Now);
        room.Run(2);
        bool isWaiting = ann.Talk.HasOpponent && !ann.Talk.HasMatch;
        ann.IsBallDead = true;
        room.Run(1);
        Check("tennis talk: the first bat calls the friend, the second one starts the warm-up", isInvited && room.Trouble() == null
            && ann.Rules.Mode == PlayMode.Free, room.Trouble() ?? "");
        Check("tennis talk: the computer finishes its rally first", isWaiting && ann.Starts == 1 && ben.Starts == 1);

        room = new Room(2, 2);
        room.Run(1);
        room[1].Talk.Join(room.Now);
        room.Run(1);
        room[0].IsBallDead = false;
        room[0].Talk.Join(room.Now);
        room[1].IsBallDead = false; // It never dies.
        room.Run(12);
        Check("tennis talk: but nobody waits for it longer than ten seconds", room.Trouble() == null, room.Trouble() ?? "");
    }

    private static void CheckBothAtOnce()
    {
        string trouble = null;
        int moved = 0;
        for (int seed = 0; seed < 300 && trouble == null; seed++)
        {
            var room = new Room(seed, 2, 0.02, 0.4);
            room.Run(1);
            room[0].Talk.Join(room.Now);
            room.Run(seed % 12 * Tick);
            room[1].Talk.Join(room.Now);
            room.Run(5);
            trouble = room.Trouble();
            if (trouble == null && (!room[0].Talk.HasMatch || !room[1].Talk.HasMatch))
            {
                trouble = "one of them has left the table";
            }
            moved += room[0].Talk.End == Side.A ? 0 : 1;
        }
        Check("tennis talk: two who take the same bat at once end up at the two ends", trouble == null, trouble ?? $"the first one moved {moved} times");
    }

    private static Room Playing(int seed, out Player a, out Player b)
    {
        var room = new Room(seed, 2);
        room.Run(1);
        room[seed % 2].Talk.Join(room.Now);
        room.Run(1);
        room[1 - seed % 2].Talk.Join(room.Now);
        room.Run(3);
        a = room[0].Talk.End == Side.A ? room[0] : room[1];
        b = a == room[0] ? room[1] : room[0];
        return room;
    }

    /// <summary>What each of them plays with, and by which rules they play again.</summary>
    private static void CheckHelp()
    {
        bool isKnown = true;
        for (int seed = 0; seed < 40; seed++)
        {
            Room room = Playing(seed, out Player a, out Player b);
            Player asks = seed % 4 < 2 ? a : b, answers = asks == a ? b : a;
            asks.Talk.Help = HelpLevel.ALot; // Both have changed it since they took their bats.
            answers.Talk.Help = HelpLevel.Off;
            int starts = a.Starts;
            asks.Talk.Offer(Points, 0, Side.None, room.Now);
            room.Run(0.6);
            answers.Talk.Answer(true, room.Now);
            for (int i = 0; i < 20 && (a.Starts == starts || b.Starts == starts); i++)
            {
                room.Run(Tick);
            }
            isKnown &= asks.Talk.FriendsHelp == HelpLevel.Off && answers.Talk.FriendsHelp == HelpLevel.ALot;
        }
        Check("tennis talk: when a match begins, each knows how much help the other one has now", isKnown);

        MatchRules his = Points, mine = Points, now = Points;
        his.First = Side.B;
        mine.BestOf = now.BestOf = 3;
        MatchRules again = TennisTalk.RulesAgain(his, mine, now);
        bool isSame = again.BestOf == 5 && again.First == Side.None;
        now.ChangeEnds = false;
        again = TennisTalk.RulesAgain(his, mine, now);
        Check("tennis talk: Play again keeps the rules, also the friend's, until I change mine", isSame && again.BestOf == 3 && !again.ChangeEnds && again.First == Side.None);
    }

    /// <summary>
    /// The winner of the lot chooses, whoever asks and at whichever end, also when messages get lost. With an older version at
    /// the other end that chooses nothing, chance decides as it did, and a choice of mine counts there as well.
    /// </summary>
    private static void CheckLot()
    {
        string trouble = null;
        int won = 0, wrong = 0, notAsked = 0, asked = 0, byChance = 0, old = 0;
        for (int seed = 0; seed < 480; seed++)
        {
            Room room = Playing(seed, out Player a, out Player b);
            Player asks = seed % 4 < 2 ? a : b, answers = asks == a ? b : a;
            bool isOld = seed % 3 == 2; // The friend has 0.7.0: he doesn't know what the lot is, and neither do I think he does.
            asks.Talk.IsFriendNew = !isOld;
            answers.Talk.IsFriendNew = !isOld;
            room.Lost = seed % 5 == 0 ? 0.4 : 0.0;
            var choice = (Lot)(1 + seed / 3 % 3);
            MatchRules rules = Points;
            bool isMine = asks.Talk.HasWonLot();
            won += isMine ? 1 : 0;
            wrong += isMine == asks.Talk.HasWonLot() ? 0 : 1; // However often one asks.
            Player chooses = isMine ? asks : answers;
            Side end = chooses.Talk.End, there = isMine ? asks.Talk.Choose(choice, ref rules) : Side.None;
            asks.Talk.Offer(rules, 0, there, room.Now);
            for (int i = 0; i < 400 && !answers.Talk.DoesFriendOffer; i++)
            {
                room.Run(Tick);
            }
            notAsked += answers.Talk.IsMyLot == (!isMine && !isOld) && asks.Talk.IsFriendsLot == (!isMine && !isOld) ? 0 : 1;
            answers.Talk.Answer(true, room.Now, !isMine && !isOld ? choice : Lot.None);
            room.Run(room.Lost > 0 ? 20 : 4);
            trouble ??= room.Trouble();
            if (!isMine && isOld)
            {
                old++;
                byChance += a.Rules.First == Side.A ? 1 : 0;
                continue;
            }
            asked++;
            Side stands = choice == Lot.OtherEnd ? Sides.Other(end) : end, first = choice == Lot.Serve ? stands : Sides.Other(stands);
            wrong += chooses.Talk.End == stands && a.Rules.First == first && b.Rules.First == first && a.Rules.Mode == PlayMode.Match ? 0 : 1;
            // Play again: no lot any more, the other one serves first.
            wrong += asks.Talk.HasWonLot() ? 1 : 0;
        }
        Check("tennis talk: whoever wins the lot serves, receives or takes the other end, as they choose", trouble == null && wrong == 0 && notAsked == 0,
            trouble ?? $"{wrong} of {asked} wrong, {notAsked} not asked");
        Check("tennis talk: the lot is fair, and with an old friend chance decides in his place", won > 200 && won < 280 && byChance > old * 0.3 && byChance < old * 0.7,
            $"{won} of 480 won; {byChance} of {old}");
    }

    private static void CheckOffers()
    {
        string trouble = null;
        bool isRight = true, isRefused = true, isAgain = true, isLate = true, isKept = true;
        for (int seed = 0; seed < 60; seed++)
        {
            Room room = Playing(seed, out Player a, out Player b);
            Player asks = seed % 4 < 2 ? a : b, answers = asks == a ? b : a;
            asks.Talk.Offer(Points, 0, Side.None, room.Now);
            room.Run(1);
            isRight &= answers.Talk.DoesFriendOffer && answers.Offers == 1 && asks.Talk.IsMyOfferOpen;
            answers.Talk.Answer(false, room.Now);
            room.Run(1);
            isRefused &= asks.Refused == 1 && !asks.Talk.IsMyOfferOpen && a.Rules.Mode == PlayMode.Free;
            asks.Talk.Offer(Points, 0, Side.None, room.Now);
            room.Run(1);
            answers.Talk.Answer(true, room.Now);
            room.Run(1);
            trouble ??= room.Trouble();
            isRight &= a.Rules.Mode == PlayMode.Match && a.Rules.BestOf == 5 && a.Rules.Serve == ServeRules.Easy;

            // Both press at once, also with a rule of their own. And the other one serves first now.
            Side first = a.Rules.First;
            uint id = a.MatchId;
            a.Talk.Offer(Points, 0, Side.None, room.Now);
            room.Run(seed % 5 * Tick);
            b.Talk.Offer(Points, 0, Side.None, room.Now);
            room.Run(2);
            trouble ??= room.Trouble();
            isAgain &= a.MatchId != id && a.Rules.First == Sides.Other(first) && a.Starts == 3 && b.Starts == 3;

            // Yes in the very last moment.
            asks.Talk.Offer(Points, 0, Side.None, room.Now);
            room.Run(59.7);
            answers.Talk.Answer(true, room.Now);
            room.Run(2);
            trouble ??= room.Trouble();
            isLate &= a.Starts == 4 && b.Starts == 4;
            asks.Talk.Offer(Points, 0, Side.None, room.Now);
            room.Run(70);
            isLate &= !asks.Talk.IsMyOfferOpen && !answers.Talk.DoesFriendOffer && a.Starts == 4;

            // A match of another day, in which the one who asks stood at the other end.
            Side end = asks.Talk.End, then = Sides.Other(end);
            MatchRules kept = Points;
            kept.First = Side.B;
            asks.Talk.Offer(kept, 4711, then, room.Now);
            room.Run(1);
            answers.Talk.Answer(true, room.Now);
            a.Talk.SayHello(false); // As happens every few seconds, but here just when the two change places.
            b.Talk.SayHello(false);
            room.Run(3);
            trouble ??= room.Trouble();
            isKept &= asks.Talk.End == then && answers.Talk.End == end && a.MatchId == 4711 && b.MatchId == 4711 && a.Rules.First == Side.B;
        }
        bool isWhole = true;
        for (int seed = 0; seed < 40; seed++)
        {
            Room room = Playing(seed, out Player a, out Player b);
            b.Talk.Offer(Points, 0, Side.None, room.Now);
            room.Run(1);
            a.Talk.Answer(true, room.Now);
            room.Run(seed % 10 * Tick);
            room.Block(8);
            room.Run(25);
            isWhole &= room.Trouble() == null && a.Starts == 2 && b.Starts == 2 && b.Rules.Mode == PlayMode.Match;
        }
        Check("tennis talk: a line that hangs for eight seconds doesn't cost a match its beginning", isWhole);
        Check("tennis talk: a question for points is seen, and Yes begins it with the rules of whoever asked", isRight && trouble == null, trouble ?? "");
        Check("tennis talk: Not yet goes back to the warm-up", isRefused);
        Check("tennis talk: both press Again at once, and one match begins, with the other one serving first", isAgain);
        Check("tennis talk: a question is open for a minute, and a late Yes isn't lost", isLate);
        Check("tennis talk: a match of another day goes on with everybody at their old end", isKept);
    }

    private static readonly MatchRules Free = new() { Mode = PlayMode.Free, BestOf = 1 };

    /// <summary>"Play again" and "Warm-up" at the end of a match, and what happens when each of them wants something else.</summary>
    private static void CheckWishes()
    {
        string back = "", other = "", late = "";
        for (int seed = 0; seed < 60; seed++)
        {
            Room room = Playing(seed, out Player a, out Player b);
            Player asks = seed % 4 < 2 ? a : b, answers = asks == a ? b : a;
            void Match()
            {
                asks.Talk.Offer(Points, 0, Side.None, room.Now);
                room.Run(1);
                answers.Talk.Answer(true, room.Now);
                room.Run(1);
            }
            Match();
            bool isMatch = a.Rules.Mode == PlayMode.Match;
            uint id = a.MatchId;
            asks.Talk.Offer(Free, 0, Side.None, room.Now);
            room.Run(1);
            bool isAsked = answers.Talk.DoesFriendOffer && a.MatchId == id;
            answers.Talk.Answer(true, room.Now);
            room.Run(1);
            back += isMatch && isAsked && room.Trouble() == null && a.Rules.Mode == PlayMode.Free && a.MatchId != id ? ""
                : $" {seed}: {isMatch} {isAsked} {a.Rules.Mode} {room.Trouble()}.";

            // Both at once, but not the same. Nobody has said yes to that, so nothing begins before the one at B has.
            Match();
            id = a.MatchId;
            b.Talk.Offer(seed % 2 == 0 ? Free : Points, 0, Side.None, room.Now);
            room.Run(seed % 7 * Tick);
            a.Talk.Offer(seed % 2 == 0 ? Points : Free, 0, Side.None, room.Now);
            room.Run(1);
            bool isOpen = a.MatchId == id && b.MatchId == id && a.Talk.IsMyOfferOpen && !a.Talk.DoesFriendOffer && b.Talk.DoesFriendOffer && !b.Talk.IsMyOfferOpen;
            b.Talk.Answer(true, room.Now);
            room.Run(1);
            bool isHis = a.MatchId != id && a.Rules.Mode == (seed % 2 == 0 ? PlayMode.Match : PlayMode.Free);
            other += isOpen && isHis && room.Trouble() == null ? "" : $" {seed}: {isOpen} {isHis} {room.Trouble()}.";

            // A yes to what was taken back in the same moment is none to what was asked instead.
            Match();
            id = a.MatchId;
            a.Talk.Offer(Points, 0, Side.None, room.Now);
            room.Run(1);
            a.Talk.Answer(false, room.Now);
            a.Talk.Offer(Free, 0, Side.None, room.Now);
            b.Talk.Answer(true, room.Now);
            room.Run(1);
            late += a.MatchId == id && b.Talk.DoesFriendOffer && a.Talk.IsMyOfferOpen ? "" : $" {seed}: {a.Rules.Mode}.";
        }
        Check("tennis talk: from the end of a match back to the warm-up, when the friend agrees", back == "", back);
        Check("tennis talk: two different wishes at once begin nothing, and the one at B is asked", other == "", other);
        Check("tennis talk: a yes counts only for what it was said to", late == "", late);
    }

    private static void CheckThird()
    {
        Room room = Playing(3, out Player a, out Player b);
        var full = new Room(9, 3);
        full.Run(1);
        full[0].Talk.Join(full.Now);
        full.Run(1);
        full[1].Talk.Join(full.Now);
        full.Run(1);
        bool isTaken = !full[2].Talk.Join(full.Now) && full[2].Talk.End == Side.None && AtTable(full[2]) == 2;
        string trouble = null;
        for (int seed = 0; seed < (TableTennisTests.IsLong ? 20000 : 400) && trouble == null; seed++)
        {
            var all = new Room(seed, 3, 0.02, 0.4);
            all.Run(1);
            foreach (Player player in all.Players)
            {
                player.Talk.Join(all.Now);
                all.Run(seed % 7 * Tick);
            }
            all.Run(8);
            int standing = 0;
            foreach (Player player in all.Players)
            {
                standing += player.Talk.End != Side.None ? 1 : 0;
            }
            trouble = all.Trouble() ?? (standing != 2 ? $"{standing} at the table" : null);
        }
        Check("tennis talk: a third one can't take a bat that isn't there", isTaken);
        Check("tennis talk: three who reach for two bats at once: two play, and one is told", trouble == null, trouble ?? "");

        b.IsAboard = false; // Dies, or walks into another ship.
        room.Run(2);
        bool isAlone = !a.Talk.HasOpponent && !a.Talk.HasMatch;
        b.IsAboard = true;
        room.Run(12);
        Check("tennis talk: a friend in another ship isn't at my table, and one who comes back is", isAlone && room.Trouble() == null, room.Trouble() ?? "");
    }

    private static void CheckGone()
    {
        Room room = Playing(4, out Player a, out Player b);
        b.IsThere = false; // His game crashed: he can't say goodbye.
        room.Run(1);
        bool isAlone = !a.Talk.HasOpponent && a.Talk.End == Side.A;
        b.IsThere = true;
        b.Coming.Clear();
        b.Talk = new TennisTalk(99) { Me = b.Id };
        b.Talk.SayHello(true);
        room.Run(1);
        bool knowsTable = b.Talk.IsFriendAtTable && b.Talk.FreeEnd == Side.B;
        b.Talk.Join(room.Now);
        room.Run(3);
        Check("tennis talk: a friend whose game crashed can come back and play on", isAlone && knowsTable && room.Trouble() == null, room.Trouble() ?? "");

        // Back so quickly that nobody saw him go.
        b.Coming.Clear();
        b.Talk = new TennisTalk(100) { Me = b.Id };
        b.Talk.SayHello(true);
        room.Run(4);
        b.Talk.Join(room.Now);
        room.Run(4);
        Check("tennis talk: also when nobody noticed that he was gone", room.Trouble() == null, room.Trouble() ?? "");

        var switching = new Room(41, 2);
        Player on = switching[0], off = switching[1];
        on.Talk.Join(switching.Now);
        off.Talk.Join(switching.Now);
        switching.Run(3);
        bool hadBoth = on.Talk.HasOpponent && on.Talk.HasTable(off.Id);
        SwitchOff(off);
        switching.Run(3);
        bool isToldOff = !on.Talk.HasTable(off.Id) && !on.Talk.HasOpponent && on.Talk.End != Side.None;
        off.IsOff = false;
        off.Talk.SayHello(true);
        switching.Run(3);
        Check("tennis talk: a friend who switches the table off says so, and it can come back",
            hadBoth && isToldOff && on.Talk.HasTable(off.Id) && off.Talk.HasTable(on.Id));

        var strange = new TennisTalk(1) { Me = 5 };
        strange.Hear(6, new TableMessage { What = TableKind.Hello, Version = 9, Side = Side.A }, true, 1);
        strange.Join(2);
        bool isIgnored = strange.IsOther(6) && !strange.HasTable(6) && strange.End == Side.A && !strange.HasOpponent;
        strange.Hear(6, new TableMessage { What = TableKind.Start, Version = 9, Side = Side.A, MatchId = 3 }, true, 3);
        Check("tennis talk: a friend with another version of this can't start anything", isIgnored && !strange.HasMatch);
        strange.Hear(7, new TableMessage { What = TableKind.Start, Version = 1, Side = Side.A, MatchId = 3 }, true, 3);
        strange.Hear(7, new TableMessage { What = TableKind.Yes, Version = 1, Side = Side.B }, true, 3);
        strange.Hear(7, new TableMessage { What = TableKind.Offer, Version = 1, Side = Side.B }, true, 3);
        Check("tennis talk: nor can somebody who isn't at the table", !strange.HasMatch && !strange.DoesFriendOffer);
    }

    /// <summary>Everybody does anything for half a minute. Then there is peace, and everything must fit.</summary>
    private static void CheckAnything(int rooms)
    {
        string trouble = null;
        int matches = 0;
        for (int seed = 0; seed < rooms && trouble == null; seed++)
        {
            var chance = new Random(seed);
            var room = new Room(seed, 2 + seed % 2, 0.02, seed % 5 == 0 ? 1.2 : 0.3);
            room.Run(30, player =>
            {
                switch (chance.Next(60))
                {
                    case 0:
                    case 1:
                        player.Talk.Join(room.Now);
                        break;
                    case 2 when chance.Next(3) == 0:
                        player.Talk.Leave();
                        break;
                    case 3:
                        player.Talk.Offer(Points, 0, Side.None, room.Now);
                        break;
                    case 4:
                        player.Talk.Offer(Points, 77, (Side)chance.Next(1, 3), room.Now);
                        break;
                    case 10:
                        player.Talk.Offer(Free, 0, Side.None, room.Now);
                        break;
                    case 5:
                    case 6:
                        player.Talk.Answer(chance.Next(3) > 0, room.Now);
                        break;
                    case 7:
                        player.IsBallDead = !player.IsBallDead;
                        break;
                    case 8 when chance.Next(8) == 0:
                        player.IsAboard = false;
                        player.Talk.Leave();
                        break;
                    case 9:
                        player.IsAboard = true;
                        break;
                }
            });
            foreach (Player player in room.Players)
            {
                player.IsAboard = true;
            }
            room.Run(35);
            trouble = room.Trouble() is string what ? $"room {seed}: {what}" : null;
            matches += room[0].Talk.HasMatch || room[1].Talk.HasMatch ? 1 : 0;
        }
        Check("tennis talk: whatever two or three players do, in the end they agree", trouble == null && matches > rooms / 5, trouble ?? $"{matches} of {rooms} played");
    }
}
