using System;
using System.Collections.Generic;
using System.Globalization;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other tests have one, too.

/// <summary>
/// An event as design_rules.py has it. There the referee is told how high the toss was and where the ball was struck. Here
/// Serve judges that first, and the referee only gets the reason.
/// </summary>
internal sealed class Happening
{
    public string Kind = "", How = "";
    public Side Who;
    public double Rise = 20, Lean, Rising = -1, Over = -20, Below = -20, Kmh;
    public double Early = 999;
    public bool WouldLand, IsAgreed, GoesOver = true;
    public byte Why;

    public Happening()
    {
    }

    public Happening(string kind, Side who = Side.None)
    {
        Kind = kind;
        Who = who;
    }
}

/// <summary>Our referee, fed with the events of the model in Python, and what the model wants to know of it.</summary>
internal sealed class RefereeModel
{
    public Referee Referee;
    private double _rise, _lean;

    public RefereeModel(MatchRules rules) => Referee = new Referee(rules);

    public static MatchRules RulesOf(string text)
    {
        int[] n = Array.ConvertAll(text.Trim().Split(' '), int.Parse);
        return new MatchRules { Mode = (PlayMode)n[0], Serve = (ServeRules)n[1], BestOf = (byte)n[2], ChangeEnds = n[3] == 1, First = (Side)n[4] };
    }

    public RefereeEvent Told(Happening h)
    {
        var e = new RefereeEvent { Who = h.Who, Why = h.Why, Kmh = (int)Math.Round(h.Kmh), IsAgreed = h.IsAgreed };
        ServeRules serve = Referee.Rules.Serve;
        switch (h.Kind)
        {
            case "toss":
                e.Kind = Fact.Toss;
                break;
            case "hit":
            case "catch":
                e.Kind = h.Kind == "hit" ? Fact.Hit : Fact.Catch;
                e.IsOverTable = h.Over is not (0 or -20);
                e.WouldLand = h.WouldLand || h.Early < 999;
                e.EarlyMs = h.Early;
                e.GoesOver = h.GoesOver;
                if (h.Kind == "hit" && Referee.Phase == Phase.Toss && Referee.Rules.Mode == PlayMode.Match)
                {
                    e.Why = Serve.Judge(serve, _rise, _lean, h.Rising, h.Over, h.Below);
                }
                break;
            case "court": e.Kind = Fact.Court; break;
            case "net": e.Kind = Fact.Net; break;
            case "side": e.Kind = Fact.TableSide; break;
            case "floor" or "dead" or "ship": e.Kind = Fact.Floor; break;
            case "past": e.Kind = Fact.Past; break;
            case "feed": e.Kind = Fact.Feed; break;
            case "excuse": e.Kind = Fact.Excuse; break;
            case "next": e.Kind = Fact.Next; break;
            case "ready": e.Kind = Fact.Ready; break;
            case "unready": e.Kind = Fact.Unready; break;
            case "pause": e.Kind = Fact.Pause; break;
            case "clear": e.Kind = Fact.Clear; break;
            case "stop": e.Kind = Fact.Stop; break;
            case "takeball": e.Kind = Fact.TakeBall; break;
            case "fix":
                e.Kind = Fact.Fix;
                e.Fix = h.How == "let" ? FixTo.Let : h.How == "A" ? FixTo.A : h.How == "B" ? FixTo.B : FixTo.OneMoreBack;
                break;
            default: throw new ArgumentException(h.Kind);
        }
        if (Referee.Phase == Phase.Toss && e.Kind is Fact.Court or Fact.Net or Fact.TableSide or Fact.Floor or Fact.Catch)
        {
            e.Why = (byte)(serve == ServeRules.Strict && _rise >= 5 ? 14 : 20);
        }
        return e;
    }

    public Call Step(Happening h)
    {
        bool wasHeld = Referee.Phase == Phase.Hold;
        Call call = Referee.Step(Told(h));
        if (wasHeld && Referee.Phase == Phase.Toss)
        {
            _rise = h.Rise;
            _lean = h.Lean;
        }
        return call;
    }

    /// <summary>A match with these points, "AABA". Each is a let that both agree to give to somebody, so nothing else is counted.</summary>
    public static RefereeModel At(MatchRules rules, string points)
    {
        var model = new RefereeModel(rules);
        foreach (char point in points)
        {
            Side server = model.Referee.Score.Server;
            model.Step(new Happening("toss", server));
            model.Step(new Happening("hit", server));
            model.Step(new Happening("court", server));
            model.Step(new Happening("net"));
            model.Step(new Happening("court", Sides.Other(server)));
            model.Step(new Happening("fix", Side.A) { How = point.ToString(), IsAgreed = true });
            model.Step(new Happening("next"));
            model.Step(new Happening("ready", Side.A));
            model.Step(new Happening("ready", Side.B));
        }
        return model;
    }

    // ---------- The words of the test cases ----------

    public static IEnumerable<Happening> Parse(string text)
    {
        foreach (string part in text.Split(';'))
        {
            string[] w = part.Trim().Split(' ');
            var h = new Happening(w[0]) { Who = w.Length > 1 ? SideOf(w[1]) : Side.None };
            switch (w[0])
            {
                case "-": continue;
                case "toss":
                    h.Who = SideOf(w[w.Length - 1]);
                    h.Rise = w.Length > 1 && char.IsDigit(w[1][0]) ? Number(w[1]) : 20;
                    break;
                case "on": h.Kind = "court"; break;
                case "take": h.Kind = "takeball"; break;
                case "both":
                    yield return new Happening("ready", Side.A);
                    h = new Happening("ready", Side.B);
                    break;
                case "pause" or "clear" or "excuse": h.Why = Reason(w[2]); break;
                case "fix":
                    h.How = w[1];
                    h.Who = SideOf(w[2]);
                    h.IsAgreed = w.Length > 3;
                    break;
                case "A" or "B":
                    h.Kind = w[1] == "hits" ? "hit" : "catch";
                    h.Who = SideOf(w[0]);
                    for (int i = 2; i < w.Length; i++)
                    {
                        switch (w[i])
                        {
                            case "over-table": h.Over = 1; break;
                            case "would-land": h.WouldLand = true; break;
                            case "rising": h.Rising = 1; break;
                            case "short": h.GoesOver = false; break;
                            case "inside": h.Over = Number(w[++i]); break;
                            case "below": h.Below = Number(w[++i]); break;
                            case "early": h.Early = Number(w[++i]); break;
                            case "kmh": h.Kmh = Number(w[++i]); break;
                            default: throw new ArgumentException(part);
                        }
                    }
                    break;
            }
            yield return h;
        }
    }

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    public static Side SideOf(string name) => name == "A" ? Side.A : name == "B" ? Side.B : Side.None;

    public static byte Reason(string name) => name switch
    {
        "tracking" => 32, "lag" => 33, "headset" => 40, "left" => 41, "away" => 42, "ship" => 43, "time-out" => 44,
        _ => throw new ArgumentException(name),
    };

    // ---------- Random play, with the same draws as in Python ----------

    /// <summary>events_for: something that can happen now, or null.</summary>
    public Happening Likely(PyRandom rnd)
    {
        Side server = Referee.Score.Server, x = Referee.LastHitter, y = Sides.Other(x);
        Happening Court(Side who) => new("court", who);
        Happening Hit(double kmh) => new("hit", y) { Kmh = Math.Round(kmh) };
        var over = new Happening("hit", y) { Over = 1 };
        var floor = new Happening("floor");
        var net = new Happening("net");
        var past = new Happening("past", y);
        switch (Referee.Phase)
        {
            case Phase.Hold: return new Happening("toss", server) { Rise = rnd.Of(4, 12, 20, 25), Lean = rnd.Of(0, 5, 30) };
            case Phase.Called: return new Happening("next");
            case Phase.Toss:
                var serve = new Happening("hit", server) { Kmh = 20 };
                return rnd.Of(serve, serve, serve, serve, serve, serve, floor, new Happening("catch", server));
            case Phase.Served:
                return rnd.Of(Court(x), Court(x), Court(x), Court(x), Court(x), Court(x), Court(x), Court(x), Court(x), Court(y), net, floor, past);
            case Phase.Cross:
                return rnd.Of(Court(y), Court(y), Court(y), Court(y), Court(y), Court(y), Court(y), Court(y), Court(y), Court(y), Court(y), Court(y),
                    net, net, Court(x), floor, over);
            case Phase.In:
                Happening back = Hit(rnd.Between(10, 120));
                return rnd.Of(back, back, back, back, back, back, Court(y), floor, new Happening("excuse", y) { Why = 32 }, Court(x));
            case Phase.Fly:
                return rnd.Of(Court(y), Court(y), Court(y), Court(y), Court(y), Court(y), Court(y), Court(y), Court(y), net, new Happening("side"), floor,
                    past, Court(x), Hit(0), over);
            default: return null;
        }
    }

    /// <summary>anything: any event at any moment, whether it makes sense or not.</summary>
    public Happening Anything(PyRandom rnd)
    {
        PlayMode mode = Referee.Rules.Mode;
        if (mode == PlayMode.Match && rnd.Double() < .8 && Likely(rnd) is { } likely)
        {
            return likely;
        }
        Side who = rnd.Of(Side.A, Side.B);
        byte Pause() => rnd.Of<byte>(40, 41, 42, 43, 44);
        if (Referee.Phase is Phase.Paused or Phase.Interval or Phase.Ends && rnd.Double() < .7)
        {
            return rnd.Double() < .5 ? new Happening("ready", who) : new Happening("clear", who) { Why = Pause() };
        }
        int n = rnd.Below(100);
        if (n < 12)
        {
            return new Happening("toss", who) { Rise = rnd.Of(1, 4, 12, 25), Lean = rnd.Of(0, 30, 60) };
        }
        if (n < 34)
        {
            var hit = new Happening("hit", who)
            {
                Kmh = rnd.Below(200), GoesOver = rnd.Double() < .7, Over = rnd.Double() < .4 ? 1 : 0, WouldLand = rnd.Double() < .4,
            };
            double early = rnd.Of(999.0, 3, 15, 16, 90);
            hit.Early = hit.WouldLand ? early : 999;
            return hit;
        }
        if (n < 38)
        {
            return new Happening("catch", who) { Over = rnd.Double() < .5 ? 1 : 0, WouldLand = rnd.Double() < .5 };
        }
        if (n < 98 && n >= 97)
        {
            return rnd.Double() < .03 ? new Happening("stop") : new Happening(mode == PlayMode.Machine ? "feed" : "dead");
        }
        return n < 62 ? new Happening("court", who)
            : n < 66 ? new Happening("net")
            : n < 69 ? new Happening("side")
            : n < 73 ? new Happening("floor", rnd.Of(Side.None, Side.A, Side.B))
            : n < 76 ? new Happening("past", who)
            : n < 79 ? new Happening("excuse", who) { Why = rnd.Of<byte>(32, 33) }
            : n < 84 ? new Happening("next")
            : n < 86 ? new Happening("ready", who)
            : n < 88 ? new Happening("unready", who)
            : n < 90 ? new Happening("pause", who) { Why = Pause() }
            : n < 91 ? new Happening("clear", who) { Why = Pause() }
            : n < 95 ? mode != PlayMode.Match ? new Happening("feed")
                : new Happening("fix", who) { How = rnd.Of("A", "B", "let", "back"), IsAgreed = rnd.Double() < .5 }
            : n < 97 ? new Happening("takeball", who)
            : new Happening(mode == PlayMode.Machine ? "feed" : "dead");
    }

    /// <summary>look: a sum over everything that can be seen of the state.</summary>
    public uint Mix(uint hash, Call call)
    {
        void Add(int value) => hash = (hash ^ (uint)value) * 16777619;
        ScoreNow score = Referee.Score;
        MatchFacts facts = Referee.Facts;
        Add((int)Referee.Phase);
        Add(score.A);
        Add(score.B);
        Add(score.GamesA);
        Add(score.GamesB);
        Add((int)score.Server);
        Add((int)score.Winner);
        Add(score.AreEndsChanged ? 1 : 0);
        Add(score.IsOver ? 1 : 0);
        Add(Referee.AreEndsChanged ? 1 : 0);
        Add((int)Referee.LastHitter);
        Add(Referee.Strokes);
        Add(Referee.IsSecondServe ? 1 : 0);
        Add((int)Referee.Word);
        Add(facts.LongestRally);
        Add(facts.FastestKmh);
        Add((int)facts.FastestBy);
        Add(facts.AcesA);
        Add(facts.AcesB);
        Add((int)call.Verdict);
        Add((int)call.For);
        Add(call.Why);
        return hash;
    }
}
