using System;
using System.Collections.Generic;
using HundoBuddy;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// One PC with its player: his match, his clock, and a random hand that strikes, chooses, asks and answers. It looks at
/// every picture: whatever happens, no ball may be drawn somewhere else than a moment ago.
/// </summary>
internal sealed class PoolPc
{
    private readonly BallView[] _before = new BallView[PoolBalls.Most], _after = new BallView[PoolBalls.Most];
    private readonly Random _random;
    private double _shown, _nextStream;

    public PoolPc(Side me, double clock, int seed, PoolKit kit)
    {
        Me = me;
        Clock = clock;
        Kit = kit;
        _random = new Random(seed);
        Out = new PoolBadLine(seed + 1);
    }

    public readonly Side Me;
    public readonly PoolKit Kit;
    public readonly PoolBadLine Out;
    public readonly FriendCue Cue = new();
    /// <summary>How far its clock is ahead of the world's.</summary>
    public readonly double Clock;

    public PoolMatch Match;
    public bool IsOn = true;

    /// <summary>How often a second its player does something of a kind that can be done at any time.</summary>
    public double Asks = 0.02, Calls = 0.2, Strikes = 2, Puts = 1, GivesUp = 0.001;
    public bool Plays = true;
    /// <summary>He is alone and plays for both.</summary>
    public bool PlaysBoth;
    public bool IsPractice;
    /// <summary>How often a second the tip meets the rolling ball again, and how often it did.</summary>
    public double Touches;
    public int HasTouched;

    /// <summary>What was checked: the match at each number that a change had.</summary>
    public readonly Dictionary<int, uint> Was = new();
    /// <summary>Where the balls lay at the end of the film of each shot, before anybody corrected it.</summary>
    public readonly Dictionary<int, int> Films = new();
    public readonly List<PoolNews> News = new();
    public int Shots, Racks, Waits;
    public double Jump, WaitsFor;
    public string JumpAt = "";

    public double Shown => _shown;

    public void Begin(PoolMatch match)
    {
        Match = match;
        Was.Clear();
        Films.Clear();
        News.Clear();
    }

    /// <summary>Does something, and looks whether a ball is somewhere else because of it.</summary>
    public void Do(string what, Action act)
    {
        Match.Balls(_shown, _before);
        act();
        Compare(what);
    }

    private void Compare(string what)
    {
        Match.Balls(_shown, _after);
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            double far = _before[i].IsThere && _after[i].IsThere ? (_before[i].Place - _after[i].Place).Len : 0;
            if (far > Jump)
            {
                Jump = far;
                JumpAt = $"{what}, ball {i}, {Match.Moment}, {Match.Version >> 8}.{Match.Version & 255} {Of(_before[i])} to {Of(_after[i])}";
            }
        }
    }

    private static string Of(in BallView view) => $"{1000 * view.Place.x:0}/{1000 * view.Place.y:0}/{1000 * view.Place.z:0}";

    public void Hear(in PoolBadLine.Parcel parcel, double time)
    {
        double now = time + Clock, shown = now + 0.02;
        PoolBadLine.Parcel p = parcel;
        switch (p.Type)
        {
            case 0:
                Do("sheet", () => Match.HearSheet(p.Sheet));
                break;
            case 1 when PoolCodec.TryRead(p.Floats, out CueMessage cue):
                Cue.Hear(p.Head, cue, now);
                break;
            case PeerEvents.PoolStrike when PoolCodec.TryRead(p.Floats, out StrikeMessage strike):
                Do("strike", () => Match.Hear(strike, Cue.SeenAt(strike.At, shown)));
                break;
            case PeerEvents.PoolTouches when PoolCodec.TryRead(p.Data, p.Floats, out TouchMessage touches):
                Do("touch", () => Match.Hear(touches));
                break;
            case PeerEvents.PoolAct when PoolCodec.TryRead(p.Floats, out ActMessage act):
                Do("act " + act.Wish, () => Match.Hear(act));
                break;
            case PeerEvents.PoolBeat when PoolCodec.TryRead(p.Floats, out PoolBeat beat):
                Match.Hear(beat, now);
                break;
            default:
                throw new InvalidOperationException("A message that can't be read: " + p.Type);
        }
    }

    public void Step(double time, double dt)
    {
        while (!Match.Work(4000))
        {
        }
        _shown = time + Clock + 0.02;
        PoolMoment was = Match.Moment;
        if (was is PoolMoment.Shot or PoolMoment.Waits)
        {
            Films[Match.Version >> 8] = Match.Run.End.Check();
        }
        Match.Balls(_shown, _before);
        Match.Step(_shown);
        Compare($"step from {was}");
        while (Match.TryNews(out PoolNews news))
        {
            News.Add(news);
            Shots += news.Kind == PoolNewsKind.Struck ? 1 : 0;
            Racks += news.Kind is PoolNewsKind.RackOver or PoolNewsKind.MatchOver ? 1 : 0;
        }
        Waits += Match.Moment == PoolMoment.Waits && was != PoolMoment.Waits ? 1 : 0;
        WaitsFor += Match.Moment == PoolMoment.Waits ? dt : 0;
        if (Match.Moment is PoolMoment.Rest or PoolMoment.Settle)
        {
            Was[Match.Version] = Match.Kept;
        }
        if (_shown >= _nextStream)
        {
            _nextStream = _shown + 0.05;
            Out.Stream(_shown, new CueMessage { Way = new V3(1, 0, 0), State = CueState.InBothHands, Fist = 1 });
        }
        if (Plays)
        {
            Play(dt);
        }
    }

    /// <summary>Both may do everything at any time.</summary>
    private void Practise(double dt)
    {
        if (Now(0.3, dt))
        {
            Strike(Me);
        }
        if (Now(0.3, dt))
        {
            double x = 2 * _random.NextDouble() - 1, y = _random.NextDouble() - 0.5;
            Do("put", () => Match.Put(Me, _random.Next(16), x, y));
        }
        if (Now(0.3, dt))
        {
            PoolWish wish = _random.Next(7) switch
            {
                0 => PoolWish.TakeBall, 1 => PoolWish.Rack, 2 => PoolWish.Undo, 3 => PoolWish.Redo, 4 => PoolWish.SameShot,
                    5 => PoolWish.AskTakeBack,
                _ => PoolWish.AskSameAgain,
            };
            PoolGame rack = _random.Next(2) == 0 ? PoolGame.NineBall : PoolGame.EightBall;
            Do(wish.ToString(), () => Match.Do(Me, wish, ball: (byte)_random.Next(16), rack: rack));
        }
    }

    private bool Now(double perSecond, double dt) => _random.NextDouble() < perSecond * dt;

    private void Play(double dt)
    {
        PoolSituation now = Match.Now;
        if (Touches > 0 && Match.Moment == PoolMoment.Shot && Now(Touches, dt))
        {
            PoolTouch touch = PoolTouch.Round(_shown - Match.RunBegan, 2 * _random.NextDouble() - 0.5, 0.01 * _random.NextDouble(), 0);
            Do("touch", () => HasTouched += Match.Touch(Me, touch) ? 1 : 0);
        }
        if (IsPractice)
        {
            Practise(dt);
            return;
        }
        Side who = PlaysBoth && now.Turn != Side.None ? now.Turn : Me;
        if (Match.OpenWish != PoolWish.None && Match.Asker != Me && Now(1.5, dt))
        {
            Do("answer", () => Match.Do(Me, _random.Next(3) > 0 ? PoolWish.Yes : PoolWish.No));
        }
        if (Match.MayFix && Now(Asks, dt))
        {
            Do("ask", () => Match.Do(Me, PoolWish.AskFix, fix: (PoolFix)_random.Next(3)));
        }
        if (Now(0.3 * Asks, dt))
        {
            Do("stalemate", () => Match.Do(Me, PoolWish.AskStalemate));
        }
        if (Now(GivesUp, dt))
        {
            Do("give up", () => Match.Do(Me, PoolWish.GiveUp));
        }
        if (now.Phase == PoolPhase.Over && Now(1, dt))
        {
            Do("next rack", () => Match.Do(Me, PoolWish.NextRack));
        }
        if (!Match.HasWord || now.Turn != who || Match.Moment != PoolMoment.Rest)
        {
            return;
        }
        if (Now(Calls, dt))
        {
            Do("call", () => Match.Do(who, (PoolWish)(4 + _random.Next(4)), ball: (byte)(16 + _random.Next(6)), pocket: (byte)_random.Next(6)));
        }
        if (now.Phase == PoolPhase.Choice && Now(2, dt))
        {
            Do("choice", () => Match.Do(who, PoolWish.Choose, (PoolChoice)(1 << _random.Next(6))));
        }
        else if (now.Hand != CueBallHand.No && Now(Puts, dt))
        {
            double x = -1 + 0.5 * _random.NextDouble(), y = 0.4 * _random.NextDouble() - 0.2;
            Do("put", () => Match.Put(who, PoolBalls.Cue, x, y));
        }
        else if (Now(Strikes, dt))
        {
            Strike(who);
        }
    }

    public bool Strike(Side who, double speed = 0)
    {
        PoolStrike strike = Aim(speed);
        bool isDone = false;
        Do("my strike", () => isDone = Match.Strike(who, strike, _shown - 0.005, PoolWire.Stamp(_shown - 0.005)));
        return isDone;
    }

    /// <summary>Somewhere near a ball that lies there.</summary>
    public PoolStrike Aim(double speed = 0)
    {
        PoolLayout lies = Match.Layout;
        int ball = 0;
        for (int i = 0; i < 40 && (ball == 0 || !PoolBalls.Has(lies.On, ball)); i++)
        {
            ball = 1 + _random.Next(PoolBalls.Most - 1);
        }
        double x = lies.XOf(ball) - lies.XOf(0), y = lies.YOf(ball) - lies.YOf(0), far = Math.Max(0.1, Math.Sqrt(x * x + y * y));
        double beside = 0.05 * (_random.NextDouble() - 0.5) / far;
        double wide = _random.Next(4) == 0 ? 0.032 : 0.008; // Now and then so far out that a tip without chalk slips.
        speed = speed > 0 ? speed : Match.Now.Phase == PoolPhase.Break ? 4 + 3 * _random.NextDouble() : 0.4 + 2 * _random.NextDouble();
        return PoolStrike.Round(new V3(x - y * beside, y + x * beside, -0.05), speed, wide * (_random.NextDouble() - 0.5),
            wide * (_random.NextDouble() - 0.5), CueKind.Usual, false, CueKinds.Fresh - (_random.Next(3) == 0 ? 0.18 * _random.NextDouble() : 0));
    }
}

/// <summary>Two of them, and the time.</summary>
internal sealed class PoolPair
{
    public readonly PoolPc A, B;
    public double Time;
    public double Dt = 1 / 72.0;

    // Two for all pairs: the film of a shot takes 10 MB.
    private static readonly MadeUpKit KitA = new(), KitB = new();

    public PoolPair(int seed, PoolKit kitA = null, PoolKit kitB = null)
    {
        A = new PoolPc(Side.A, 100.25, seed * 4 + 1, kitA ?? KitA);
        B = new PoolPc(Side.B, 7000.5, seed * 4 + 2, kitB ?? KitB);
    }

    public PoolPair Line(double loss, double doubled, double fastest, double slowest)
    {
        foreach (PoolPc pc in new[] { A, B })
        {
            pc.Out.Loss = loss;
            pc.Out.Doubled = doubled;
            pc.Out.Fastest = fastest;
            pc.Out.Slowest = slowest;
        }
        return this;
    }

    public PoolPair Bad() => Line(0.2, 0.1, 0.03, 0.2);

    public PoolPair Begin(in PoolRules rules, Side first = Side.None, byte number = 1)
    {
        A.Begin(new PoolMatch(number, Side.A, Side.A, rules, first, 11, A.Out, A.Kit));
        B.Begin(new PoolMatch(number, Side.B, Side.B, rules, first, 22, B.Out, B.Kit));
        return this;
    }

    /// <summary>The line is dead for so long, and what is on its way is lost.</summary>
    public void Cut(double seconds)
    {
        A.Out.CutFrom = B.Out.CutFrom = Time;
        A.Out.CutUntil = B.Out.CutUntil = Time + seconds;
    }

    public void Step()
    {
        Time += Dt;
        A.Out.Time = B.Out.Time = Time;
        Carry(A, B);
        Carry(B, A);
        if (A.IsOn)
        {
            A.Step(Time, Dt);
        }
        if (B.IsOn)
        {
            B.Step(Time, Dt);
        }
    }

    private void Carry(PoolPc from, PoolPc to)
    {
        while (from.Out.TryNext(out PoolBadLine.Parcel parcel))
        {
            if (to.IsOn)
            {
                to.Hear(parcel, Time);
            }
        }
    }

    public void Run(double seconds)
    {
        for (double end = Time + seconds; Time < end;)
        {
            Step();
        }
    }

    /// <returns>False when it didn't come true in time.</returns>
    public bool Until(Func<bool> isSo, double seconds)
    {
        for (double end = Time + seconds; Time < end;)
        {
            Step();
            if (isSo())
            {
                return true;
            }
        }
        return false;
    }

    public bool IsCalm => A.Match.Moment == PoolMoment.Rest && B.Match.Moment == PoolMoment.Rest;

    public bool IsSame => IsCalm && A.Match.Version == B.Match.Version && A.Match.Kept == B.Match.Kept;

    public string First;

    /// <summary>Changes that both PCs know, and those of them that aren't the same.</summary>
    public (int Same, int Other) Compare()
    {
        int same = 0, other = 0;
        foreach (KeyValuePair<int, uint> one in A.Was)
        {
            if (B.Was.TryGetValue(one.Key, out uint kept))
            {
                same += kept == one.Value ? 1 : 0;
                other += kept == one.Value ? 0 : 1;
                First = kept == one.Value || First != null ? First : $"{one.Key >> 8}.{one.Key & 255} {one.Value:x8} {kept:x8}";
            }
        }
        return (same, other);
    }

    /// <summary>
    /// Shots that ended the same on both PCs, and those where one had to be corrected. The match is the same after both, so
    /// only this tells that something of a strike doesn't arrive.
    /// </summary>
    public (int Same, int Other) CompareFilms()
    {
        int same = 0, other = 0;
        foreach (KeyValuePair<int, int> one in A.Films)
        {
            bool isBoth = B.Films.TryGetValue(one.Key, out int end);
            same += isBoth && end == one.Value ? 1 : 0;
            other += isBoth && end != one.Value ? 1 : 0;
        }
        return (same, other);
    }

    public override string ToString() => $"A {Of(A)}, B {Of(B)}, {Time:0} s";

    private static string Of(PoolPc pc) =>
        $"{pc.Match.Version >> 8}.{pc.Match.Version & 255} {pc.Match.Moment} {pc.Match.Now.Phase} turn {pc.Match.Now.Turn} {pc.Match.Kept:x8}";
}
