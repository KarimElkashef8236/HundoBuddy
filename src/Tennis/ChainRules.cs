using System;
using System.Collections.Generic;

namespace HundoBuddy.Tennis;

/// <summary>
/// Turns a message of the chain into what the referee is told. Both PCs do this with the same message in the same state,
/// so it may look at nothing else, least of all at what this PC has seen of the ball.
/// </summary>
internal static class ChainRules
{
    /// <summary>A strike in an END was always too early, by however much. The referee lets a few milliseconds pass.</summary>
    private const double FarTooEarly = 1000.0;
    private const byte TossAgain = 20, MissedServe = 14;

    /// <summary>What the card of a flight stands for.</summary>
    private enum CardMark : byte { None, OwnCourt, OtherCourt, Net, Past, Side, Floor }

    // Three for each card, 0 to 9. A serve has to touch the server's own court first.
    private static readonly CardMark[] ServeCards =
    {
        CardMark.OwnCourt, CardMark.OtherCourt, CardMark.None,
        CardMark.OwnCourt, CardMark.Net, CardMark.OtherCourt,
        CardMark.OwnCourt, CardMark.OwnCourt, CardMark.None,
        CardMark.OwnCourt, CardMark.Net, CardMark.OwnCourt,
        CardMark.Past, CardMark.None, CardMark.None,
        CardMark.OwnCourt, CardMark.Net, CardMark.Past,
        CardMark.OwnCourt, CardMark.Side, CardMark.None,
        CardMark.OtherCourt, CardMark.None, CardMark.None,
        CardMark.Net, CardMark.None, CardMark.None,
        CardMark.Floor, CardMark.None, CardMark.None,
    };

    // 7 and 8 are only for serves. If one ever came with a return, it would still end the rally.
    private static readonly CardMark[] ReturnCards =
    {
        CardMark.OtherCourt, CardMark.None, CardMark.None,
        CardMark.Net, CardMark.OtherCourt, CardMark.None,
        CardMark.OwnCourt, CardMark.None, CardMark.None,
        CardMark.Net, CardMark.OwnCourt, CardMark.None,
        CardMark.Past, CardMark.None, CardMark.None,
        CardMark.Net, CardMark.Past, CardMark.None,
        CardMark.Side, CardMark.None, CardMark.None,
        CardMark.OtherCourt, CardMark.None, CardMark.None,
        CardMark.Net, CardMark.Past, CardMark.None,
        CardMark.Floor, CardMark.None, CardMark.None,
    };

    /// <summary>Fills the list with the events of one message. Whatever was in it is gone.</summary>
    /// <param name="before">The referee before this message.</param>
    /// <param name="lastFlight">Of lastHit; null when there was none. Only free play looks at it.</param>
    public static void Expand(in ChainLink link, IReferee before, in HitMessage lastHit, Flight lastFlight, List<RefereeEvent> into)
    {
        into.Clear();
        switch (link.Kind)
        {
            case LinkKind.Hit:
                ExpandHit(link.Hit, before, lastHit, lastFlight, into);
                break;
            case LinkKind.End:
                ExpandEnd(link.End, before, lastHit, into);
                break;
            case LinkKind.Rule:
                ExpandRule(link.Rule, before, into);
                break;
        }
    }

    /// <summary>Adds what a card says about a ball that this side struck.</summary>
    public static void CardEvents(byte card, bool isServe, Side by, List<RefereeEvent> into) => AddCard(card, isServe, by, int.MaxValue, into);

    /// <summary>
    /// Whether the friend may play this ball when nothing is a fault. One that flies past his end as well: people knock those
    /// back all the time, and it would go through his bat as long as it was still the striker's.
    /// </summary>
    public static bool GoesOver(byte card) => card is 0 or 1 or 4 or 5;

    public static bool IsRally(Phase phase) => phase is Phase.Served or Phase.Cross or Phase.In or Phase.Fly;

    /// <summary>Whole kilometres an hour of a ball.</summary>
    public static int KmhOf(V3 speed) => (int)Math.Floor(speed.Len * 3.6 + 0.5);

    private static void ExpandHit(in HitMessage hit, IReferee before, in HitMessage lastHit, Flight lastFlight, List<RefereeEvent> into)
    {
        Side by = hit.Launch.By;
        bool isFree = before.Rules.Mode == PlayMode.Free;
        if (!IsRally(before.Phase))
        {
            into.Add(new RefereeEvent { Kind = Fact.Toss, Who = by });
            if (hit.WasNotReady && !isFree)
            {
                into.Add(new RefereeEvent { Kind = Fact.Unready, Who = Sides.Other(by) });
            }
        }
        else
        {
            // Whoever strikes the ball says with it that the one before was good and came in time.
            AddCard(lastHit.Card, IsServe(lastHit) && !isFree, lastHit.Launch.By, int.MaxValue, into);
            if (isFree)
            {
                AddMoreBounces(lastFlight, hit.BeforeTime, into);
            }
        }
        into.Add(new RefereeEvent { Kind = Fact.Hit, Who = by, Kmh = KmhOf(hit.Launch.V), GoesOver = GoesOver(hit.Card) });
    }

    /// <summary>In free play the ball may bounce on, and every bounce starts the row anew.</summary>
    private static void AddMoreBounces(Flight flight, double until, List<RefereeEvent> into)
    {
        for (int i = 0; flight != null && i < flight.EventCount; i++)
        {
            FlightEvent bounce = flight.Event(i);
            if (bounce.What == Mark.Court && bounce.Time > flight.CardTime && bounce.Time <= until)
            {
                into.Add(new RefereeEvent { Kind = Fact.Court, Who = bounce.On });
            }
        }
    }

    private static void ExpandEnd(in EndMessage end, IReferee before, in HitMessage lastHit, List<RefereeEvent> into)
    {
        Side sender = before.Word;
        if (before.Rules.Mode == PlayMode.Free)
        {
            into.Add(new RefereeEvent { Kind = Fact.Floor, Who = end.Who });
            return;
        }
        if (end.IsTossed)
        {
            into.Add(new RefereeEvent { Kind = Fact.Toss, Who = sender });
            into.Add(new RefereeEvent { Kind = end.Fact, Who = sender, Why = end.Breach });
            return;
        }
        AddCard(lastHit.Card, IsServe(lastHit), lastHit.Launch.By, end.Passed, into);
        if (end.Excuse != 0)
        {
            into.Add(new RefereeEvent { Kind = Fact.Excuse, Who = sender, Why = end.Excuse });
        }
        into.Add(new RefereeEvent
        {
            Kind = end.Fact, Who = end.Who, EarlyMs = end.Fact == Fact.Hit ? FarTooEarly : 0.0, IsOverTable = end.IsOverTable, WouldLand = end.WouldLand,
        });
    }

    private static void ExpandRule(in RuleMessage rule, IReferee before, List<RefereeEvent> into)
    {
        if (rule.What == RuleKind.Again)
        {
            // The ball fell, or a wrong serve was struck.
            Fact fact = rule.Why is TossAgain or MissedServe or 0 ? Fact.Floor : Fact.Hit;
            into.Add(new RefereeEvent { Kind = Fact.Toss, Who = before.Word });
            into.Add(new RefereeEvent { Kind = fact, Who = before.Word, Why = rule.Why });
            return;
        }
        Fact kind = rule.What switch
        {
            RuleKind.Next => Fact.Next,
            RuleKind.Ready => Fact.Ready,
            RuleKind.Pause => Fact.Pause,
            RuleKind.Clear => Fact.Clear,
            RuleKind.Fix => Fact.Fix,
            RuleKind.Stop => Fact.Stop,
            RuleKind.TakeBall => Fact.TakeBall,
            _ => Fact.None,
        };
        if (kind != Fact.None)
        {
            into.Add(new RefereeEvent { Kind = kind, Who = rule.Who, Why = rule.Why, Fix = rule.Fix, IsAgreed = rule.IsAgreed });
        }
    }

    private static bool IsServe(in HitMessage hit) => hit.Launch.Kind == HitKind.Serve;

    private static void AddCard(byte card, bool isServe, Side by, int most, List<RefereeEvent> into)
    {
        CardMark[] cards = isServe ? ServeCards : ReturnCards;
        for (int i = 0; i < 3 && i < most && card <= 9 && by != Side.None; i++)
        {
            switch (cards[3 * card + i])
            {
                case CardMark.OwnCourt:
                    into.Add(new RefereeEvent { Kind = Fact.Court, Who = by });
                    break;
                case CardMark.OtherCourt:
                    into.Add(new RefereeEvent { Kind = Fact.Court, Who = Sides.Other(by) });
                    break;
                case CardMark.Net:
                    into.Add(new RefereeEvent { Kind = Fact.Net });
                    break;
                case CardMark.Past:
                    into.Add(new RefereeEvent { Kind = Fact.Past, Who = Sides.Other(by) });
                    break;
                case CardMark.Side:
                    into.Add(new RefereeEvent { Kind = Fact.TableSide });
                    break;
                case CardMark.Floor:
                    into.Add(new RefereeEvent { Kind = Fact.Floor });
                    break;
            }
        }
    }
}
