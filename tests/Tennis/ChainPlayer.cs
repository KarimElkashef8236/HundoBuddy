using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other tests have one, too.

/// <summary>One of our messages as it travels: seven numbers, a type and a byte.</summary>
internal struct ChainMail
{
    public double At;
    public byte Type, Data;
    public Seven Numbers;
    public string Sheet;
}

/// <summary>
/// A PC with a chain, and a player who does with the ball whatever chance wants. What he sees of the ball is told to a
/// referee of his own, live, as TennisMatch does it with Preview. What the messages say has to come to the same.
/// </summary>
internal sealed class ChainPlayer
{
    public readonly Side Me;
    public readonly TennisChain Chain;
    public readonly IReferee Preview;
    public readonly Random Random;

    /// <summary>What Preview thinks of the last message of mine, and where the two differed.</summary>
    public Call Seen;
    public string Wrong = "";

    /// <summary>In free play: balls that bounced on before they were struck again.</summary>
    public int Bounces;

    private readonly List<RefereeEvent> _live = new();
    private readonly Flight _flight = new();

    public ChainPlayer(MatchRules rules, Side me, Random random)
    {
        Me = me;
        Random = random;
        Chain = new TennisChain(new Referee(rules), me);
        Preview = new Referee(rules);
    }

    public static MatchRules Rules(PlayMode mode, ServeRules serve, byte bestOf, Side first) =>
        new() { Mode = mode, Serve = serve, BestOf = bestOf, ChangeEnds = true, First = first };

    public static ChainLink Rule(RuleKind what, byte why = 0) => new() { Kind = LinkKind.Rule, Rule = new RuleMessage { What = what, Why = why } };

    public ChainLink Hit(HitKind kind, byte card, bool wasNotReady = false) => new()
    {
        Kind = LinkKind.Hit,
        Hit = new HitMessage
        {
            Launch = new Launch
            {
                By = Me, Kind = kind, P = new V3(Sides.Sign(Me) * 1.5, Between(-0.7, 0.7), Between(0.05, 0.4)),
                V = new V3(-Sides.Sign(Me) * Between(3, 9), Between(-1, 1), Between(0, 3)), W = new V3(Between(-50, 50), Between(-200, 200), 0),
            },
            Card = card, WasNotReady = wasNotReady, BeforeTime = Between(0.1, 1.0), Impact = 6,
        },
    };

    private double Between(double low, double high) => low + Random.NextDouble() * (high - low);

    private T Of<T>(params T[] any) => any[Random.Next(any.Length)];

    private Call Tell(RefereeEvent e) => Preview.Step(e);

    /// <summary>Something that can happen now and that only I may say. Preview has been told what it was.</summary>
    public ChainLink Next(double badServe = 0.1)
    {
        Preview.CopyFrom(Chain.Truth);
        Seen = default;
        bool isFree = Preview.Rules.Mode == PlayMode.Free;
        switch (Preview.Phase)
        {
            case Phase.Called:
                Tell(new RefereeEvent { Kind = Fact.Next });
                return Rule(RuleKind.Next);
            case Phase.Hold:
                Tell(new RefereeEvent { Kind = Fact.Toss, Who = Me });
                return !isFree && Random.NextDouble() < badServe ? BadServe() : Serve(isFree);
            default:
                return isFree ? FreeRally() : Rally();
        }
    }

    private ChainLink Serve(bool isFree)
    {
        ChainLink link = Hit(HitKind.Serve, Random.NextDouble() < 0.57 ? (byte)0 : (byte)Random.Next(1, 10), !isFree && Random.NextDouble() < 0.05);
        if (link.Hit.WasNotReady)
        {
            Tell(new RefereeEvent { Kind = Fact.Unready, Who = Sides.Other(Me) });
        }
        TellStrike(link.Hit);
        return link;
    }

    private void TellStrike(in HitMessage hit) => Tell(new RefereeEvent
    {
        Kind = Fact.Hit, Who = Me, Kmh = ChainRules.KmhOf(Codec.AsSent(hit.Launch).V), GoesOver = hit.Card is 0 or 1 or 4 or 5,
    });

    /// <summary>The toss is no good, the ball falls, or the serve breaks a rule. Which message that is depends on what it costs.</summary>
    private ChainLink BadServe()
    {
        bool isStrict = Preview.Rules.Serve == ServeRules.Strict;
        byte why = Of<byte>(15, 16, 17, 18, 19, 20, 14);
        why = why == 14 && !isStrict ? (byte)20 : why;
        Fact fact = why is 14 or 20 ? Fact.Floor : Fact.Hit;
        Seen = Tell(new RefereeEvent { Kind = fact, Who = Me, Why = why });
        return Seen.Verdict == Verdict.Again && Random.Next(2) == 0 ? Rule(RuleKind.Again, why)
            : new ChainLink { Kind = LinkKind.End, End = new EndMessage { IsTossed = true, Fact = fact, Who = Me, Breach = why } };
    }

    /// <summary>check_messages of design_rules.py: the ball does what its card says, and I strike it, too early, in time or not at all.</summary>
    private ChainLink Rally()
    {
        HitMessage last = Chain.LastHit;
        _live.Clear();
        ChainRules.CardEvents(last.Card, last.Launch.Kind == HitKind.Serve, last.Launch.By, _live);
        int strike = Random.NextDouble() < 0.08 ? Random.Next(_live.Count + 1) : -1;
        var end = new EndMessage();
        for (int i = 0; i < _live.Count && Seen.Verdict == Verdict.None; i++)
        {
            bool isStrike = i == strike;
            RefereeEvent e = !isStrike ? _live[i]
                : new RefereeEvent { Kind = Fact.Hit, Who = Me, IsOverTable = Random.NextDouble() < 0.6, WouldLand = last.Card <= 1, EarlyMs = Between(16, 300) };
            Seen = Tell(e);
            end.Passed = (byte)i;
            end.Fact = e.Kind;
            end.Who = e.Who;
            end.IsOverTable = e.IsOverTable;
            end.WouldLand = e.WouldLand;
            if (isStrike)
            {
                break;
            }
        }
        if (Seen.Verdict == Verdict.None)
        {
            if (Random.NextDouble() < 0.7)
            {
                ChainLink back = Hit(HitKind.Return, Of<byte>(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 2, 3, 4, 5, 6, 9));
                TellStrike(back.Hit);
                return back;
            }
            end.Passed = (byte)_live.Count;
            end.Excuse = Random.NextDouble() < 0.2 ? Of<byte>(32, 33) : (byte)0;
            if (end.Excuse != 0)
            {
                Tell(new RefereeEvent { Kind = Fact.Excuse, Who = Me, Why = end.Excuse });
            }
            RefereeEvent miss = Of(new RefereeEvent { Kind = Fact.Court, Who = Me }, new RefereeEvent { Kind = Fact.Floor },
                new RefereeEvent { Kind = Fact.TableSide }, new RefereeEvent { Kind = Fact.Court, Who = Sides.Other(Me) }, new RefereeEvent { Kind = Fact.Catch, Who = Me });
            Seen = Tell(miss);
            end.Fact = miss.Kind;
            end.Who = miss.Who;
        }
        return new ChainLink { Kind = LinkKind.End, End = end };
    }

    /// <summary>
    /// In free play the ball may bounce on after its card. The word stays with whoever has it until the ball lies somewhere.
    /// </summary>
    private ChainLink FreeRally()
    {
        HitMessage last = Chain.LastHit;
        ChainLink back = Hit(HitKind.Free, 0);
        back.Hit.Card = Flight.CardOf(Codec.AsSent(back.Hit.Launch), out _);
        _flight.Compute(last.Launch);
        back.Hit.BeforeTime = Math.Max(back.Hit.BeforeTime, _flight.CardTime);
        // A bounce in the very moment of the strike: what the message can say decides, and that is a quarter of a millisecond.
        Codec.TryRead(1, Codec.Pack(new HitMessage { N = 1, BeforeTime = back.Hit.BeforeTime }, 0), 0, Me, out HitMessage read);
        back.Hit.BeforeTime = read.BeforeTime;
        bool isBack = last.Card != 9 && Random.NextDouble() < 0.75;
        _live.Clear();
        ChainRules.CardEvents(last.Card, false, last.Launch.By, _live);
        for (int i = 0; isBack && i < _flight.EventCount && _flight.Event(i).Time <= back.Hit.BeforeTime; i++)
        {
            FlightEvent e = _flight.Event(i);
            isBack = e.What is not (Mark.Floor or Mark.Wall);
            if (e.What == Mark.Court && e.Time > _flight.CardTime)
            {
                _live.Add(new RefereeEvent { Kind = Fact.Court, Who = e.On });
            }
        }
        if (isBack)
        {
            Bounces += Math.Max(0, _live.Count - 2);
            _live.ForEach(e => Tell(e));
            TellStrike(back.Hit);
            return back;
        }
        Side who = Of(Side.A, Side.B);
        Seen = Tell(new RefereeEvent { Kind = Fact.Floor, Who = who });
        return new ChainLink { Kind = LinkKind.End, End = new EndMessage { Fact = Fact.Floor, Who = who } };
    }

    /// <summary>Commits it and compares it with what Preview said.</summary>
    public bool Say(ref ChainLink link)
    {
        if (!Chain.Commit(ref link))
        {
            Wrong = Chain.Problem;
            return false;
        }
        bool isSame = Chain.Truth.Checksum() == Preview.Checksum() && (link.Kind != LinkKind.End || link.End.Call.Equals(Seen));
        if (!isSame && Wrong.Length == 0)
        {
            Call call = link.End.Call;
            Wrong = $"{link.Kind} after card {Chain.LastHit.Card}: Preview {Seen.Verdict} {Seen.For} {Seen.Why}, Truth {call.Verdict} {call.For} {call.Why}";
        }
        return isSame;
    }

    // ---------- There and back through the messages ----------

    public static ChainMail Pack(in ChainLink link, byte round) => link.Kind switch
    {
        LinkKind.Hit => new ChainMail { Type = Codec.HitEvent, Data = link.Hit.N, Numbers = Codec.Pack(link.Hit, round) },
        LinkKind.End => new ChainMail { Type = Codec.EndEvent, Data = link.End.N, Numbers = Codec.Pack(link.End, round) },
        _ => new ChainMail { Type = Codec.RuleEvent, Data = link.Rule.N, Numbers = Codec.Pack(link.Rule, round) },
    };

    public static bool TryOpen(in ChainMail mail, byte round, Side from, out ChainLink link)
    {
        link = default;
        switch (mail.Type)
        {
            case Codec.HitEvent:
                link.Kind = LinkKind.Hit;
                return Codec.TryRead(mail.Data, mail.Numbers, round, from, out link.Hit);
            case Codec.EndEvent:
                link.Kind = LinkKind.End;
                return Codec.TryRead(mail.Numbers, round, out link.End) && link.End.N == mail.Data;
            default:
                link.Kind = LinkKind.Rule;
                return Codec.TryRead(mail.Numbers, round, out link.Rule) && link.Rule.N == mail.Data;
        }
    }
}
