using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// data/cases.json: how a match stands, what happens, and what has to come out. The words in it are those of the model that
/// the rules were worked out with. Here they become the numbers of the plugin: seconds become tenths, pockets begin at 0.
/// </summary>
internal static class PoolCases
{
    internal const string Codes = "scratch 1 cue-off 2 wrong-ball 3 nothing-hit 4 no-rail 5 ball-off 6 behind-line 7 jumped 8 double-hit 9 push 10 touched 11 " +
        "moved 12 their-ball 13 time 14 wrong-pot 15 two-balls 16 reds-twice 17 behind-free 18 behind-colour 19 agreed-foul 21 illegal-break 30 " +
        "breaking-foul 31 eight-break 32 black-break 33 eight-early 34 eight-foul 35 eight-pocket 36 eight-off 37 black-early 38 black-foul 39 two-fouls 40 " +
        "three-fouls 41 miss-called 42 warning 43 three-misses 44 free-ball 45 free-shot 46 touching 47 their-pot 48 potted 50 miss 51 fluke 52 safety 53 " +
        "push-out 54 group-low 55 group-high 56 on-last 57 spotted 58 rack-14 59 rack-15 60 respot-black 61 draw 63 life-lost 64 life-won 65 time-set 66 " +
        "push-hint 67 double-hint 68 warning-anywhere 69 rack-won 70 match-won 71 conceded 72 stalemate 73 corrected 80 not-now 81 needs-consent 82 nothing-to-change 83";

    private static readonly string[] Games = { "8ball", "9ball", "10ball", "straight", "blackball", "snooker", "killer", "speed" };
    private static readonly string[] Choices = { "play", "again", "back", "rerack-me", "rerack-you", "anywhere" };
    internal static readonly string[] Colours = { "yellow", "green", "brown", "blue", "pink", "black" };
    private static readonly string[] CodeWords = MakeCodes();

    private static string[] MakeCodes()
    {
        string[] parts = Codes.Split(' '), words = new string[256];
        for (int i = 0; i < parts.Length; i += 2)
        {
            words[int.Parse(parts[i + 1])] = parts[i];
        }
        return words;
    }

    internal static string Word(byte code) => CodeWords[code] ?? "?" + code;

    internal static List<Dictionary<string, object>> All()
    {
        using var reader = PoolTests.Data("cases.json");
        var file = (Dictionary<string, object>)new Json(reader.ReadToEnd()).Value();
        return ((List<object>)file["cases"]).Cast<Dictionary<string, object>>().ToList();
    }

    internal static bool TryGame(string name, out PoolGame game)
    {
        int at = Array.IndexOf(Games, name);
        game = (PoolGame)Math.Max(0, at);
        return at >= 0;
    }

    // ---------- Reading ----------

    internal static List<object> List(this Dictionary<string, object> from, string key) => from.TryGetValue(key, out object value) ? value as List<object> : null;

    internal static Dictionary<string, object> Part(this Dictionary<string, object> from, string key) =>
        from.TryGetValue(key, out object value) ? value as Dictionary<string, object> ?? new() : new();

    internal static int Int(this Dictionary<string, object> from, string key, int otherwise) =>
        from.TryGetValue(key, out object value) && value is double number ? (int)number : otherwise;

    internal static uint Bits(List<object> balls) => balls == null ? 0 : balls.Aggregate(0u, (all, ball) => all | 1u << (int)(double)ball);

    internal static Side SideOf(object word) => word as string == "A" ? Side.A : word as string == "B" ? Side.B : Side.None;

    private static PoolReferee.Pair Two(List<object> two, int times = 1) =>
        new((int)Math.Round((two[0] as double? ?? -1.0 / times) * times), (int)Math.Round((two[1] as double? ?? -1.0 / times) * times));

    internal static PoolRules RulesOf(PoolGame game, Dictionary<string, object> from)
    {
        PoolReferee.Pair Pair(string key, int otherwise) => from.List(key) is { } list ? Two(list) : new PoolReferee.Pair(otherwise, otherwise);
        bool Is(string key, bool otherwise) => from.TryGetValue(key, out object value) ? (bool)value : otherwise;
        PoolReferee.Pair race = Pair("race", 3), start = Pair("start", 0), target = Pair("target", 50), lives = Pair("lives", 3);
        string order = from.TryGetValue("order", out object o) ? (string)o : "alternate", miss = from.TryGetValue("miss", out object m) ? (string)m : "fair";
        return new PoolRules
        {
            Game = game, Table = TablePlan.Usual(game), Cloth = ClothSpeed.Normal,
            Calls = from.TryGetValue("calls", out object c) && (string)c == "off" ? CallRule.Off : CallRule.Obvious,
            Order = order == "winner" ? BreakOrder.Winner : order == "loser" ? BreakOrder.Loser : BreakOrder.InTurn,
            Miss = miss == "off" ? MissRule.Off : miss == "full" ? MissRule.Full : MissRule.Fair,
            RaceA = (byte)race.A, RaceB = (byte)race.B, StartA = (byte)start.A, StartB = (byte)start.B, TargetA = (byte)target.A, TargetB = (byte)target.B,
            LivesA = (byte)lives.A, LivesB = (byte)lives.B, Reds = (byte)from.Int("reds", 15), IsLineAfterFoul = from.TryGetValue("hand", out object h)
                && (string)h == "line",
            HasThreeFouls = Is("three_fouls", true), HasThreeBall = Is("three_ball", false), HasExtraLife = Is("extra_life", true),
            IsStrict = Is("strict", true), // The model knows double hits and pushes only as fouls.
        };
    }

    /// <summary>A match that stands as the case says: in the middle of a rack, player A at the table.</summary>
    internal static PoolReferee MatchOf(PoolGame game, PoolRules rules, Dictionary<string, object> state)
    {
        var match = new PoolReferee(in rules, state.TryGetValue("breaker", out object breaker) ? SideOf(breaker) : Side.A);
        ref PoolReferee.Stand s = ref match.Standing;
        s.Phase = PoolPhase.Shot;
        s.Hand = CueBallHand.No;
        s.Turn = Side.A;
        foreach (KeyValuePair<string, object> pair in state)
        {
            object value = pair.Value;
            switch (pair.Key)
            {
                case "breaker": break;
                case "phase":
                    s.Phase = (string)value == "break" ? PoolPhase.Break : throw new FormatException((string)value);
                    s.Hand = CueBallHand.Line;
                    break;
                case "turn": s.Turn = SideOf(value); break;
                case "hand": s.Hand = HandOf((string)value); break;
                case "left": s.Left = Bits((List<object>)value); break;
                case "group": s.Group = value == null ? BallGroup.None : (string)value == "low" ? BallGroup.Low : BallGroup.High; break;
                case "on": s.On = value as string == "red" ? (byte)0 : value as string == "colour" ? (byte)1 : (byte)(double)value; break;
                case "run": s.Run = (int)(double)value; break;
                case "misses": s.Misses = (int)(double)value; break;
                case "warned": s.IsWarned = (bool)value; break;
                case "push": s.MayPush = (bool)value; break;
                case "free": s.IsFree = (bool)value; break;
                case "tie": s.IsTie = (bool)value; break;
                case "points": s.Points = Two((List<object>)value); break;
                case "racks": s.Racks = Two((List<object>)value); break;
                case "fouls": s.Fouls = Two((List<object>)value); break;
                case "lives": s.Lives = Two((List<object>)value); break;
                case "times": s.Times = Two((List<object>)value, 10); break;
                case "penalties": s.Penalties = Two((List<object>)value, 10); break;
                default: throw new FormatException(pair.Key);
            }
        }
        return match;
    }

    private static CueBallHand HandOf(string word) => word switch
    {
        "no" => CueBallHand.No, "line" => CueBallHand.Line, "any" => CueBallHand.Anywhere, "opt" => CueBallHand.Optional, _ => throw new FormatException(word),
    };

    internal static PoolAct ActOf(Dictionary<string, object> from)
    {
        PoolAct act = default;
        if (from.ContainsKey("shot"))
        {
            act.Kind = PoolActKind.Shot;
            act.Facts = FactsOf(from);
        }
        else if (from.TryGetValue("choose", out object choice))
        {
            act.Kind = PoolActKind.Choose;
            act.Choice = (PoolChoice)(1 << Array.IndexOf(Choices, (string)choice));
        }
        else if (from.TryGetValue("lot", out object who))
        {
            act.Kind = PoolActKind.Lot;
            act.Who = SideOf(who);
        }
        else if (from.TryGetValue("concede", out who))
        {
            act.Kind = PoolActKind.GiveUp;
            act.Who = SideOf(who);
        }
        else if (from.TryGetValue("fix", out object fix))
        {
            act.Kind = PoolActKind.Fix;
            act.Fix = (string)fix == "good" ? PoolFix.WasGood : (string)fix == "foul" ? PoolFix.WasFoul : PoolFix.PlayAgain;
            act.Who = SideOf(from["by"]);
            act.IsAgreed = from.TryGetValue("agreed", out object agreed) && (bool)agreed;
        }
        else
        {
            act.Kind = from.ContainsKey("next") ? PoolActKind.Next : from.ContainsKey("stalemate") ? PoolActKind.Stalemate : throw new FormatException();
        }
        return act;
    }

    // ---------- What happened, as facts ----------

    private static PoolFacts FactsOf(Dictionary<string, object> from)
    {
        PoolFacts f = FactsOf(((List<object>)from["shot"]).Cast<string>());
        Dictionary<string, object> call = from.Part("call"), before = from.Part("before"), after = from.Part("after");
        f.CalledBall = (byte)call.Int("ball", 0);
        f.CalledPocket = (byte)(call.Int("pocket", 8) - 1);
        f.IsSafety = call.ContainsKey("safety");
        f.IsPushOut = call.ContainsKey("push");
        f.Aim = (byte)from.Int("aim", 0);
        f.SightBefore = (byte)before.Int("sight", 3);
        f.TouchingBefore = Bits(before.List("touching"));
        f.SightAfter = (byte)after.Int("sight", 3);
        f.TouchingAfter = Bits(after.List("touching"));
        f.HiddenBy = (byte)after.Int("by", 0);
        f.Clock = (ushort)(10 * after.Int("clock", 0));
        foreach (object spot in after.List("occupied") ?? new())
        {
            f.TakenSpots |= (byte)(1 << Array.IndexOf(Colours, (string)spot));
        }
        NearRack Near(string key) => !after.TryGetValue(key, out object word) ? NearRack.Free : (string)word switch
        {
            "free" => NearRack.Free, "rack" => NearRack.InTheRack, "kitchen" => NearRack.BehindTheLine, "head" => NearRack.OnHeadSpot, "potted" => NearRack.Potted,
            _ => throw new FormatException((string)word),
        };
        f.LastBallAt = Near("ball");
        f.CueBallAt = Near("cue");
        return f;
    }

    /// <summary>From the events of a shot in their order. The same as ShotLog does with the physics, on its own.</summary>
    internal static PoolFacts FactsOf(IEnumerable<string> events)
    {
        PoolFacts f = default;
        f.CalledPocket = 7;
        f.SightBefore = f.SightAfter = 3;
        uint clean = 0;
        int cueRails = 0, since = 0;
        foreach (string text in events)
        {
            string[] words = text.Split(' ');
            int a = words.Length > 1 ? int.Parse(words[1]) : 0, b = words.Length > 2 && int.TryParse(words[2], out int second) ? second : -1;
            uint one = 1u << a, two = b >= 0 ? 1u << b : 0;
            switch (words[0])
            {
                case "hit" when b > 0 && a != 0:
                    clean &= ~(one | two);
                    break;
                case "hit":
                case "both":
                    uint touched = (one | two) & ~1u;
                    if (f.First == 0)
                    {
                        f.First = touched;
                        f.IsBehindLine = words[words.Length - 1] == "line";
                        clean = words[0] == "hit" && cueRails == 0 ? touched : 0;
                    }
                    else
                    {
                        since++;
                        clean &= ~touched;
                    }
                    break;
                case "rail":
                case "jaw":
                    f.HasAnyRail = true;
                    f.HasRailAfter |= f.First != 0;
                    if (a == 0)
                    {
                        cueRails++;
                        since += f.First != 0 ? 1 : 0;
                        f.CueRailsAfter += (byte)(f.First != 0 ? 1 : 0);
                    }
                    else
                    {
                        f.Driven |= one;
                        clean &= words[0] == "rail" ? ~one : ~0u;
                    }
                    break;
                case "pot":
                case "off":
                    bool isPot = words[0] == "pot";
                    f.HasAnyRail = true;
                    f.HasRailAfter |= f.First != 0 || a != 0;
                    if (isPot)
                    {
                        f.SetPocket(a, b - 1);
                    }
                    if (a == 0)
                    {
                        f.IsCueBallPotted |= isPot;
                        f.IsCueBallOff |= !isPot;
                        f.CueRailsAfter += (byte)(f.First != 0 ? 1 : 0);
                        break;
                    }
                    f.Driven |= one;
                    f.Potted |= isPot ? one : 0;
                    f.Off |= isPot ? 0 : one;
                    f.Plain |= isPot ? clean & one : 0;
                    break;
                case "over": f.Over |= one; break;
                case "jump":
                    f.Jumped |= one;
                    f.JumpedEarly |= f.First == 0 || (f.First == one && since == 0) ? one : 0;
                    break;
                case "double": f.IsDouble = true; break;
                case "push": f.IsPush = true; break;
                case "touch": f.Touched |= one; break;
                case "moved": f.Moved |= one; break;
                case "time": f.IsLate = true; break;
                default: throw new FormatException(text);
            }
        }
        return f;
    }

    // ---------- What came out, in the same words ----------

    /// <summary>The part of the match that a case can ask for, written like in the file.</summary>
    internal static string Show(PoolReferee match, string key)
    {
        PoolReferee.Stand s = match.Standing;
        static string Pair(PoolReferee.Pair pair, double times = 1) => "[" + One(pair.A, times) + "," + One(pair.B, times) + "]";
        static string One(int value, double times) => times > 1 && value < 0 ? "null" : (value / times).ToString(CultureInfo.InvariantCulture);
        static string Who(Side side) => side == Side.None ? "null" : "\"" + side + "\"";
        return key switch
        {
            "say" => "[" + string.Join(",", match.Say.Select(code => "\"" + Word(code) + "\"")) + "]",
            "turn" => Who(s.Turn),
            "breaker" => Who(s.Breaker),
            "winner" => Who(s.Winner),
            "phase" => "\"" + s.Phase.ToString().ToLowerInvariant() + "\"",
            "hand" => s.Hand switch { CueBallHand.No => "\"no\"", CueBallHand.Line => "\"line\"", CueBallHand.Optional => "\"opt\"", _ => "\"any\"" },
            "left" => "[" + string.Join(",", Enumerable.Range(1, 21).Where(ball => PoolBalls.Has(s.Left, ball))) + "]",
            "group" => s.Group == BallGroup.None ? "null" : "\"" + s.Group.ToString().ToLowerInvariant() + "\"",
            "on" => s.On == 0 ? "\"red\"" : s.On == 1 ? "\"colour\"" : s.On.ToString(),
            "options" => "[" + string.Join(",", Enumerable.Range(0, 6).Where(i => ((int)s.Choices >> i & 1) != 0).Select(i => "\"" + Choices[i] + "\"")) + "]",
            "points" => Pair(s.Points),
            "racks" => Pair(s.Racks),
            "fouls" => Pair(s.Fouls),
            "lives" => Pair(s.Lives),
            "times" => Pair(s.Times, 10),
            "penalties" => Pair(s.Penalties, 10),
            "warned" => s.IsWarned ? "true" : "false",
            "push" => s.MayPush ? "true" : "false",
            "free" => s.IsFree ? "true" : "false",
            "tie" => s.IsTie ? "true" : "false",
            "misses" => s.Misses.ToString(),
            "run" => s.Run.ToString(),
            "rack" => match.Rack switch { PoolRackWish.Full => "15", PoolRackWish.Fourteen => "14", PoolRackWish.BallsBack => "\"back\"", _ => "null" },
            "spot" => "[" + string.Join(",", match.Spots.Select(spot => "[" + spot.Ball + ",\"" + SpotWord(spot) + "\"]")) + "]",
            _ => throw new FormatException(key),
        };
    }

    private static string SpotWord(PoolSpotting spot) => spot.Spot == PoolSpot.NearOwn
        ? "near " + Colours[spot.Ball - PoolBalls.Yellow] : spot.Spot.ToString().ToLowerInvariant();

    internal static string Show(object value) => value switch
    {
        null => "null",
        bool flag => flag ? "true" : "false",
        double number => number.ToString(CultureInfo.InvariantCulture),
        string text => "\"" + text + "\"",
        List<object> list => "[" + string.Join(",", list.Select(Show)) + "]",
        _ => throw new FormatException(value.GetType().Name),
    };

    /// <summary>As much JSON as the file needs.</summary>
    private sealed class Json
    {
        private readonly string _text;
        private int _at;

        public Json(string text)
        {
            _text = text;
        }

        private char Next()
        {
            while (char.IsWhiteSpace(_text[_at]) || _text[_at] == ',' || _text[_at] == ':')
            {
                _at++;
            }
            return _text[_at];
        }

        public object Value()
        {
            switch (Next())
            {
                case '{':
                    var map = new Dictionary<string, object>();
                    for (_at++; Next() != '}';)
                    {
                        string key = (string)Value();
                        map[key] = Value();
                    }
                    _at++;
                    return map;
                case '[':
                    var list = new List<object>();
                    for (_at++; Next() != ']';)
                    {
                        list.Add(Value());
                    }
                    _at++;
                    return list;
                case '"':
                    var word = new StringBuilder();
                    for (_at++; _text[_at] != '"'; _at++)
                    {
                        word.Append(_text[_at] == '\\' ? _text[++_at] : _text[_at]);
                    }
                    _at++;
                    return word.ToString();
                case 't':
                    _at += 4;
                    return true;
                case 'f':
                    _at += 5;
                    return false;
                case 'n':
                    _at += 4;
                    return null;
                default:
                    int start = _at;
                    while (_at < _text.Length && "+-.0123456789eE".IndexOf(_text[_at]) >= 0)
                    {
                        _at++;
                    }
                    return double.Parse(_text.Substring(start, _at - start), CultureInfo.InvariantCulture);
            }
        }
    }
}
