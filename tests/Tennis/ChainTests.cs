using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other tests have one, too.

/// <summary>
/// Two PCs never disagree about the score. The model for it is design_rules.py (check_messages, two_pcs); here the real
/// messages travel, packed. The cases that somebody thought of are in ChainCases.
/// </summary>
internal static class ChainTests
{
    public static void Run()
    {
        Cards();
        Messages();
        TwoPcs();
        FreePlay();
        ChainCases.Run();
    }

    /// <summary>The table of part 4: what each card costs. Checked with design_cards.py.</summary>
    private static void Cards()
    {
        byte[] serves = { 0, 30, 13, 10, 11, 10, 11, 12, 10, 11 }, returns = { 0, 0, 5, 4, 3, 4, 6, 0, 4, 3 };
        var wrong = new List<string>();
        for (byte card = 0; card <= 9; card++)
        {
            foreach (bool isServe in new[] { true, false })
            {
                foreach (Side by in new[] { Side.A, Side.B })
                {
                    byte want = (isServe ? serves : returns)[card];
                    Side winner = want is 0 or 30 ? Side.None : Sides.Other(by);
                    var referee = new Referee(ChainPlayer.Rules(PlayMode.Match, ServeRules.Normal, 1, isServe ? by : Sides.Other(by)));
                    var events = new List<RefereeEvent> { new() { Kind = Fact.Toss, Who = referee.Word }, new() { Kind = Fact.Hit, Who = referee.Word } };
                    if (!isServe)
                    {
                        ChainRules.CardEvents(0, true, Sides.Other(by), events);
                        events.Add(new RefereeEvent { Kind = Fact.Hit, Who = by });
                    }
                    ChainRules.CardEvents(card, isServe, by, events);
                    Call[] calls = events.Select(e => referee.Step(e)).Where(call => call.Verdict != Verdict.None).ToArray();
                    bool isRight = want == 0 ? calls.Length == 0 && referee.Phase == Phase.In : calls.Length == 1 && calls[0].Why == want && calls[0].For == winner;
                    if (!isRight)
                    {
                        wrong.Add($"{(isServe ? "serve" : "return")} {card} by {by}: {string.Join(",", calls.Select(c => c.Why))}");
                    }
                }
            }
        }
        Check("tennis chain: every card costs what the table says", wrong.Count == 0, string.Join(" / ", wrong));
    }

    /// <summary>
    /// check_messages: the receiver's PC judges what it sees, and both PCs judge the message about it. The two are always the
    /// same, for every reason there is.
    /// </summary>
    private static void Messages()
    {
        int rallies = TableTennisTests.IsLong ? 60000 : 4000, done = 0, links = 0;
        var random = new Random(4);
        var reasons = new SortedSet<int>();
        string wrong = "";
        while (done < rallies && wrong.Length == 0)
        {
            MatchRules rules = ChainPlayer.Rules(PlayMode.Match, (ServeRules)random.Next(3), (byte)(random.Next(2) * 2 + 1), random.Next(2) == 0 ? Side.A : Side.B);
            ChainPlayer a = new(rules, Side.A, random), b = new(rules, Side.B, random);
            while (a.Chain.Truth.Phase != Phase.Over && wrong.Length == 0)
            {
                ChainPlayer me = a.Chain.HasWord ? a : b, friend = me == a ? b : a;
                if (a.Chain.HasWord == b.Chain.HasWord)
                {
                    wrong = "both have the word, or nobody";
                    break;
                }
                bool isBreak = me.Chain.Truth.Phase is Phase.Interval or Phase.Ends;
                ChainLink link = isBreak ? ChainPlayer.Rule(RuleKind.Ready) : me.Next();
                foreach (Side ready in isBreak ? new[] { Side.A, Side.B } : new[] { Side.None })
                {
                    link.Rule.Who = ready;
                    if (isBreak)
                    {
                        me.Preview.CopyFrom(me.Chain.Truth);
                        me.Preview.Step(new RefereeEvent { Kind = Fact.Ready, Who = ready });
                    }
                    me.Say(ref link);
                    bool isRead = ChainPlayer.TryOpen(ChainPlayer.Pack(link, 1), 1, me.Me, out ChainLink read);
                    Arrival arrival = isRead ? friend.Chain.Take(read, links) : Arrival.Trouble;
                    links++;
                    if (arrival != Arrival.Applied || me.Wrong.Length > 0 || a.Chain.Truth.Checksum() != b.Chain.Truth.Checksum() || a.Chain.Count != b.Chain.Count)
                    {
                        wrong = $"{arrival} {me.Wrong} {friend.Chain.Problem}";
                    }
                }
                byte why = link.Kind == LinkKind.End ? link.End.Call.Why : link.Kind == LinkKind.Rule ? link.Rule.Why : (byte)0;
                if (why != 0)
                {
                    reasons.Add(why);
                    done++;
                }
            }
        }
        Check("tennis chain: what the receiver sees and what the message says is the same call, always", wrong.Length == 0, wrong.Length > 0 ? wrong : $"{done} rallies, {links} messages");
        byte[] all = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 30, 31, 32, 33 };
        byte[] missing = all.Where(why => !reasons.Contains(why)).ToArray();
        Check("tennis chain: and every reason came up", missing.Length == 0, string.Join(",", missing));
    }

    private static void TwoPcs()
    {
        int matches = TableTennisTests.IsLong ? 300 : 6;
        Play("asks at the worst moments, doubles and overtaking copies", matches, seed => new ChainTwoPcs(seed, false));
        Play("the line cut again and again", matches, seed => new ChainTwoPcs(10000 + seed, true));
        Play("and a game that has to be started again", matches, seed => new ChainTwoPcs(20000 + seed, true, true));
    }

    private static void Play(string name, int matches, Func<int, ChainTwoPcs> start)
    {
        string wrong = null;
        int links = 0, asked = 0, cuts = 0, sheets = 0, restarts = 0;
        for (int seed = 0; seed < matches && wrong == null; seed++)
        {
            ChainTwoPcs game = start(seed);
            wrong = game.Play();
            wrong = wrong == null ? null : $"match {seed}: {wrong}";
            links += game.Links;
            asked += game.Asked;
            cuts += game.Cuts;
            sheets += game.Sheets;
            restarts += game.Restarts;
        }
        Check($"tennis chain: {matches} matches on two PCs, {name}", wrong == null, wrong ?? $"{links} messages, {asked} asks, {cuts} cuts, {sheets} sheets, {restarts} restarts");
    }

    private static void FreePlay()
    {
        int games = TableTennisTests.IsLong ? 40 : 2;
        string wrong = null;
        for (int seed = 0; seed < games && wrong == null; seed++)
        {
            wrong = new ChainTwoPcs(30000 + seed, seed % 2 == 1, false, PlayMode.Free).Play(mostLinks: 400);
        }
        Check($"tennis chain: {games} times free play on two PCs", wrong == null, wrong ?? "");
    }
}
