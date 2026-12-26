using System;
using System.Linq;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other tests have one, too.

/// <summary>The cases "On two PCs" of the rules, one by one, and everything that can happen to a message on its way.</summary>
internal static class ChainCases
{
    public static void Run()
    {
        OnTwoPcs();
        CutAfterThePoint();
        CutInTheRally();
        Numbers();
        Refused();
        Different();
        LostLastOne();
        GoneForGood();
        BrokenSheets();
        Copies();
        NoGarbage();
        ChainAskCases.Run();
    }

    private static void OnTwoPcs()
    {
        var pair = new ChainPair();
        pair.SayAndGive(pair.Hit());
        ChainLink hit = pair.Say(pair.Hit()); // B's hit is on its way to A.
        pair.Ask(pair.A, AskKind.Pause, 40);
        bool waits = !pair.B.TryRuleAsk(out _) && !pair.A.TryRuleAsk(out _);
        pair.Give(pair.A, hit);
        string ruled = pair.RuleAll();
        Check("tennis chain: a pause while the friend's hit is on its way is one let and one pause",
            waits && ruled == "Pause40" && pair.AreSame && pair.A.Truth.Phase == Phase.Paused && pair.A.Truth.LastCall.Verdict == Verdict.Let && pair.IsQuiet, ruled);

        pair = new ChainPair();
        ChainLink end = pair.Say(ChainPair.Missed(pair.SayAndGive(pair.Hit())));
        pair.Ask(pair.A, AskKind.Pause, 43); // B's END is on its way to A.
        bool isRuledHere = pair.B.TryRuleAsk(out _);
        pair.Give(pair.A, end);
        ruled = pair.RuleAll();
        Check("tennis chain: a pause while the friend's END is on its way doesn't cost the point",
            !isRuledHere && ruled == "Pause43" && pair.AreSame && pair.Score.A == 1 && pair.A.Truth.Phase == Phase.Paused, $"{ruled} {pair.Score.A}:{pair.Score.B}");

        pair = new ChainPair();
        pair.SayAndGive(pair.Hit());
        AskMessage a = pair.Ask(pair.A, AskKind.Pause, 40, isGiven: false), b = pair.Ask(pair.B, AskKind.Pause, 43, isGiven: false);
        ChainPair.GiveAsk(pair.A, b);
        ChainPair.GiveAsk(pair.B, a);
        ruled = pair.RuleAll();
        Call let = pair.A.Truth.LastCall;
        pair.Ask(pair.A, AskKind.Clear, 40);
        pair.Ask(pair.A, AskKind.Ready);
        pair.Ask(pair.B, AskKind.Ready);
        pair.RuleAll();
        bool isStillPaused = pair.A.Truth.Phase == Phase.Paused;
        pair.Ask(pair.B, AskKind.Clear, 43);
        pair.RuleAll();
        Check("tennis chain: two pauses in the same moment are one let, and both have to be over",
            ruled == "Pause43 Pause40" && isStillPaused && pair.A.Truth.Phase == Phase.Hold && pair.AreSame && let.Verdict == Verdict.Let && let.Why == 43,
            $"{ruled}, {let.Why}, {pair.A.Truth.Phase}");

        // The launch goes straight into the net, but the card says that it lands. Only the card is looked at.
        pair = new ChainPair();
        pair.SayAndGive(pair.Hit());
        ChainLink net = pair.Hit();
        net.Hit.Launch.P = new V3(1.2, 0, 0.2);
        net.Hit.Launch.V = new V3(-6, 0, -0.5);
        pair.SayAndGive(net);
        pair.SayAndGive(pair.Hit());
        Check("tennis chain: the card counts, whatever a PC has worked out itself",
            Flight.CardOf(net.Hit.Launch, out _) > 1 && pair.AreSame && pair.A.Truth.Phase == Phase.Fly && pair.A.Truth.LastHitter == Side.A);
    }

    private static void CutAfterThePoint()
    {
        var pair = new ChainPair();
        pair.Say(ChainPair.Missed(pair.SayAndGive(pair.Hit()))); // Never gets to A.
        bool isTakenBack = pair.B.TakeSheet(pair.A.ToSheet(), true);
        bool answers = pair.B.IsStuck(10) && !pair.A.IsStuck(10);
        bool isTaken = pair.A.TakeSheet(pair.B.ToSheet(), false);
        bool isAnswered = pair.B.TakeBeat(Codec.NumberOf(pair.A.Count), pair.A.Truth.Checksum(), 11) == Arrival.Known && !pair.B.IsStuck(11);
        Check("tennis chain: the line was cut after the point: the longer match counts, and the point stays",
            !isTakenBack && answers && isTaken && isAnswered && pair.AreSame && pair.Score.A == 1, $"{isTakenBack} {answers} {isTaken} {isAnswered}");
        Check("tennis chain: the same sheet again changes nothing", !pair.A.TakeSheet(pair.B.ToSheet(), true) && !pair.A.IsStuck(20) && pair.AreSame);
    }

    private static void CutInTheRally()
    {
        var pair = new ChainPair();
        pair.Point(Side.A);
        pair.SayAndGive(pair.Hit());
        pair.Say(pair.Hit()); // B's return never gets to A.
        bool isTaken = pair.A.TakeSheet(pair.B.ToSheet(), true);
        HitMessage last = pair.A.LastHit;
        pair.Ask(pair.A, AskKind.Pause, 41);
        pair.RuleAll();
        bool isPaused = pair.AreSame && pair.A.Truth.Phase == Phase.Paused && pair.Score.A == 1 && pair.Score.B == 0;
        pair.Ask(pair.A, AskKind.Clear, 41);
        pair.Ask(pair.A, AskKind.Ready);
        pair.Ask(pair.B, AskKind.Ready);
        pair.RuleAll();
        Check("tennis chain: the line was cut in a rally: the same score, and it is played again",
            isTaken && last.Equals(pair.B.LastHit) && isPaused && pair.A.Truth.Phase == Phase.Hold && pair.AreSame && pair.IsQuiet, $"{isTaken} {isPaused} {pair.A.Truth.Phase}");
    }

    /// <summary>255 is followed by 1. Two messages that change places right there, and copies of old ones.</summary>
    private static void Numbers()
    {
        var pair = new ChainPair(bestOf: 7);
        var all = new ChainLink[700];
        bool isRight = true;
        int count = 0, early = 0;
        while (count < 600)
        {
            if (pair.A.Truth.Phase is Phase.Interval or Phase.Ends)
            {
                foreach (Side side in new[] { Side.A, Side.B })
                {
                    ChainLink ready = ChainPlayer.Rule(RuleKind.Ready);
                    ready.Rule.Who = side;
                    all[count++] = pair.SayAndGive(ready);
                }
                continue;
            }
            TennisChain server = pair.A.HasWord ? pair.A : pair.B, receiver = server == pair.A ? pair.B : pair.A;
            ChainLink serve = pair.Say(pair.Hit(4)); // Out.
            all[count++] = serve;
            isRight &= pair.Give(receiver, serve) == Arrival.Applied && pair.Give(receiver, serve) == Arrival.Known;
            ChainLink end = pair.Say(new ChainLink { Kind = LinkKind.End, End = new EndMessage { Fact = Fact.Past, Who = receiver == pair.A ? Side.A : Side.B } });
            all[count++] = end;
            if (receiver.HasWord) // He serves next, so he goes on without waiting.
            {
                ChainLink next = pair.Say(ChainPlayer.Rule(RuleKind.Next));
                all[count++] = next;
                early++;
                isRight &= pair.Give(server, next) == Arrival.Early && pair.Give(server, end) == Arrival.Applied && server.TryNextHeld(out ChainLink held)
                    && server.Take(held, 0) == Arrival.Applied && !server.TryNextHeld(out _);
            }
            else
            {
                isRight &= pair.Give(server, end) == Arrival.Applied;
                all[count++] = pair.SayAndGive(ChainPlayer.Rule(RuleKind.Next));
            }
            isRight &= pair.AreSame && pair.A.Count == count && NumberOf(all[count - 1]) == (count - 1) % 255 + 1;
            uint sum = pair.A.Truth.Checksum();
            for (int back = 1; back < Math.Min(count, 120); back += 7)
            {
                ChainLink old = all[count - 1 - back];
                isRight &= pair.Give(pair.A, old) != Arrival.Applied && pair.Give(pair.B, old) != Arrival.Applied;
            }
            isRight &= pair.A.Truth.Checksum() == sum && !pair.A.IsStuck(99) && !pair.B.IsStuck(99) && pair.A.Problem == null && pair.B.Problem == null;
        }
        Check("tennis chain: 600 messages, some twice, some too early, some long after: nothing changes, and 255 is followed by 1", isRight && early > 20, $"{pair.A.Count}, {early} too early: {pair.A.Problem} {pair.B.Problem}");
    }

    private static int NumberOf(ChainLink link) => link.Kind == LinkKind.Hit ? link.Hit.N : link.Kind == LinkKind.End ? link.End.N : link.Rule.N;

    /// <summary>What makes no sense is never sent, and leaves the match as it was.</summary>
    private static void Refused()
    {
        var pair = new ChainPair();
        var wrong = "";
        void No(string what, TennisChain chain, ChainLink link)
        {
            uint sum = chain.Truth.Checksum();
            int count = chain.Count;
            wrong += chain.Commit(ref link) || chain.Truth.Checksum() != sum || chain.Count != count || chain.Problem == null ? what + ", " : "";
        }
        var end = new ChainLink { Kind = LinkKind.End, End = new EndMessage { Fact = Fact.Floor } };
        No("a hit without the word", pair.B, pair.PlayerB.Hit(HitKind.Serve, 0));
        No("a hit of the friend's", pair.A, pair.PlayerB.Hit(HitKind.Serve, 0));
        No("END before the serve", pair.A, end);
        No("Next before the serve", pair.A, ChainPlayer.Rule(RuleKind.Next));
        ChainLink hit = pair.SayAndGive(pair.Hit());
        end.End.Passed = 2;
        No("END without the word", pair.A, end);
        No("a pause without the word", pair.A, ChainPlayer.Rule(RuleKind.Pause, 40));
        end.End.Passed = 0;
        No("two hits in a row", pair.A, pair.PlayerA.Hit(HitKind.Return, 0));
        No("Again in a rally", pair.B, ChainPlayer.Rule(RuleKind.Again, 20));
        end.End.IsTossed = true;
        No("a toss in a rally", pair.B, end);
        No("END that decides nothing", pair.B, new ChainLink { Kind = LinkKind.End, End = new EndMessage { Passed = 1, Fact = Fact.Court, Who = Side.B } });
        pair.SayAndGive(ChainPair.Missed(hit));
        No("a hit after the point", pair.A, pair.PlayerA.Hit(HitKind.Serve, 0));
        ChainLink pause = ChainPlayer.Rule(RuleKind.Pause, 40);
        No("Next without the word", pair.B, ChainPlayer.Rule(RuleKind.Next));
        pair.SayAndGive(pause);
        No("a hit in a pause", pair.A, pair.PlayerA.Hit(HitKind.Serve, 0));
        Check("tennis chain: what makes no sense isn't sent", wrong.Length == 0 && pair.AreSame, wrong);

        ChainLink time = ChainPlayer.Rule(RuleKind.Clear, 40);
        time.Rule.WorldSeconds = 777;
        pair = new ChainPair();
        ChainLink clear = pair.SayAndGive(time);
        time = ChainPlayer.Rule(RuleKind.Stop);
        time.Rule.WorldSeconds = 777;
        Check("tennis chain: only the end of a match has the time of the world", clear.Rule.WorldSeconds == 0 && pair.SayAndGive(time).Rule.WorldSeconds == 777);
    }

    /// <summary>Should the two ever differ, for whatever reason, it is noticed, nobody goes on, and the sheet heals it.</summary>
    private static void Different()
    {
        var pair = new ChainPair();
        pair.SayAndGive(pair.Hit());
        ChainLink end = pair.Say(ChainPair.Missed(new ChainLink { Hit = pair.A.LastHit }));
        ChainLink other = end;
        other.End.Call.Why = 1;
        uint sum = pair.A.Truth.Checksum();
        bool isSeen = pair.Give(pair.A, other) == Arrival.Trouble && pair.A.Truth.Checksum() == sum && pair.A.IsStuck(0) && !pair.A.HasWord;
        other = end;
        other.End.Checksum ^= 1;
        isSeen &= pair.Give(pair.A, other) == Arrival.Trouble;
        bool isHealed = pair.A.TakeSheet(pair.B.ToSheet(), true) && pair.AreSame && !pair.A.IsStuck(0) && pair.A.HasWord;
        Check("tennis chain: another result than the friend's is noticed, and his sheet heals it", isSeen && isHealed, $"{isSeen} {isHealed}");

        pair = new ChainPair();
        pair.Say(pair.Hit(0));
        var stranger = new TennisChain(pair.B.Truth.Clone(), Side.A);
        ChainLink pause = ChainPlayer.Rule(RuleKind.Pause, 40);
        stranger.Commit(ref pause);
        pair.Give(pair.B, pause);
        bool differ = pair.A.Count == pair.B.Count && !pair.AreSame;
        isSeen = pair.A.TakeBeat(1, pair.B.Truth.Checksum(), 0) == Arrival.Trouble && pair.B.TakeBeat(1, pair.A.Truth.Checksum(), 0) == Arrival.Trouble;
        string a = pair.A.ToSheet(), b = pair.B.ToSheet();
        bool isBTaken = pair.B.TakeSheet(a, true), isATaken = pair.A.TakeSheet(b, false);
        Check("tennis chain: two different matches of the same length: one of them counts, on both",
            differ && isSeen && isBTaken && !isATaken && pair.AreSame && pair.A.Truth.Phase == Phase.Served, $"{differ} {isSeen} {isBTaken} {isATaken}");
        isSeen = pair.A.TakeBeat(1, pair.B.Truth.Checksum(), 1) == Arrival.Known && pair.B.TakeBeat(1, pair.A.Truth.Checksum(), 1) == Arrival.Known;
        Check("tennis chain: and after that it goes on", isSeen && !pair.A.IsStuck(5) && !pair.B.IsStuck(5) && pair.B.HasWord);
    }

    /// <summary>After a lost last message nothing else comes: it is the friend's turn, and he doesn't know it.</summary>
    private static void LostLastOne()
    {
        var pair = new ChainPair();
        pair.Say(pair.Hit());
        byte n = Codec.NumberOf(pair.A.Count);
        uint sum = pair.A.Truth.Checksum();
        bool isPatient = pair.B.TakeBeat(n, sum, 100) == Arrival.Early && !pair.B.IsStuck(100.9);
        pair.B.TakeBeat(n, sum, 102);
        bool isStuck = pair.B.IsStuck(102);
        bool knows = pair.A.TakeBeat(0, pair.B.Truth.Checksum(), 100) == Arrival.Known && !pair.A.IsStuck(100);
        pair.A.TakeBeat(0, pair.B.Truth.Checksum(), 102);
        knows &= pair.A.IsStuck(102) && !pair.A.IsStuck(106);
        bool isTaken = pair.B.TakeSheet(pair.A.ToSheet(), true) && !pair.B.IsStuck(110) && pair.B.HasWord && pair.AreSame;
        Check("tennis chain: a last message that got lost is found by the beats", isPatient && isStuck && knows && isTaken, $"{isPatient} {isStuck} {knows} {isTaken}");

        pair = new ChainPair();
        pair.SayAndGive(pair.Hit());
        ChainLink lost = pair.Say(ChainPair.Missed(new ChainLink { Hit = pair.A.LastHit }));
        bool isGap = pair.Give(pair.A, lost, 50) == Arrival.Applied;
        pair.Say(ChainPlayer.Rule(RuleKind.Next));
        ChainLink copy = pair.Say(pair.Hit());
        isGap &= pair.Give(pair.B, copy, 60) == Arrival.Early && !pair.B.IsStuck(60.9) && pair.B.IsStuck(61.1) && !pair.B.TryNextHeld(out _);
        Check("tennis chain: a gap is given a second, then the sheet has to come", isGap && pair.B.TakeSheet(pair.A.ToSheet(), true) && pair.AreSame && !pair.B.IsStuck(70));
    }

    /// <summary>He had more, but started the game again, and what he said last is gone. What I had of it must not come back.</summary>
    private static void GoneForGood()
    {
        var pair = new ChainPair();
        string sheet = pair.A.ToSheet();
        pair.Say(pair.Hit());
        ChainLink second = ChainPlayer.Rule(RuleKind.Pause, 40);
        second.Rule.N = 2;
        bool isHeld = pair.Give(pair.B, second, 10) == Arrival.Early && pair.B.IsStuck(12);
        bool isTaken = pair.B.TakeSheet(sheet, true);
        ChainLink first = pair.Hit();
        first.Hit.N = 1;
        bool goesOn = !pair.B.IsStuck(20) && pair.Give(pair.B, first, 20) == Arrival.Applied && !pair.B.TryNextHeld(out _);
        Check("tennis chain: what a friend has lost for good doesn't come back", isHeld && !isTaken && goesOn, $"{isHeld} {isTaken} {goesOn}");

        pair = new ChainPair();
        pair.Give(pair.B, second, 10);
        bool wasStuck = pair.B.IsStuck(12); // And this time his new messages are faster than his sheet.
        goesOn = pair.Give(pair.B, first, 13) == Arrival.Applied && !pair.B.TryNextHeld(out _);
        Check("tennis chain: also when he goes on before his sheet is here", wasStuck && goesOn);
    }

    /// <summary>One wrong character anywhere. Never an exception, and never another score.</summary>
    private static void BrokenSheets()
    {
        var pair = new ChainPair(bestOf: 3);
        pair.Point(Side.A);
        pair.Point(Side.B);
        pair.SayAndGive(pair.Hit());
        pair.Ask(pair.B, AskKind.Pause, 42);
        string sheet = pair.A.ToSheet();
        int taken = 0, wrong = 0;
        for (int i = 0; i < sheet.Length; i++)
        {
            foreach (char c in "0179,;|.-x ")
            {
                string broken = sheet.Substring(0, i) + c + sheet.Substring(i + 1);
                var chain = new TennisChain(new Referee(pair.A.Truth.Rules), Side.B);
                if (c != sheet[i] && chain.TakeSheet(broken, true))
                {
                    taken++;
                    wrong += chain.Truth.Checksum() != pair.A.Truth.Checksum() ? 1 : 0;
                }
            }
        }
        var other = new TennisChain(new Referee(pair.A.Truth.Rules), Side.B);
        bool isNothing = !other.TakeSheet(null, true) && !other.TakeSheet("", true) && !other.TakeSheet("|||", true) && !other.TakeSheet(sheet.Substring(0, sheet.Length - 9), true)
            && other.Count == 0;
        Check("tennis chain: a broken sheet never gives another score", wrong == 0 && isNothing, $"{sheet.Length} characters, {taken} still readable, {wrong} wrong");
        bool isWhole = other.TakeSheet(sheet, true) && other.LastHit.Equals(pair.A.LastHit) && Rest(other.ToSheet()) == Rest(sheet);
        Check("tennis chain: a sheet read and written again is the same", isWhole, other.ToSheet() + " and " + sheet);
    }

    private static string Rest(string sheet) => sheet.Substring(0, sheet.LastIndexOf('|')) + "|" + string.Join(";", sheet.Split(';').Skip(1));

    /// <summary>What goes out with the stream is my last message, as long as nothing newer is there.</summary>
    private static void Copies()
    {
        var pair = new ChainPair();
        bool isNone = !pair.A.TryCopy(out _) && !pair.B.TryCopy(out _);
        ChainLink hit = pair.SayAndGive(pair.Hit());
        bool isMine = pair.A.TryCopy(out ChainLink copy) && copy.Equals(hit) && !pair.B.TryCopy(out _);
        pair.SayAndGive(pair.Hit());
        Check("tennis chain: only the newest message is copied, and only by whoever said it", isNone && isMine && !pair.A.TryCopy(out _) && pair.B.TryCopy(out _));
        ChainLink raw = pair.Hit(), said = raw;
        pair.A.Commit(ref said);
        Check("tennis chain: whoever sends goes on with what the friend reads",
            said.Hit.Launch.Equals(Codec.AsSent(raw.Hit.Launch)) && pair.Give(pair.B, said) == Arrival.Applied && pair.A.LastHit.Equals(pair.B.LastHit) && pair.A.LastHit.N == 3);
    }

    private static void NoGarbage()
    {
        AppDomain.MonitoringIsEnabled = true;
        var pair = new ChainPair(bestOf: 7);
        pair.Ask(pair.A, AskKind.Fix, 0, FixTo.OneMoreBack);
        ChainLink serve = pair.Hit(), miss = ChainPair.Missed(serve), let = ChainPlayer.Rule(RuleKind.Fix), next = ChainPlayer.Rule(RuleKind.Next);
        let.Rule.IsAgreed = true;
        long before = 0;
        bool isUsed = true;
        for (int i = 0; i < 6000; i++)
        {
            before = i == 1000 ? AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize : before;
            isUsed &= Frame(pair, serve) && Frame(pair, miss) && Frame(pair, let) && Frame(pair, next);
        }
        long garbage = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before;
        Check("tennis chain: messages and frames make no garbage", isUsed && garbage < 100_000, $"{garbage} bytes in 20000 messages, {isUsed}, {pair.A.Problem}");
    }

    private static bool Frame(ChainPair pair, ChainLink link)
    {
        TennisChain from = pair.A.HasWord ? pair.A : pair.B, to = from == pair.A ? pair.B : pair.A;
        bool isGood = from.Commit(ref link) && to.Take(link, 0) == Arrival.Applied;
        to.TakeBeat(Codec.NumberOf(from.Count), from.Truth.Checksum(), 0);
        from.Ask(AskKind.Fix, 0, FixTo.OneMoreBack);
        to.TakeAsk(from.LastAsk);
        to.FriendWants(out _);
        to.TryRuleAsk(out _);
        from.TryRuleAsk(out _);
        from.TryCopy(out _);
        to.TryNextHeld(out _);
        return isGood && !from.IsStuck(0);
    }
}
