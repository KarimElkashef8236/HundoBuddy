using System;

namespace HundoBuddy.Tennis;

internal enum MachineProgram : byte { Easy, Topspin, Backspin, Mixed }

/// <summary>
/// The ball machine: stands at the other end and throws one ball after the other to whoever wants to practise. Runs on this
/// PC alone. Bat, stroke and flight are the same as in a match, but there is no referee, no friend and no serve.
///
/// A ball counts when the first stroke after its bounce brings it back to the other half. The next ball takes its place. But
/// one that lies on the bat may stay there: the machine waits for it.
/// </summary>
internal sealed class Machine : IMachineFace
{
    /// <summary>Balls in a series.</summary>
    internal const int Series = 20;

    private const double FirstAfter = 1.5, StartsAgainAfter = 1.0; // Seconds.
    private const double LiesFor = 0.4;                    // So long one sees the ball in the machine before it comes.
    private const double LongPause = 0.5;
    private const double WellInside = 0.03;                // Metres. A stroke that is told ahead has to be a sure one.
    private const double DeafFor = 0.150, DeafForHop = 0.020; // Seconds. The bat doesn't strike twice, but a ball bounces on it.
    private const double FallsPast = 0.150;                // Seconds. A ball that rolls off the bat falls past its rim.
    private const double Grace = 0.015;                    // A referee, too, lets one pass that is this much early.
    private const double Spread = 0.25, WideSpread = 0.50, GoalX = 0.85; // Metres on the player's half.
    private const int Kinds = 3, Room = 32;

    // What it throws, for the programs in their order: metres a second forward, and turns a second, topspin above 0.
    private static readonly double[] Speeds = { 6.0, 8.0, 5.0 }, Tops = { 5.0, 30.0, -30.0 };

    private readonly MachineProgram _program;
    private readonly Side _me;
    private readonly HelpLevel _help;
    private readonly Rubbers _bat;
    private readonly Random _chance;
    private readonly double[] _ups = new double[Kinds];    // The upward speeds that belong to them.

    private readonly BatTrack _track = new();
    private readonly Swing _swing = new();
    private readonly OnBat _lying;
    private readonly Flight[] _flights = { new(), new() };
    private Flight _ball;                                  // The one that flies, or null.
    private Launch _next;                                  // Made one throw ahead, so that the machine can turn its head to it.
    private double _zero, _shown = double.NaN, _feedAt;
    private bool _isStruck, _counts;                       // This ball: by me. Its first stroke brings it back.
    private double _deafUntil, _fallsPastUntil = double.NegativeInfinity;
    private int _told;                                     // Of the flight's events.
    private double _soon = double.NaN;                     // The stroke that was told ahead.

    private readonly News[] _news = new News[Room];
    private int _firstNews, _newsCount;
    private Picture _picture;

    /// <param name="me">The end of the one who practises.</param>
    /// <param name="seed">The same seed throws the same balls.</param>
    public Machine(MachineProgram program, Side me, HelpLevel help, Rubbers bat, int seed)
    {
        _program = program;
        _me = me;
        _help = help;
        _bat = bat;
        _lying = new OnBat(help);
        _chance = new Random(seed);
        for (int kind = 0; kind < Kinds; kind++)
        {
            _ups[kind] = UpFor(kind);
        }
        _next = Next();
    }

    /// <summary>The end of the one who practises.</summary>
    public Side Me => _me;

    /// <summary>The ball that comes next, or would, and the shown moment at which it is thrown. That may still be put off.</summary>
    public Launch NextBall => _next;
    public double NextAt => _feedAt;

    /// <summary>There is one more to come.</summary>
    public bool HasNext => !IsOver && (IsEndless || Fed < Series);

    /// <summary>The shown moment of the last throw. Before the first one it is long ago.</summary>
    public double ThrownAt { get; private set; } = double.NegativeInfinity;

    public int Fed { get; private set; }
    public int Landed { get; private set; }

    /// <summary>All balls of the series are played.</summary>
    public bool IsOver { get; private set; }

    /// <summary>It goes on until nobody wants it any more: for trying how the bat sits.</summary>
    public bool IsEndless { get; set; }

    public Picture Picture => _picture;

    /// <summary>The ball that flies in this picture, for whoever looks on. False while it lies in the machine or on the bat.</summary>
    public bool TryFlight(out Flight ball, out double time)
    {
        ball = _ball;
        time = _shown - _zero;
        return _ball != null && !_lying.HasBall && !_picture.IsBallHeld;
    }

    public void Frame(in FrameInput input)
    {
        double shown = input.Shown, gap = shown - _shown;
        if (double.IsNaN(_shown))
        {
            _feedAt = shown + FirstAfter;
        }
        else if (!(gap > 0.0 && gap < LongPause))
        {
            _feedAt = shown + StartsAgainAfter;
        }
        _shown = shown;

        if (input.IsNewPath)
        {
            _track.Restart();
            _swing.Restart();
        }
        _track.Take(shown, input.Bat, out BatPose bat, out bool isNewPath);
        if (isNewPath)
        {
            _swing.Restart();
        }
        if (isNewPath || input.IsNewPath)
        {
            _lying.Restart();
        }
        _swing.Push(shown, ref bat, _track.IsUnsure);
        _lying.See(shown, bat, !_track.IsUnsure && !_track.IsSliding, !_track.MayStrike);

        LetGo(shown);
        Feed(shown, input.IsReady);
        if (_ball != null)
        {
            Strike(shown);
        }
        if (_ball != null)
        {
            TellStroke(shown, bat);
            Watch(shown);
        }
        Draw(shown, bat);
    }

    public bool TryNews(out News news)
    {
        news = default;
        if (_newsCount == 0)
        {
            return false;
        }
        news = _news[_firstNews];
        _firstNews = (_firstNews + 1) % Room;
        _newsCount--;
        return true;
    }

    // ---------- Its balls ----------

    private void Feed(double shown, bool isReady)
    {
        if (IsOver)
        {
            return;
        }
        if (!isReady || _lying.HasBall)
        {
            _feedAt = Math.Max(_feedAt, shown + StartsAgainAfter);
        }
        if (shown < _feedAt)
        {
            return;
        }
        Count(double.PositiveInfinity);
        if (Fed >= Series && !IsEndless)
        {
            IsOver = true;
            return;
        }
        Fly(_next, _feedAt);
        _next = Next();
        ThrownAt = _feedAt;
        _isStruck = _counts = false;
        Fed++;
        Launch ball = _ball.Start;
        Tell(new News { Kind = NewsKind.FriendStroke, At = _feedAt, Place = ball.P, Strength = ball.V.Len, Turns = ball.W.Len / (2.0 * Math.PI) });
        _feedAt += TennisNumbers.MachineEvery;
    }

    /// <summary>Where every ball starts.</summary>
    public V3 Mouth => MouthFor(_me);

    internal static V3 MouthFor(Side me) => new V3(-Sides.Sign(me) * 1.60, 0, 0.25);

    private Launch Next()
    {
        int kind = _program == MachineProgram.Mixed ? _chance.Next(Kinds) : (int)_program;
        double deep = 2.0 * _chance.NextDouble() - 1.0, wide = 2.0 * _chance.NextDouble() - 1.0;
        wide *= _program == MachineProgram.Mixed ? WideSpread : Spread;
        Launch ball = Thrown(kind, _ups[kind], GoalX + Spread * deep, wide);
        return Flight.CardOf(ball, false, out _) == 0 ? ball : Thrown(kind, _ups[kind], GoalX, 0.0);
    }

    private Launch Thrown(int kind, double up, double goalX, double goalY)
    {
        double end = Sides.Sign(_me);
        var spin = new V3(0, end * Tops[kind] * 2.0 * Math.PI, 0);
        Aim.Solve(Mouth, spin, up, end * goalX, goalY, out V3 speed);
        return new Launch { P = Mouth, V = speed, W = spin, By = Sides.Other(_me), Kind = HitKind.Return };
    }

    // The higher a ball flies, the slower it goes forward. Halves the range until that is right.
    private double UpFor(int kind)
    {
        double least = -1.0, most = 3.0;
        for (int i = 0; i < 12; i++)
        {
            double up = 0.5 * (least + most);
            if (Math.Abs(Thrown(kind, up, GoalX, 0.0).V.x) > Speeds[kind])
            {
                least = up;
            }
            else
            {
                most = up;
            }
        }
        return 0.5 * (least + most);
    }

    private void Fly(in Launch launch, double zero)
    {
        Unsay(zero);
        _ball = _ball == _flights[0] ? _flights[1] : _flights[0];
        _ball.Compute(launch);
        _zero = zero;
        _told = 0;
    }

    // ---------- My strokes ----------

    private void Strike(double shown)
    {
        if (!_track.MayStrike || !_swing.Find(_ball, _zero, TennisNumbers.Rim(_help), _track.Lean(_help), out Contact contact)
            || !_track.GiveArmSpeed(ref contact)
            || !Stroke.Strike(contact, _bat, _me, _isStruck ? HitKind.Free : HitKind.Return, _help, out Launch launch, out StrokeFacts facts)
            || (_swing.IsGuessed && facts.Card > 1 && !_isStruck)) // Where a lost bat was is only a guess. It never spoils a ball.
        {
            return;
        }
        if (contact.IsBeside && contact.Shown < _fallsPastUntil)
        {
            return;
        }
        bool isAgain = IsDeaf(contact.Shown), stays = OnBat.Stays(contact, facts.Away, isAgain);
        if (isAgain && !stays)
        {
            return;
        }
        // Struck again, it may be fun, but it doesn't count.
        _counts = !stays && !_isStruck && facts.Card <= 1 && IsAfterOneBounce(contact.BallTime);
        _isStruck = true;
        _deafUntil = contact.Shown + (facts.Card <= 1 ? DeafFor : DeafForHop);
        _soon = double.NaN;
        if (stays)
        {
            Unsay(contact.Shown);
            _ball = null;
            Stroke.Softly(ref contact, _bat, _me, _help, out launch);
            _lying.Lay(contact, launch);
        }
        else
        {
            Fly(launch, contact.Shown);
        }
        Tell(new News
        {
            Kind = NewsKind.MyStroke, At = contact.Shown, Place = contact.Ball, Strength = facts.Impact, IsRim = contact.IsRim,
            Turns = facts.TurnsPerSecond, Ring = contact.Ring, Brush = contact.Brush, IsBlack = !contact.IsRed,
        });
    }

    // The ball on the bat, until it leaves it. When the controller isn't seen any more, it falls from where it is.
    private void LetGo(double shown)
    {
        if (!_lying.HasBall)
        {
            return;
        }
        if (_lying.IsGone)
        {
            _lying.Take();
            Fly(new Launch { P = _lying.Ball, By = _me, Kind = HitKind.Free }, shown);
        }
        else if (_lying.Step(out Launch free))
        {
            free.By = _me;
            free.Kind = HitKind.Free;
            Fly(free, shown);
            _fallsPastUntil = _lying.HasRolledOff ? shown + FallsPast : _fallsPastUntil;
        }
    }

    private bool IsDeaf(double shown) => _isStruck && shown < _deafUntil;

    private bool IsAfterOneBounce(double time)
    {
        if (!(time >= _ball.Lands - Grace))
        {
            return false;
        }
        for (int i = 0; i < _ball.EventCount; i++)
        {
            FlightEvent touch = _ball.Event(i);
            if (touch.Time > _ball.Lands + 1e-6 && touch.Time < time && touch.What is Mark.Court or Mark.Side or Mark.Floor)
            {
                return false;
            }
        }
        return true;
    }

    private void Count(double until)
    {
        if (_counts && _ball.Lands <= until)
        {
            _counts = false;
            Landed++;
        }
    }

    // ---------- What is heard ----------

    // Bounces are known before they happen, so their sounds can begin in time.
    private void Watch(double shown)
    {
        Count(shown - _zero);
        while (_told < _ball.EventsUntil(shown + TennisNumbers.BounceAhead - _zero) && _ball.Event(_told).Time <= shown + TennisNumbers.BounceAhead - _zero)
        {
            FlightEvent touch = _ball.Event(_told++);
            NewsKind kind = touch.What switch
            {
                Mark.Court => touch.IsEdge ? NewsKind.EdgeBounce : NewsKind.TableBounce,
                Mark.Side => NewsKind.EdgeBounce,
                Mark.Net => NewsKind.NetTouch,
                _ => NewsKind.FloorBounce,
            };
            if (touch.What != Mark.Past)
            {
                Tell(new News { Kind = kind, At = _zero + touch.Time, Place = touch.Place, Strength = touch.Impact });
            }
        }
    }

    // What was told of the last flight, but comes after its end.
    private void Unsay(double end)
    {
        for (int i = 0; _ball != null && i < _told; i++)
        {
            FlightEvent touch = _ball.Event(i);
            if (_zero + touch.Time > end && touch.What != Mark.Past)
            {
                Tell(new News { Kind = NewsKind.Silence, At = _zero + touch.Time, Place = touch.Place });
            }
        }
    }

    private void TellStroke(double shown, in BatPose bat)
    {
        if (!double.IsNaN(_soon))
        {
            if (shown > _soon + TennisNumbers.NotStruck)
            {
                Tell(new News { Kind = NewsKind.Silence, At = _soon, Place = bat.Place });
                _soon = double.NaN;
            }
            return;
        }
        if (!_track.MayStrike || _track.IsUnsure || _track.IsSliding
            || !_swing.Foresee(_ball, _zero, shown + TennisNumbers.StrokeAhead, WellInside, out Contact soon) || IsDeaf(soon.Shown))
        {
            return;
        }
        _soon = soon.Shown;
        Tell(new News
        {
            Kind = NewsKind.MyStrokeSoon, At = soon.Shown, Place = soon.Ball, Strength = soon.Impact, Turns = soon.BallSpin.Len / (2.0 * Math.PI),
            Ring = soon.Ring, Brush = soon.Brush, IsBlack = !soon.IsRed,
        });
    }

    private void Tell(in News news)
    {
        if (_newsCount == Room)
        {
            TryNews(out _); // Nobody listens. The oldest one goes.
        }
        _news[(_firstNews + _newsCount++) % Room] = news;
    }

    // ---------- What is seen ----------

    private void Draw(double shown, in BatPose bat)
    {
        _picture = new Picture { MyBat = bat, MyBatSolid = _track.Solid, MyTremble = _track.Trembles };
        bool isNextThere = HasNext && shown >= _feedAt - LiesFor;
        bool isInPlay = _ball != null && _isStruck && shown - _zero < _ball.CardTime; // One wants to see where it goes.
        if (isNextThere && !isInPlay)
        {
            _picture.HasBall = _picture.IsBallHeld = true;
            _picture.Ball = Mouth;
        }
        else if (_lying.HasBall)
        {
            _picture.HasBall = true;
            _picture.Ball = _lying.Ball;
            _picture.BallSpeed = _lying.Speed;
            _picture.BallSpin = _lying.Spin;
        }
        else if (_ball != null)
        {
            _picture.HasBall = true;
            _ball.At(shown - _zero, out _picture.Ball, out _picture.BallSpeed, out _picture.BallSpin);
            _picture.Ball = _lying.Drawn(shown, _picture.Ball);
        }
    }
}
