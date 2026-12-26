using System;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>Messages that never arrive.</summary>
internal static partial class TalkTests
{
    /// <summary>
    /// A third of all messages never arrives, and another third comes twice. What was asked and answered must still count,
    /// within the time that people wait before they press again.
    /// </summary>
    private static void CheckLost()
    {
        string wrong = "";
        double longest = 0;
        for (int seed = 0; seed < 120; seed++)
        {
            Room room = Playing(seed, out Player a, out Player b);
            room.Lost = room.Doubled = 0.33;
            Player asks = seed % 4 < 2 ? a : b, answers = asks == a ? b : a;
            bool Until(Func<bool> isDone)
            {
                double start = room.Now;
                while (!isDone() && room.Now < start + 30)
                {
                    room.Run(Tick);
                }
                longest = Math.Max(longest, room.Now - start);
                return isDone();
            }
            uint id = a.MatchId;
            answers.Offers = 0;
            asks.Talk.Offer(Points, 0, Side.None, room.Now);
            bool isSeen = Until(() => answers.Talk.DoesFriendOffer);
            answers.Talk.Answer(seed % 3 > 0, room.Now);
            if (seed % 3 == 0)
            {
                bool isRefused = Until(() => !asks.Talk.IsMyOfferOpen);
                room.Run(5);
                wrong += isSeen && isRefused && a.MatchId == id && !answers.Talk.DoesFriendOffer && answers.Offers == 1 && asks.Refused == 1 ? ""
                    : $" {seed}, no: {isSeen} {isRefused} {answers.Offers} {asks.Refused}.";
                continue;
            }
            bool isBegun = Until(() => a.MatchId != id && b.MatchId == a.MatchId);
            int starts = a.Starts;
            room.Run(5);
            wrong += isSeen && isBegun && a.Rules.Mode == PlayMode.Match && room.Trouble() == null && a.Starts == starts && b.Starts == starts && answers.Offers == 1 ? ""
                : $" {seed}, yes: {isSeen} {isBegun} {a.Rules.Mode} {room.Trouble()} {a.Starts} {b.Starts} {answers.Offers}.";
        }
        Check("tennis talk: a question, its answer and the start survive a line that loses a third", wrong == "", wrong == "" ? $"{longest:F1} s at most" : wrong);

        // His goodbye got lost. The one who still plays must not wait for him for ever.
        string ghosts = "";
        for (int seed = 0; seed < 20; seed++)
        {
            Room room = Playing(seed, out Player a, out Player b);
            Player goes = seed % 2 == 0 ? a : b, stays = goes == a ? b : a;
            room.Lost = 1;
            goes.Talk.Leave();
            room.Run(1);
            room.Lost = 0;
            room.Run(6);
            ghosts += stays.Talk.HasOpponent || room.Trouble() != null ? $" {seed}: {room.Trouble()}." : "";
        }
        Check("tennis talk: a friend who has left is gone, even if his goodbye got lost", ghosts == "", ghosts);

        ghosts = "";
        for (int seed = 0; seed < 20; seed++)
        {
            Room room = Playing(seed, out Player a, out Player b);
            Player goes = seed % 2 == 0 ? a : b, stays = goes == a ? b : a;
            room.Lost = 1;
            SwitchOff(goes);
            room.Run(1);
            room.Lost = 0;
            room.Run(6);
            ghosts += stays.Talk.HasOpponent || stays.Talk.HasTable(goes.Id) ? $" {seed}." : "";
        }
        Check("tennis talk: so is one who has switched the table off", ghosts == "", ghosts);

        // His table broke, and nothing of it runs any more but this. He has forgotten everything, also what was still to be said.
        ghosts = "";
        for (int seed = 0; seed < 20; seed++)
        {
            Room room = Playing(seed, out Player a, out Player b);
            Player goes = seed % 2 == 0 ? a : b, stays = goes == a ? b : a;
            room.Lost = seed % 4 < 2 ? 0 : 1;
            goes.Talk.Leave();
            goes.Talk.Clear();
            goes.Talk.SayGone();
            goes.IsOff = true;
            room.Run(1);
            bool isTold = !stays.Talk.HasOpponent;
            room.Lost = 0;
            room.Run(6);
            ghosts += isTold != (seed % 4 < 2) || stays.Talk.HasOpponent || stays.Talk.HasTable(goes.Id) || room.Trouble() != null ? $" {seed}: {isTold} {room.Trouble()}." : "";
        }
        Check("tennis talk: and one whose table broke", ghosts == "", ghosts);

        // He has gone before the match with him began. The one who stays has no match yet that anybody could miss.
        ghosts = "";
        for (int seed = 0; seed < 20; seed++)
        {
            var room = new Room(seed, 2);
            Player goes = room[0], stays = room[1];
            goes.IsBallDead = false;
            goes.Talk.Join(room.Now);
            room.Run(1);
            stays.Talk.Join(room.Now);
            room.Run(1);
            bool isEarly = stays.Talk.HasOpponent && !stays.Talk.HasMatch;
            room.Lost = 1;
            if (seed % 2 == 0)
            {
                goes.Talk.Leave();
            }
            else
            {
                SwitchOff(goes);
            }
            room.Run(1);
            room.Lost = 0;
            room.Run(6);
            ghosts += !isEarly || stays.Talk.HasOpponent ? $" {seed}: {isEarly}." : "";
        }
        Check("tennis talk: also when he goes before the match has begun", ghosts == "", ghosts);
        CheckLostStart();
    }

    /// <summary>Only the start gets lost, and what is said right after it arrives.</summary>
    private static void CheckLostStart()
    {
        string swaps = "", late = "", offers = "", ghosts = "", anew = "";
        for (int seed = 0; seed < 60; seed++)
        {
            Room room = Playing(seed, out Player a, out Player b);
            Player asks = seed % 4 < 2 ? a : b, answers = asks == a ? b : a;
            Side then = Sides.Other(asks.Talk.End);
            int lost = 0;
            double known = double.PositiveInfinity, told = double.PositiveInfinity; // When b has heard of it, and when a says where he stands.
            bool isAsked = false, isNew = seed % 2 == 0; // Somebody has come.
            room.Loses = message =>
            {
                if (message.What == TableKind.Hello && message.MatchId == 4711 && message.Side == a.Talk.End)
                {
                    told = Math.Min(told, room.Now);
                    isAsked |= message.DoesAsk;
                }
                return message.What == TableKind.Start && lost++ < seed / 4 % 4;
            };
            asks.Talk.Offer(Points, 4711, then, room.Now);
            room.Run(1);
            answers.Talk.Answer(true, room.Now);
            void Look(Player _) => known = b.MatchId == 4711 ? Math.Min(known, room.Now) : known;
            room.Run(0.3 + seed % 5 * 0.3, Look);
            if (isNew)
            {
                a.Talk.SayHello(true);
            }
            room.Run(9, Look);
            late += told >= known && told < known + 1 && isAsked == isNew ? "" : $" {seed}: {told - known:F1} s {isAsked}.";
            swaps += a.MatchId == 4711 && b.MatchId == 4711 && asks.Talk.End == then && room.Trouble() == null && a.Starts == 2 && b.Starts == 2 ? ""
                : $" {seed}: {a.MatchId} {b.MatchId} {a.Starts} {b.Starts} {room.Trouble()}.";

            // Whoever has begun a match can ask for something else before the friend has heard of it.
            room = Playing(seed, out a, out b);
            lost = 0;
            room.Loses = message => message.What == TableKind.Start && lost++ < 1;
            b.Talk.Offer(Points, 0, Side.None, room.Now);
            room.Run(1);
            a.Talk.Answer(true, room.Now);
            room.Run(0.2);
            a.Talk.Offer(new MatchRules { Mode = PlayMode.Free, BestOf = 1 }, 0, Side.None, room.Now);
            room.Run(3);
            offers += a.MatchId == b.MatchId && b.Rules.Mode == PlayMode.Match && a.Talk.IsMyOfferOpen && b.Talk.DoesFriendOffer ? ""
                : $" {seed}: {a.MatchId} {b.MatchId} {b.Rules.Mode} {b.Talk.DoesFriendOffer}.";

            // The friend has gone meanwhile, and nobody heard him go.
            room = Playing(seed, out a, out b);
            b.Talk.Offer(Points, 4711, Side.A, room.Now);
            room.Run(1);
            a.Talk.Answer(true, room.Now);
            room.Lost = 1;
            room.Run(0.5);
            b.Talk.Leave();
            room.Run(0.5);
            room.Lost = 0;
            room.Run(6);
            ghosts += a.Talk.HasOpponent || room.Trouble() != null ? $" {seed}: {room.Trouble()}." : "";

            // His game starts anew just then, and he takes the bat at the end where the match would have had him.
            room = Playing(seed, out a, out b);
            b.Talk.Offer(Points, 4711, Side.A, room.Now);
            room.Run(1);
            room.Loses = message => message.What == TableKind.Start && message.MatchId == 4711;
            a.Talk.Answer(true, room.Now);
            room.Run(0.5);
            b.Coming.Clear();
            b.Talk = new TennisTalk(99) { Me = b.Id };
            b.Talk.Join(room.Now);
            room.Run(6);
            anew += b.Talk.End == Side.A && room.Trouble() == null ? "" : $" {seed}: {b.Talk.End} {room.Trouble()}.";
        }
        Check("tennis talk: both change places for a match, also when its start gets lost", swaps == "", swaps);
        Check("tennis talk: as soon as the friend knows it, all others hear of it, and what was to be asked is asked", late == "", late);
        Check("tennis talk: a friend whose game starts anew when a match begins gets another one soon", anew == "", anew);
        Check("tennis talk: a question asked right after a start that got lost doesn't keep the start away", offers == "", offers);
        Check("tennis talk: nobody waits for a friend who left when a match began", ghosts == "", ghosts);
    }

    // As TableTennis does it. From then on it listens to nobody.
    private static void SwitchOff(Player player)
    {
        player.Talk.Leave();
        player.Talk.SayGone();
        player.IsOff = true;
    }
}
