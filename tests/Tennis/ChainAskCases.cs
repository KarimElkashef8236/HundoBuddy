using System;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other tests have one, too.

/// <summary>Wishes: which are answered at once, which wait, for what, and which are too old.</summary>
internal static class ChainAskCases
{
    public static void Run()
    {
        TooLate();
        AboutTheLastOne();
        WrongCalls();
        AfterTheEnd();
        InTheRally();
        PointIsntSaved();
        Overtaken();
        OutOfOrder();
        Twice();
        FreePlay();
        BallAskedTooLate();
        AfterANewStart();
        Numbers();
    }

    private static ChainLink Next => ChainPlayer.Rule(RuleKind.Next);

    private static void TooLate()
    {
        var pair = new ChainPair();
        pair.Point(Side.A, false);
        AskMessage ask = pair.Ask(pair.B, AskKind.Fix, 0, FixTo.B, false); // On its way while A goes on.
        ChainLink next = pair.Say(Next), serve = pair.Say(pair.Hit());
        ChainPair.GiveAsk(pair.A, ask);
        bool isDropped = !pair.A.IsFixOpen && !pair.A.FriendWants(out _);
        pair.Give(pair.B, next);
        bool isOpenYet = pair.B.IsFixOpen;
        pair.Give(pair.B, serve);
        ChainPair.GiveAsk(pair.A, ask);
        Check("tennis chain: a wrong call that comes after the next serve is dropped, on both",
            isDropped && isOpenYet && pair.IsQuiet && pair.Score.A == 1 && pair.AreSame, $"{isDropped} {isOpenYet}");

        pair = new ChainPair();
        pair.Point(Side.A, false);
        pair.Ask(pair.B, AskKind.Fix, 0, FixTo.B, false);
        pair.Say(Next);
        pair.Say(pair.Hit());
        pair.B.TakeSheet(pair.A.ToSheet(), true);
        Check("tennis chain: and when the serve comes with a sheet, too", pair.IsQuiet && pair.AreSame);

        pair = new ChainPair();
        pair.Point(Side.A, false);
        pair.Ask(pair.A, AskKind.Fix, 0, FixTo.B);
        ask = pair.Ask(pair.B, AskKind.Fix, 0, FixTo.OneMoreBack, false); // Both noticed it. Taking off two points would be wrong.
        string ruled = pair.RuleAll();
        ChainPair.GiveAsk(pair.B, ask);
        ChainPair.GiveAsk(pair.A, ask);
        Check("tennis chain: two wrong calls about the same point correct it once", ruled == "Fix" && pair.IsQuiet && pair.Score.B == 1 && pair.Score.A == 0, ruled);
    }

    /// <summary>In the middle of a rally the board still shows the point before. That isn't the one that comes next.</summary>
    private static void AboutTheLastOne()
    {
        foreach (bool isPause in new[] { false, true })
        {
            var pair = new ChainPair();
            pair.Point(Side.A);
            ChainLink hit = pair.SayAndGive(pair.Hit());
            AskMessage ask = pair.Ask(pair.A, AskKind.Fix, 0, FixTo.B, false);
            pair.SayAndGive(isPause ? ChainPlayer.Rule(RuleKind.Pause, 43) : ChainPair.Missed(hit));
            ChainPair.GiveAsk(pair.B, ask);
            string ruled = pair.RuleAll();
            Check($"tennis chain: a wrong call in a rally isn't about {(isPause ? "the pause that ends it" : "its point")}",
                ruled.Length == 0 && pair.IsQuiet && pair.Score.B == 0 && pair.Score.A == (isPause ? 1 : 2), $"{ruled} {pair.Score.A}:{pair.Score.B}");
        }
    }

    private static void WrongCalls()
    {
        var pair = new ChainPair();
        pair.Point(Side.A, false);
        AskMessage ask = pair.Ask(pair.B, AskKind.Fix, 0, FixTo.Let);
        bool waits = pair.RuleAll().Length == 0 && pair.A.FriendWants(out AskMessage wanted) && wanted.Equals(ask) && !pair.B.FriendWants(out _)
            && pair.A.IsFixOpen && pair.B.IsFixOpen;
        pair.Ask(pair.A, AskKind.Agree);
        bool isAgreed = !pair.A.FriendWants(out _);
        string ruled = pair.RuleAll();
        Check("tennis chain: a wrong call that is good for whoever asks waits for the friend's yes",
            waits && isAgreed && ruled == "Fix" && pair.IsQuiet && pair.AreSame && pair.Score.A == 0 && pair.A.Truth.LastCall.Verdict == Verdict.Fixed, $"{waits} {isAgreed} {ruled}");

        pair = new ChainPair();
        pair.Point(Side.A, false);
        pair.Ask(pair.A, AskKind.Fix, 0, FixTo.B);
        ruled = pair.RuleAll();
        Check("tennis chain: against oneself nobody has to say yes", ruled == "Fix" && pair.IsQuiet && pair.Score.B == 1 && pair.Score.A == 0, ruled);

        pair = new ChainPair();
        pair.Point(Side.A, false);
        pair.Ask(pair.B, AskKind.Fix, 0, FixTo.B);
        AskMessage no = pair.Ask(pair.A, AskKind.Withdraw, 1);
        bool isNo = pair.IsQuiet && no.Why == 1;
        int again = 0;
        for (int beat = 0; beat < 50; beat++)
        {
            for (int next = 0; pair.A.TryOpenAsk(ref next, out AskMessage same);)
            {
                again += same.Equals(no) ? 1 : 1000;
            }
        }
        Check("tennis chain: a no is said a few times more, because it may get lost, but not for ever", again is >= 5 and <= 10, $"{again} times");
        pair.Ask(pair.B, AskKind.Fix, 0, FixTo.B);
        bool isOpen = pair.A.IsFixOpen;
        pair.Ask(pair.B, AskKind.Withdraw);
        Check("tennis chain: the friend's no and my own second thought close it on both",
            isNo && isOpen && pair.IsQuiet && pair.Score.A == 1 && pair.A.Ask(AskKind.Withdraw, 0, default) == 0 && pair.A.Ask(AskKind.Agree, 0, default) == 0);

        pair = new ChainPair();
        pair.Point(Side.A, false);
        pair.Ask(pair.B, AskKind.Fix, 0, FixTo.B);
        AskMessage yes = pair.Ask(pair.A, AskKind.Agree, isGiven: false);
        pair.Ask(pair.B, AskKind.Fix, 0, FixTo.OneMoreBack);
        ChainPair.GiveAsk(pair.B, yes); // It was about the other one.
        Check("tennis chain: a yes is only for the question that was asked", pair.RuleAll().Length == 0 && pair.A.FriendWants(out ask) && ask.Fix == FixTo.OneMoreBack && pair.Score.A == 1);

        pair = new ChainPair();
        pair.Ask(pair.B, AskKind.Fix, 0, FixTo.B);
        ruled = pair.RuleAll();
        Check("tennis chain: a wrong call without anything to correct is closed on both", ruled == "Fix" && pair.IsQuiet && pair.AreSame && pair.A.Truth.Phase == Phase.Hold, ruled);
    }

    private static void AfterTheEnd()
    {
        var pair = new ChainPair();
        for (int i = 0; i < 11; i++)
        {
            pair.Point(Side.A);
        }
        bool isOver = pair.Score.IsOver && pair.A.Truth.Phase == Phase.Over;
        int count = pair.A.Count;
        pair.Ask(pair.A, AskKind.Fix, 0, FixTo.B);
        pair.RuleAll();
        pair.SayAndGive(Next);
        bool goesOn = !pair.Score.IsOver && pair.Score.A == 10 && pair.Score.B == 1 && pair.A.Truth.Phase == Phase.Hold && pair.A.Count == count + 2;
        pair.Point(Side.A);
        Check("tennis chain: the last point of a match can be corrected, and the match goes on",
            isOver && goesOn && pair.AreSame && pair.Score.IsOver && pair.A.Truth.Games[0] == "11:1", $"{isOver} {goesOn} {pair.Score.A}:{pair.Score.B}");
    }

    private static void InTheRally()
    {
        foreach (byte why in new byte[] { 42, 44 })
        {
            var pair = new ChainPair();
            ChainLink hit = pair.SayAndGive(pair.Hit());
            pair.Ask(pair.B, AskKind.Pause, why);
            bool waits = pair.RuleAll().Length == 0;
            pair.SayAndGive(ChainPair.Missed(hit));
            string ruled = pair.RuleAll();
            Check($"tennis chain: a pause for reason {why} waits for the end of the rally", waits && ruled == "Pause" + why && pair.Score.A == 1 && pair.A.Truth.Phase == Phase.Paused, ruled);

            pair = new ChainPair();
            hit = pair.SayAndGive(pair.Hit());
            pair.Ask(pair.B, AskKind.Pause, why);
            pair.Ask(pair.B, AskKind.Clear, why);
            ruled = pair.RuleAll();
            pair.SayAndGive(ChainPair.Missed(hit));
            ruled += pair.RuleAll();
            Check($"tennis chain: and when it is over before that, there is none, reason {why}", ruled == "Clear" + why && pair.IsQuiet && pair.A.Truth.Phase == Phase.Called, ruled);
        }
    }

    /// <summary>The friend's ball is out, and now I take off the headset.</summary>
    private static void PointIsntSaved()
    {
        string wrong = "";
        for (byte card = 0; card <= 9; card++)
        {
            foreach (bool isServe in new[] { true, false })
            {
                foreach (bool isStop in new[] { false, true })
                {
                    var pair = new ChainPair();
                    if (!isServe)
                    {
                        pair.SayAndGive(pair.Hit());
                    }
                    Side by = isServe ? Side.A : Side.B;
                    pair.SayAndGive(pair.Hit(card));
                    pair.Ask(by == Side.A ? pair.A : pair.B, isStop ? AskKind.Stop : AskKind.Pause, isStop ? (byte)0 : (byte)43);
                    bool isEndFirst = !pair.A.TryRuleAsk(out _) && !pair.B.TryRuleAsk(out _);
                    string ruled = pair.RuleAll(), rule = isStop ? "Stop" : "Pause43";
                    // 7 is only for serves. As a return it would be a ball that landed.
                    bool isGood = card < 2 || (!isServe && card == 7);
                    int his = by == Side.A ? pair.Score.B : pair.Score.A;
                    bool isRight = ruled == (isGood ? rule : "End " + rule) && pair.Score.A + pair.Score.B == his && his == (isGood ? 0 : 1)
                        && isEndFirst != isGood;
                    wrong += isRight && pair.AreSame && pair.IsQuiet ? "" : $"{(isServe ? "serve" : "return")} {card}, {rule}: {ruled} {pair.Score.A}:{pair.Score.B}. ";
                }
            }
        }
        Check("tennis chain: whoever struck the ball out doesn't save the point with a pause", wrong.Length == 0, wrong);

        var place = new ChainPair();
        place.SayAndGive(place.Hit());
        ChainLink hit = place.Hit(4);
        hit.Hit.Launch.V = new V3(-9, 0, 4);
        place.SayAndGive(hit);
        place.Ask(place.B, AskKind.Pause, 40);
        bool must = place.A.MustEndFirst(out EndMessage end) && !place.B.MustEndFirst(out _) && !place.A.TryRuleAsk(out _);
        Check("tennis chain: and the END says where the ball went out", must && end.Fact == Fact.Past && end.Who == Side.A && end.Where.x < -1 && end.Where.Len < 9, $"{end.Where.x:0.00} {end.Where.z:0.00}");
    }

    /// <summary>The copy of a rule comes with the stream, and can be faster than the asks that it answers.</summary>
    private static void Overtaken()
    {
        var pair = new ChainPair();
        AskMessage pause = pair.Ask(pair.A, AskKind.Pause, 40, isGiven: false), clear = pair.Ask(pair.A, AskKind.Clear, 40, isGiven: false);
        string ruled = pair.RuleAll();
        ChainPair.GiveAsk(pair.B, pause);
        ChainPair.GiveAsk(pair.B, clear);
        Check("tennis chain: a pause that comes after the rule for its end is nothing any more", ruled == "Clear40" && pair.IsQuiet && pair.AreSame, ruled);
        pair.Ask(pair.A, AskKind.Pause, 40);
        Check("tennis chain: but the next one is", pair.RuleAll() == "Pause40" && pair.B.Truth.Phase == Phase.Paused);

        pair = new ChainPair();
        AskMessage first = pair.Ask(pair.A, AskKind.Fix, 0, FixTo.A, false), second = pair.Ask(pair.A, AskKind.Fix, 0, FixTo.B, false);
        ruled = pair.RuleAll();
        ChainPair.GiveAsk(pair.B, first);
        ChainPair.GiveAsk(pair.B, second);
        Check("tennis chain: a wrong call that was replaced and overtaken is nothing any more", ruled == "Fix" && pair.IsQuiet, ruled);

        pair = new ChainPair();
        first = pair.Ask(pair.A, AskKind.Fix, 0, FixTo.A);
        second = pair.Ask(pair.A, AskKind.Fix, 0, FixTo.B, false);
        ruled = pair.RuleAll();
        Check("tennis chain: and one that was replaced while the friend still had it", ruled == "Fix" && pair.IsQuiet, ruled);
    }

    /// <summary>A sheet can be faster than the asks that were sent before it.</summary>
    private static void OutOfOrder()
    {
        var pair = new ChainPair();
        pair.Point(Side.A, false);
        AskMessage first = pair.Ask(pair.B, AskKind.Fix, 0, FixTo.Let, false);
        pair.Ask(pair.B, AskKind.Fix, 0, FixTo.B, false);
        pair.A.TakeSheet(pair.B.ToSheet(), true);
        ChainPair.GiveAsk(pair.A, first);
        Check("tennis chain: an older wrong call doesn't replace a newer one", pair.A.FriendWants(out AskMessage ask) && ask.Fix == FixTo.B);

        pair = new ChainPair();
        ChainLink hit = pair.SayAndGive(pair.Hit(4));
        AskMessage pause = pair.Ask(pair.A, AskKind.Pause, 40, isGiven: false);
        AskMessage clear = pair.Ask(pair.A, AskKind.Clear, 40, isGiven: false);
        ChainPair.GiveAsk(pair.B, clear);
        ChainPair.GiveAsk(pair.B, pause);
        string ruled = pair.RuleAll();
        Check("tennis chain: a pause that comes after its own end is none", ruled == "Clear40" && pair.IsQuiet && pair.A.Truth.Phase == Phase.Served && hit.Hit.Card == 4, ruled);
    }

    private static void Twice()
    {
        var pair = new ChainPair();
        AskMessage one = pair.Ask(pair.B, AskKind.Pause, 43), two = pair.Ask(pair.B, AskKind.Pause, 43);
        int next = 0;
        bool isSame = one.Equals(two) && pair.B.TryOpenAsk(ref next, out AskMessage again) && again.Equals(one) && !pair.B.TryOpenAsk(ref next, out _);
        string ruled = pair.RuleAll();
        ChainPair.GiveAsk(pair.A, one);
        AskMessage clear = pair.Ask(pair.B, AskKind.Clear, 43);
        ruled += " " + pair.RuleAll();
        AskMessage later = pair.Ask(pair.B, AskKind.Pause, 43);
        ruled += " " + pair.RuleAll();
        Check("tennis chain: the same wish twice is one, and after its end it is a new one",
            isSame && ruled == "Pause43 Clear43 Pause43" && clear.Number == one.Number + 1 && later.Number == clear.Number + 1 && pair.IsQuiet, ruled);

        pair = new ChainPair();
        pair.Ask(pair.B, AskKind.Pause, 43, isGiven: false); // Lost. It comes again with the next beat.
        next = 0;
        pair.B.TryOpenAsk(ref next, out again);
        ChainPair.GiveAsk(pair.A, again);
        Check("tennis chain: a wish that got lost comes with the next beat", pair.RuleAll() == "Pause43" && pair.IsQuiet);

        pair = new ChainPair();
        pair.Point(Side.A, false);
        pair.Ask(pair.B, AskKind.Fix, 0, FixTo.B);
        // B serves next, or A. Whoever it is, B doesn't get the yes and nobody rules before it comes again.
        AskMessage yes = pair.Ask(pair.A, AskKind.Agree, isGiven: false);
        next = 0;
        bool isAgain = pair.A.TryOpenAsk(ref next, out again) && again.Equals(yes);
        ChainPair.GiveAsk(pair.B, again);
        Check("tennis chain: and so does a yes", isAgain && pair.RuleAll() == "Fix" && pair.IsQuiet && pair.Score.B == 1);
    }

    private static void FreePlay()
    {
        var pair = new ChainPair(PlayMode.Free);
        pair.Ask(pair.B, AskKind.TakeBall);
        string ruled = pair.RuleAll();
        bool isMine = pair.B.HasWord && !pair.A.HasWord;
        pair.SayAndGive(pair.Hit());
        pair.Ask(pair.A, AskKind.TakeBall);
        bool waits = pair.RuleAll().Length == 0;
        pair.SayAndGive(new ChainLink { Kind = LinkKind.End, End = new EndMessage { Fact = Fact.Floor, Who = Side.B } });
        ruled += " " + pair.RuleAll();
        Check("tennis chain: in free play whoever wants the ball gets it, but not out of the air",
            ruled == "TakeBall TakeBall" && isMine && waits && pair.A.HasWord && pair.IsQuiet && pair.AreSame, ruled);

        // One bounce more or less changes the row, so both have to know the way of the ball.
        pair = new ChainPair(PlayMode.Free);
        ChainLink strike = pair.Hit();
        strike.Hit.Launch = new Launch { By = Side.A, Kind = HitKind.Free, P = new V3(-1.3, 0, 0.4), V = new V3(2.8, 0, 2.5) };
        strike.Hit.Card = Flight.CardOf(Codec.AsSent(strike.Hit.Launch), out _);
        pair.SayAndGive(strike);
        var flight = new Flight();
        flight.Compute(pair.A.LastHit.Launch);
        pair.A.LastFlight = flight; // Only one of them has been told.
        ChainLink back = pair.Hit();
        back.Hit.BeforeTime = flight.CardTime + 0.7;
        pair.SayAndGive(back);
        int late = pair.A.Truth.Strokes, bounces = 0;
        for (int i = 0; i < flight.EventCount; i++)
        {
            bounces += flight.Event(i).What == Mark.Court && flight.Event(i).Time <= back.Hit.BeforeTime ? 1 : 0;
        }
        Check("tennis chain: a second bounce ends the row, also for a PC that hasn't worked out the flight", strike.Hit.Card == 0 && bounces > 1 && late == 0 && pair.AreSame, $"card {strike.Hit.Card}, {bounces} bounces, {late}");
    }

    private static void BallAskedTooLate()
    {
        foreach (bool isSheet in new[] { false, true })
        {
            var pair = new ChainPair(PlayMode.Free);
            AskMessage late = pair.Ask(pair.B, AskKind.TakeBall, isGiven: false);
            ChainLink serve = pair.Say(pair.Hit());
            if (isSheet)
            {
                pair.B.TakeSheet(pair.A.ToSheet(), true);
            }
            else
            {
                pair.Give(pair.B, serve);
            }
            ChainPair.GiveAsk(pair.A, late);
            pair.SayAndGive(new ChainLink { Kind = LinkKind.End, End = new EndMessage { Fact = Fact.Floor, Who = Side.A } });
            Check($"tennis chain: a wish for the ball that comes after the next stroke is dropped{(isSheet ? ", with a sheet, too" : "")}",
                pair.RuleAll().Length == 0 && pair.IsQuiet && pair.A.HasWord && pair.AreSame);
        }
    }

    private static void AfterANewStart()
    {
        var pair = new ChainPair();
        pair.Point(Side.A, false);
        pair.Ask(pair.B, AskKind.Fix, 0, FixTo.B);
        pair.Ask(pair.B, AskKind.Pause, 42);
        var anew = new TennisChain(new Referee(pair.A.Truth.Rules), Side.B);
        bool isTaken = anew.TakeSheet(pair.A.ToSheet(), true);
        int next = 0, open = 0;
        while (anew.TryOpenAsk(ref next, out _))
        {
            open++;
        }
        bool isNext = anew.Ask(AskKind.Clear, 42, default) == 3;
        Check("tennis chain: after a new start of the game my own open wishes are still mine", isTaken && open == 2 && anew.IsFixOpen && isNext, $"{isTaken} {open} {isNext}");

        // His sheet was written before he asked, but comes later.
        pair = new ChainPair();
        string old = pair.B.ToSheet();
        pair.Ask(pair.B, AskKind.Pause, 43);
        pair.A.TakeSheet(old, true);
        Check("tennis chain: an old sheet doesn't take a new wish away", pair.RuleAll() == "Pause43");
    }

    /// <summary>600 wishes: after 255 comes 1, and the marks of the last round don't count.</summary>
    private static void Numbers()
    {
        var pair = new ChainPair();
        bool isRight = true;
        for (int i = 0; i < 600; i++)
        {
            AskMessage ask = pair.Ask(pair.B, i % 2 == 0 ? AskKind.Pause : AskKind.Clear, 42);
            isRight &= ask.Number == i % 255 + 1 && pair.RuleAll() == (i % 2 == 0 ? "Pause42" : "Clear42");
            ChainPair.GiveAsk(pair.A, ask);
            isRight &= pair.IsQuiet;
        }
        Check("tennis chain: 600 wishes, and none is taken for an old one", isRight && pair.AreSame);

        isRight = true;
        for (int newest = 1; newest <= 255; newest++)
        {
            var his = new ChainAskNumbers();
            for (int i = 0; i < 255 + newest; i++)
            {
                his.SetDone(his.Next());
            }
            var anew = new ChainAskNumbers();
            anew.Learn(his.Newest, his.DoneBits);
            isRight &= anew.Newest == newest && anew.IsDone((byte)newest) && !his.IsDone(anew.Next()) && !anew.IsDone(anew.Newest);
        }
        Check("tennis chain: whoever starts anew goes on with the right number", isRight);
    }
}
