using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other tests have one, too.

/// <summary>
/// The referee against the model in Python that the rules were tried out in: its test cases, its random matches, and any
/// event at any moment. Then what the model doesn't have: copies, sheets, checksums and the board.
/// </summary>
internal static class RefereeTests
{
    private const uint Start = 2166136261;

    public static void Run()
    {
        Cases();
        Matches();
        Anything();
        Counting();
        Copies();
        SheetsAndSums();
        Board();
        BothSidesOfTheMachine();
        Odd();
        NoGarbage();
    }

    private static IEnumerable<string[]> Rows(string file) => TableTennisTests.Data(file).Split('\n')
        .Where(line => line.Length > 0 && line[0] != '#').Select(line => Array.ConvertAll(line.Split('|'), part => part.Trim()));

    private static void Cases()
    {
        int count = 0;
        var wrong = new List<string>();
        foreach (string[] row in Rows("referee-cases.txt"))
        {
            count++;
            RefereeModel model = RefereeModel.At(RefereeModel.RulesOf(row[1]), row[2].Trim('-'));
            var calls = new List<string>();
            foreach (Happening h in RefereeModel.Parse(row[3]))
            {
                if (h.Kind == "toss")
                {
                    if (model.Referee.Phase == Phase.Called)
                    {
                        model.Step(new Happening("next"));
                    }
                    h.Who = h.Who == Side.None ? model.Referee.Score.Server : h.Who;
                }
                Call call = model.Step(h);
                if (call.Verdict != Verdict.None)
                {
                    calls.Add($"{call.Verdict} {Name(call.For)} {call.Why}");
                }
            }
            Referee r = model.Referee;
            ScoreNow s = r.Score;
            MatchFacts f = r.Facts;
            Side word = r.Rules.Mode == PlayMode.Free ? r.Word : s.Server;
            string[] got =
            {
                calls.Count > 0 ? string.Join("; ", calls) : "-",
                $"{r.Phase.ToString().ToLowerInvariant()} {s.GamesA}-{s.GamesB} {s.A}:{s.B} {Name(word)}",
                $"{f.LongestRally} {f.FastestKmh} {Name(f.FastestBy)} {f.AcesA}-{f.AcesB}",
            };
            for (int i = 0; i < got.Length; i++)
            {
                if (got[i] != row[4 + i])
                {
                    wrong.Add($"{row[0]}: want {row[4 + i]}, got {got[i]}");
                }
            }
        }
        Check("tennis referee: the 100 cases of the model", count == 100 && wrong.Count == 0, wrong.Count > 0 ? string.Join(" / ", wrong.Take(3)) : $"{count}");
    }

    private static string Name(Side side) => side == Side.None ? "-" : side.ToString();

    /// <summary>check_random: 300 matches, 170,000 events, and the same state after each of them.</summary>
    private static void Matches()
    {
        var rnd = new PyRandom(1);
        int same = 0, count = 0, events = 0, changes = 0;
        bool isMirrored = true, isServerRight = true, areChangesRight = true, areGamesReal = true;
        string first = "";
        foreach (string[] row in Rows("referee-matches.txt"))
        {
            var rules = new MatchRules
            {
                BestOf = rnd.Of<byte>(1, 3, 5, 7), Serve = rnd.Of(ServeRules.Easy, ServeRules.Normal, ServeRules.Strict),
                ChangeEnds = rnd.Double() < .7, First = rnd.Of(Side.A, Side.B),
            };
            MatchRules turned = rules;
            turned.First = Sides.Other(rules.First);
            RefereeModel model = new(rules), mirror = new(turned);
            uint sum = Start;
            int n = 0;
            changes = 0;
            string points = "";
            while (model.Referee.Phase != Phase.Over && n < 5000)
            {
                Happening likely = model.Likely(rnd);
                foreach (Happening h in likely != null ? new[] { likely } : new[] { new Happening("ready", Side.A), new Happening("ready", Side.B) })
                {
                    bool wereChanged = model.Referee.AreEndsChanged;
                    Call call = model.Step(h);
                    sum = model.Mix(sum, call);
                    n++;
                    points += call.Verdict == Verdict.Point ? Name(call.For) : "";
                    h.Who = Sides.Other(h.Who);
                    mirror.Step(h);
                    ScoreNow a = model.Referee.Score, b = mirror.Referee.Score;
                    isMirrored &= a.A == b.B && a.B == b.A && mirror.Referee.Phase == model.Referee.Phase && a.Server == Sides.Other(b.Server);
                    isServerRight &= a.IsOver || call.Verdict != Verdict.Point || a.Server == ServerByHand(points, rules.First);
                    changes += model.Referee.AreEndsChanged != wereChanged ? 1 : 0;
                }
            }
            IReadOnlyList<string> games = model.Referee.Games;
            areChangesRight &= changes == (!rules.ChangeEnds ? 0 : games.Count - 1 + (games.Count == rules.BestOf ? 1 : 0));
            foreach (string game in games)
            {
                int[] score = Array.ConvertAll(game.Split(':'), int.Parse);
                int more = score.Max(), less = score.Min();
                areGamesReal &= more >= 11 && more - less >= 2 && (more == 11 || more - less == 2);
            }
            string[] played = row[1].Split(' ');
            bool isSame = RefereeModel.RulesOf(row[0]).Equals(rules) && int.Parse(played[0]) == n && played[2] == string.Join(",", games)
                && row[2] == sum.ToString("x8");
            first += !isSame && first.Length == 0 ? $"match {count}: {n} events, {string.Join(",", games)}, {sum:x8}, but {row[1]}, {row[2]}" : "";
            same += isSame ? 1 : 0;
            events += n;
            count++;
        }
        Check("tennis referee: the 300 random matches of the model, the same after every event", count == 300 && same == count, first.Length > 0 ? first : $"{events} events");
        Check("tennis referee: turned round, it is the same match with A and B swapped", isMirrored);
        Check("tennis referee: the server is the one that counting serve by serve gives", isServerRight);
        Check("tennis referee: ends change after every game and once in the last one", areChangesRight);
        Check("tennis referee: a game ends at 11, or 2 ahead", areGamesReal);
    }

    /// <summary>naive_server: the serving order counted out serve by serve.</summary>
    private static Side ServerByHand(string points, Side first)
    {
        Side now = first;
        int a = 0, b = 0, left = 2, games = 0;
        foreach (char point in points)
        {
            a += point == 'A' ? 1 : 0;
            b += point == 'B' ? 1 : 0;
            left--;
            if (Math.Max(a, b) >= 11 && Math.Abs(a - b) >= 2)
            {
                a = b = 0;
                games++;
                now = games % 2 == 0 ? first : Sides.Other(first);
                left = 2;
            }
            else if ((a >= 10 && b >= 10) || left == 0)
            {
                now = Sides.Other(now);
                left = a >= 10 && b >= 10 ? 1 : 2;
            }
        }
        return now;
    }

    /// <summary>Pauses, wrong calls, catches, stops, free play and the ball machine at moments that nobody would think of.</summary>
    private static void Anything()
    {
        int index = 0, same = 0;
        bool hasWord = true, areSheetsRight = true;
        string first = "";
        foreach (string[] row in Rows("referee-anything.txt"))
        {
            var rnd = new PyRandom((uint)(1000 + index));
            var rules = new MatchRules
            {
                Mode = rnd.Of(PlayMode.Match, PlayMode.Match, PlayMode.Match, PlayMode.Free, PlayMode.Machine), BestOf = rnd.Of<byte>(1, 3, 5, 7),
                Serve = rnd.Of(ServeRules.Easy, ServeRules.Normal, ServeRules.Strict), ChangeEnds = rnd.Double() < .7, First = rnd.Of(Side.A, Side.B),
            };
            var model = new RefereeModel(rules);
            uint sum = Start;
            for (int n = 0; n < 500; n++)
            {
                sum = model.Mix(sum, model.Step(model.Anything(rnd)));
                hasWord &= model.Referee.Word != Side.None;
                if (n % 25 == index % 25) // Whoever takes over the sheet goes on in the same way.
                {
                    var other = new Referee(default);
                    areSheetsRight &= other.TryReadSheet(model.Referee.ToSheet()) && other.Checksum() == model.Referee.Checksum();
                    model.Referee = other;
                }
            }
            ScoreNow s = model.Referee.Score;
            string end = $"{model.Referee.Phase.ToString().ToLowerInvariant()} {model.Referee.Games.Count} {s.A}:{s.B}";
            bool isSame = RefereeModel.RulesOf(row[0]).Equals(rules) && row[1] == end && row[2] == sum.ToString("x8");
            first += !isSame && first.Length == 0 ? $"number {index}, {rules.Mode}: {end} {sum:x8}, but {row[1]} {row[2]}" : "";
            same += isSame ? 1 : 0;
            index++;
        }
        Check("tennis referee: any event at any moment, as in the model", index == 400 && same == index, first.Length > 0 ? first : $"{index * 500} events");
        Check("tennis referee: somebody has the word in every state", hasWord);
        Check("tennis referee: a match goes on the same from its sheet, at any moment", areSheetsRight);
    }

    private static RefereeEvent Event(Fact kind, Side who = Side.None, byte why = 0) => new() { Kind = kind, Who = who, Why = why };

    private static MatchRules Rules(PlayMode mode = PlayMode.Match, ServeRules serve = ServeRules.Normal, byte bestOf = 3) =>
        new() { Mode = mode, Serve = serve, BestOf = bestOf, ChangeEnds = true, First = Side.A };

    /// <summary>The server's serve isn't returned: a point.</summary>
    private static Call Ace(IReferee r)
    {
        if (r.Phase == Phase.Called)
        {
            r.Step(Event(Fact.Next));
        }
        r.Step(Event(Fact.Ready, Side.A));
        r.Step(Event(Fact.Ready, Side.B));
        Side x = r.Score.Server, y = Sides.Other(x);
        r.Step(Event(Fact.Toss, x));
        r.Step(Event(Fact.Hit, x));
        r.Step(Event(Fact.Court, x));
        r.Step(Event(Fact.Court, y));
        return r.Step(Event(Fact.Court, y));
    }

    private static void Counting()
    {
        // Every point goes to the server, so it stays close for ever: 2:0, 2:2 ... 10:10, 11:10, 11:11 ...
        var r = new Referee(Rules());
        for (int i = 0; i < 400; i++)
        {
            Ace(r);
        }
        ScoreNow s = r.Score;
        Check("tennis referee: a game that doesn't end is counted on", s.A == 200 && s.B == 200 && r.Games.Count == 0 && r.Phase == Phase.Called, $"{s.A}:{s.B}");
        Check("tennis referee: aces", r.Facts.AcesA == 200 && r.Facts.AcesB == 200 && r.Facts.LongestRally == 1);
        var other = new Referee(Rules());
        Check("tennis referee: and so long a match fits into a sheet", other.TryReadSheet(r.ToSheet()) && other.Score.A == 200, $"{r.ToSheet().Length} letters");
    }

    private static void Copies()
    {
        RefereeModel model = RefereeModel.At(Rules(), "AAAAAAAAAAABB");
        Referee r = model.Referee, copy = (Referee)r.Clone();
        uint before = r.Checksum();
        string sheet = r.ToSheet(), games = string.Join(",", r.Games);
        Check("tennis referee: a clone is the same", copy.Checksum() == before && copy.ToSheet() == sheet && copy.Score.Equals(r.Score));
        for (int i = 0; i < 40; i++)
        {
            Ace(copy);
            copy.Step(new RefereeEvent { Kind = Fact.Fix, Fix = FixTo.B, IsAgreed = true });
        }
        Check("tennis referee: what happens to a clone doesn't touch the first one",
            r.Checksum() == before && r.ToSheet() == sheet && string.Join(",", r.Games) == games && copy.Checksum() != before);
        copy.CopyFrom(r);
        Check("tennis referee: copied over, it is the same again", copy.ToSheet() == sheet && string.Join(",", copy.Games) == games && copy.Checksum() == before);
        Ace(r);
        Check("tennis referee: and still shares nothing", copy.ToSheet() == sheet && r.ToSheet() != sheet);
    }

    private static void SheetsAndSums()
    {
        RefereeModel model = RefereeModel.At(Rules(serve: ServeRules.Strict), "AAAAAAAAAAAABBAB");
        Referee r = model.Referee;
        Ace(r);
        string good = r.ToSheet();
        Check("tennis referee: a sheet has nothing in it that another text can't take", good.All(c => c is ',' or '.' || (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z')), good);
        var reader = new Referee(Rules(PlayMode.Free));
        Ace(reader);
        string own = reader.ToSheet();
        int taken = 0;
        var changed = new List<string> { null, "", ",", "r1", good + ",", good + " ", "r2" + good.Substring(2), good.Substring(1), good.Substring(0, good.Length - 1), new string(',', 27) };
        for (int i = 0; i < good.Length; i++)
        {
            foreach (char c in "0159af,.-")
            {
                if (good[i] != c)
                {
                    changed.Add(good.Substring(0, i) + c + good.Substring(i + 1));
                }
            }
        }
        foreach (string text in changed)
        {
            taken += reader.TryReadSheet(text) ? 1 : 0;
        }
        Check("tennis referee: no sheet with one wrong letter is taken", taken == 0, $"{taken} of {changed.Count}");
        Check("tennis referee: and nothing is changed by them", reader.ToSheet() == own);
        Check("tennis referee: the right one is", reader.TryReadSheet(good) && reader.ToSheet() == good && reader.Rules.Serve == ServeRules.Strict && reader.LastCall.Why == 1);

        // Each of these must be seen by the friend's PC.
        var sums = new HashSet<uint>();
        int count = 0;
        void Sum(IReferee one)
        {
            count++;
            sums.Add(one.Checksum());
        }
        foreach (ServeRules serve in new[] { ServeRules.Easy, ServeRules.Normal, ServeRules.Strict })
        {
            foreach (byte bestOf in new byte[] { 1, 3, 5, 7 })
            {
                IReferee one = new Referee(Rules(serve: serve, bestOf: bestOf));
                Sum(one);
                one.Step(Event(Fact.Pause, Side.A, 43));
                Sum(one);
                one.Step(Event(Fact.Pause, Side.B, 43));
                Sum(one);
                one.Step(Event(Fact.Pause, Side.B, 40));
                Sum(one);
                one.Step(Event(Fact.Stop));
                Sum(one);
                one = new Referee(Rules(serve: serve, bestOf: bestOf));
                for (int i = 0; i < 10; i++)
                {
                    Ace(one);
                    Sum(one);
                }
            }
        }
        Check("tennis referee: states that differ have other checksums", sums.Count == count && sums.All(sum => sum < 1 << 24), $"{sums.Count} of {count}");
    }

    private static void Board()
    {
        var r = new Referee(Rules());
        Call point = Ace(r);
        Check("tennis referee: the call stays on the board until the next serve", point.Equals(r.LastCall) && point.Verdict == Verdict.Point && point.For == Side.A && point.Why == 1);
        r.Step(Event(Fact.Next));
        Check("tennis referee: also when the next player may serve", r.LastCall.Why == 1);
        r.Step(Event(Fact.Pause, Side.B, 42));
        Check("tennis referee: a pause between rallies is on the board, too", r.Phase == Phase.Paused && r.LastCall.Verdict == Verdict.None && r.LastCall.For == Side.B
            && Referee.Text(r.LastCall.Why) == "Pause: away from the table");
        r.Step(Event(Fact.Clear, Side.B, 42));
        r.Step(Event(Fact.Ready, Side.A));
        r.Step(Event(Fact.Ready, Side.B));
        Check("tennis referee: and leaves it when it is over", r.Phase == Phase.Hold && r.LastCall.Why == 0);
        r.Step(Event(Fact.Toss, Side.A));
        Call again = r.Step(Event(Fact.Hit, Side.A, 15));
        Check("tennis referee: a wrong serve is on the board while the next one is held", again.Verdict == Verdict.Again && r.Phase == Phase.Hold && r.LastCall.Why == 15);
        r.Step(Event(Fact.Toss, Side.A));
        Check("tennis referee: and off with the toss", r.LastCall.Verdict == Verdict.None && r.LastCall.Why == 0);
        r.Step(Event(Fact.Hit, Side.A));
        r.Step(Event(Fact.Court, Side.A));
        Call no = r.Step(Event(Fact.Pause, Side.B, 44));
        Check("tennis referee: a time-out in a rally is refused and changes nothing", no.Verdict == Verdict.NotNow && no.For == Side.B && r.Phase == Phase.Cross && r.LastCall.Verdict == Verdict.None);
        Check("tennis referee: turn and word", r.Turn == Side.B && r.Word == Side.B && r.LastHitter == Side.A);
        r.Step(Event(Fact.Past, Side.B));
        Check("tennis referee: outside of a rally it is nobody's turn", r.Turn == Side.None && r.Word == Side.B && r.Score.Server == Side.B && r.LastHitter == Side.A);

        byte[] reasons = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 30, 31, 32, 33, 40, 41, 42, 43, 44, 45, 46 };
        Check("tennis referee: there are words for every reason, and other ones for each",
            reasons.All(reason => Referee.Text(reason).Length > 0) && reasons.Select(Referee.Text).Distinct().Count() == reasons.Length && Referee.Text(0) == "" && Referee.Text(200) == "");
    }

    private static void BothSidesOfTheMachine()
    {
        foreach (Side machine in new[] { Side.A, Side.B })
        {
            Side me = Sides.Other(machine);
            var r = new Referee(Rules(PlayMode.Machine));
            r.Step(Event(Fact.Feed, machine));
            r.Step(Event(Fact.Court, me));
            bool isMine = r.Turn == me && r.Phase == Phase.In;
            r.Step(Event(Fact.Hit, me));
            Call good = r.Step(Event(Fact.Court, machine));
            r.Step(Event(Fact.Feed, machine));
            r.Step(Event(Fact.Court, me));
            Call missed = r.Step(Event(Fact.Court, me));
            Check($"tennis referee: the ball machine stands at {machine}'s end", isMine && good.Verdict == Verdict.Good && good.For == me
                && missed.Verdict == Verdict.RallyOver && Referee.Text(missed.Why) == "Missed");
        }
    }

    private static void Odd()
    {
        var r = new Referee(new MatchRules { Mode = (PlayMode)9, Serve = (ServeRules)3, BestOf = 0 });
        for (int i = 0; i < 11; i++) // A serves, and every other two B: win them all for A.
        {
            Ace(r);
            r.Step(new RefereeEvent { Kind = Fact.Fix, Who = Side.B, Fix = FixTo.A });
        }
        r.Step(Event(Fact.Next));
        Check("tennis referee: rules that make no sense still give a match that ends", r.Phase == Phase.Over && r.Score.Winner == Side.A && r.Word == Side.B, $"{r.Phase} {string.Join(",", r.Games)}");

        // A ball that is out has no bounce to be early for, so an empty time must not make it a good stroke.
        r = new Referee(Rules());
        Side x = Side.A, y = Side.B;
        foreach (RefereeEvent e in new[] { Event(Fact.Toss, x), Event(Fact.Hit, x), Event(Fact.Court, x), Event(Fact.Court, y), Event(Fact.Hit, y) })
        {
            r.Step(e);
        }
        Call call = r.Step(Event(Fact.Hit, x));
        Check("tennis referee: striking a ball that is out already wins the point", call.For == x && call.Why == 3, $"{call.Verdict} {call.For} {call.Why}");

        r = new Referee(Rules(PlayMode.Free));
        r.Step(Event(Fact.Toss, x));
        r.Step(Event(Fact.Floor, x));
        call = r.Step(new RefereeEvent { Kind = Fact.Fix, Who = y, Fix = FixTo.A });
        Check("tennis referee: there is no wrong call without a score", call.Verdict == Verdict.NotNow && r.Score.A == 0 && r.Phase == Phase.Hold);

        r = new Referee(Rules());
        r.Step(Event(Fact.Pause, x, 0));
        r.Step(Event(Fact.Pause, y, 255));
        r.Step(Event(Fact.Clear, x, 0));
        r.Step(Event(Fact.Ready, x));
        r.Step(Event(Fact.Ready, y));
        bool isPaused = r.Phase == Phase.Paused;
        r.Step(Event(Fact.Clear, y, 255));
        Check("tennis referee: a pause for a reason that isn't known can be left again", isPaused && r.Phase == Phase.Hold);
    }

    private static void NoGarbage()
    {
        AppDomain.MonitoringIsEnabled = true;
        var truth = new Referee(Rules(bestOf: 7));
        var preview = new Referee(truth.Rules);
        Ace(truth);
        ScoreNow score = default;
        uint sum = 0;
        long before = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
        for (int i = 0; i < 20000; i++)
        {
            Ace(truth);
            preview.CopyFrom(truth);
            preview.Step(Event(Fact.Next));
            score = preview.Score;
            sum ^= preview.Checksum();
            truth.Step(new RefereeEvent { Kind = Fact.Fix, Fix = FixTo.Let, IsAgreed = true }); // Or the list of points grows and grows.
        }
        long used = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before;
        Check("tennis referee: no garbage in play", used < 100000 && score.A + score.B > 0, $"{used} bytes in 20,000 points, {sum:x6}");
    }
}
