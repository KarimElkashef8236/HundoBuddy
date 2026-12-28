using System;

namespace HundoBuddy.Tennis;

/// <summary>My bat meets the ball, and my serve.</summary>
internal sealed partial class TennisMatch
{
    private const double DeafFor = 0.020;                    // Seconds. After that the bat may strike its own ball again.
    private const double FallsPast = 0.150;                  // Seconds. A ball that rolls off the bat falls past its rim.
    private const double LetsThrough = 0.1;                  // Seconds, for a ball that a guessed bat has let through.
    private const double FirstPlace = 0.15;                  // Metres behind the end line, until some strokes were seen.
    private const double ShortFlight = 0.25;                 // Seconds after the bounce, for a ball that never gets that far.
    private const double BeforeSecond = 0.15;                // Seconds from there to the second bounce, for a short ball.
    private const byte TossAgain = 20;
    private const double MostImpact = 31.0;

    private readonly Serve _serve;
    private readonly OutgoingBall _slide = new();
    private double _deafUntil = double.NegativeInfinity, _fallsPastUntil = double.NegativeInfinity;
    private V3 _palm;                                        // The free hand where it was seen last.

    /// <summary>1 when it lands for a return, and for a serve only without the net.</summary>
    private static bool IsGood(byte card, HitKind kind) => card == 0 || (card == 1 && kind != HitKind.Serve);

    /// <summary>Whether the friend may strike the ball that starts like this.</summary>
    private static bool IsForHim(byte card, HitKind kind) => kind == HitKind.Free ? ChainRules.GoesOver(card) : IsGood(card, kind);

    /// <summary>I have thrown the ball up, and it is still in the air.</summary>
    public bool IsTossing => _serve.State == BallHand.Tossed;

    /// <summary>The ball is in my free hand, not on the bat.</summary>
    public bool IsInPalm => _serve.State == BallHand.InHand && !_serve.IsOnBat;

    private bool IsTossPlayable => _serve.State == BallHand.Tossed && HasWord && _phase == Phase.Hold;

    /// <summary>Whether my bat has struck a ball since the last picture, and all that follows from it.</summary>
    private bool StrikeBall()
    {
        bool isToss = IsTossPlayable;
        if (!_track.MayStrike || (!isToss && !IsMyTurn))
        {
            StrikeOldBall();
            return false;
        }
        Flight ball = isToss ? _serve.Toss : LiveBall;
        double zero = isToss ? _serve.TossZero : LiveZero;
        if (!Touches(ball, zero, out Contact contact) || (contact.Shown < _fallsPastUntil && contact.IsBeside))
        {
            return false;
        }
        if (contact.Shown < _deafUntil)
        {
            return LieAtOnce(contact);
        }
        return isToss ? StrikeToss(contact) : IsFree ? StrikeFree(contact) : StrikeReturn(contact);
    }

    /// <summary>Whether my bat has met this ball since the last picture.</summary>
    private bool Touches(Flight ball, double zero, out Contact contact) =>
        _swing.Find(ball, zero, TennisNumbers.Rim(_help), _track.Lean(_help), out contact) && _track.GiveArmSpeed(ref contact);

    /// <summary>
    /// The call has come, but his ball still flies, and who swings at it wants to feel it. It happens in my picture only and
    /// changes nothing.
    /// </summary>
    private void StrikeOldBall()
    {
        if (_phase == Phase.Called && _drawn == Drawn.Incoming && _track.MayStrike && !_track.IsGuessed && _shown - _inZero < _in.End
            && Touches(_in, _inZero, out Contact contact) && Fly(contact, HitKind.Return))
        {
            TakeOff(contact, false);
        }
    }

    private bool StrikeReturn(in Contact contact)
    {
        if (JudgeUntil(contact.BallTime - TennisNumbers.Grace))
        {
            return true; // It was over before the bat came.
        }
        LetPass(contact.BallTime);
        double lands = _in.Lands;
        bool wouldLand = lands > contact.BallTime;
        var strike = new RefereeEvent
        {
            Kind = Fact.Hit, Who = Me, WouldLand = wouldLand,
            EarlyMs = wouldLand ? 1000.0 * (lands - contact.BallTime) : 0.0,
            IsOverTable = Math.Abs(contact.Ball.x) <= Ball.HalfLength && Math.Abs(contact.Ball.y) <= Ball.HalfWidth,
        };
        _look.CopyFrom(_preview);
        if (_look.Step(strike).Verdict == Verdict.None)
        {
            return Hit(contact, HitKind.Return, false);
        }
        if (_swing.IsGuessed)
        {
            return LetThrough(contact); // Nobody loses a point by a stroke that was only guessed.
        }
        StrikeDead(contact, HitKind.Return);
        SayEnd(new EndMessage
        {
            Passed = (byte)_passed, Fact = Fact.Hit, Who = Me, IsOverTable = strike.IsOverTable, WouldLand = strike.WouldLand,
            Where = contact.Ball,
        });
        return true;
    }

    /// <summary>The ball leaves my bat, and the friend has to play it.</summary>
    private bool Hit(in Contact contact, HitKind kind, bool wasNotReady)
    {
        bool isToss = _serve.State == BallHand.Tossed, isOwn = !isToss && IsLastHitMine; // Bounced on the bat, in free play.
        // A stroke that was only guessed may not cost a point. Without points it always counts: a ball that goes through the bat
        // is worse than one that flies off.
        if (!Fly(contact, kind) || (_swing.IsGuessed && kind != HitKind.Free && !IsGood(_spare.Card, kind)))
        {
            return LetThrough(contact);
        }
        var link = new ChainLink
        {
            Kind = LinkKind.Hit,
            Hit = new HitMessage
            {
                Launch = _spare.Start, BeforeTime = isToss ? 0.0 : contact.BallTime, Age = _shown - contact.Shown, Card = _spare.Card,
                Impact = (byte)Math.Round(Math.Min(MostImpact, contact.Impact)), WasNotReady = wasNotReady,
            },
        };
        if (!isToss && !isOwn)
        {
            _myPlaces.Add(Sides.Sign(Me) * contact.Ball.x - Ball.HalfLength);
        }
        bool isForHim = IsForHim(_spare.Card, kind);
        TakeOff(contact, isForHim);
        if (Say(ref link))
        {
            _chain.LastFlight = _out;
            _tripOf = isForHim ? link.Hit.N : (byte)0;
        }
        return true;
    }

    /// <summary>Works out in _spare how the ball flies on, with the numbers that the friend will read.</summary>
    private bool Fly(in Contact contact, HitKind kind)
    {
        if (!Stroke.Strike(contact, _bat, Me, kind, _help, out Launch launch, out _))
        {
            return false;
        }
        _spare.Compute(Codec.AsSent(launch));
        return true;
    }

    /// <summary>The ball in _spare is the one that I see from now on.</summary>
    /// <param name="isForHim">He may strike it, so it has to slide into his time.</param>
    private void TakeOff(in Contact contact, bool isForHim)
    {
        V3 drawn = _drawn == Drawn.Incoming ? _blend.Add(contact.Shown, contact.Ball) : contact.Ball;
        _blend.Start(contact.Shown, drawn, _spare.Start.P);
        (_out, _spare) = (_spare, _out);
        _outZero = contact.Shown;
        _deafUntil = contact.Shown + DeafFor;
        double lands = double.IsNaN(_out.Lands) ? _out.CardTime : _out.Lands; // Or it flies over his end.
        _slide.Start(_outZero, _trip, OutgoingBall.MeetTime(lands, StrikesAt(_out, lands)), isForHim);
        HushAfter(contact.Shown);
        _soonAt = double.NaN;
        Tell(new News
        {
            Kind = NewsKind.MyStroke, At = contact.Shown, Place = contact.Ball, Strength = contact.Impact, IsRim = contact.IsRim,
            Turns = TurnsOf(_out.Start), Ring = contact.Ring, Brush = contact.Brush, IsBlack = !contact.IsRed,
        });
        Show(Drawn.Outgoing, _out);
    }

    /// <summary>
    /// The ball time at which he will strike this one at the earliest, as far as one can tell. That is the place where he
    /// strikes early, not where he usually does, or half of his strokes would come before the ball is in his time. And a
    /// short ball has to be taken before it bounces again, however far behind his table he likes to stand.
    /// </summary>
    private double StrikesAt(Flight ball, double lands)
    {
        double time = ball.PassesAt(_hisPlaces.Count == 0 ? FirstPlace : _hisPlaces.Low);
        time = double.IsNaN(time) ? lands + ShortFlight : time;
        for (int i = 0; i < ball.EventCount; i++)
        {
            FlightEvent touch = ball.Event(i);
            if (touch.Time > lands && touch.What is not (Mark.Net or Mark.Past))
            {
                return Math.Min(time, touch.Time - BeforeSecond);
            }
        }
        return time;
    }

    /// <summary>A stroke that ends the rally. The ball still flies off, or it would look as if the bat had a hole.</summary>
    private void StrikeDead(in Contact contact, HitKind kind)
    {
        if (Fly(contact, kind))
        {
            TakeOff(contact, false);
        }
    }

    private bool LetThrough(in Contact contact)
    {
        _deafUntil = contact.Shown + LetsThrough;
        _wasLostNearBall |= _swing.IsGuessed;
        return false;
    }

    private static double TurnsOf(in Launch launch) => launch.W.Len / (2.0 * Math.PI);

    // ---------- The serve ----------

    /// <summary>Holds and throws the ball while it is my serve.</summary>
    private void HoldBall()
    {
        bool isMine = HasWord && _phase == Phase.Hold;
        bool mayServe = isMine && _isReady && _shown - _hisReadyAt < KeepsBall && !IsWaiting && _now >= _holdFrom;
        BallHand before = _serve.State;
        bool wasOnBat = _serve.IsOnBat;
        _serve.Allow(mayServe, isMine);
        _serve.Step(_shown, _input.Hand, _myBat, _input.BatTrigger);
        if (wasOnBat && _serve.State == BallHand.Tossed && _serve.Bat.HasRolledOff)
        {
            _fallsPastUntil = _shown + FallsPast;
        }
        TellHand(before, wasOnBat);
    }

    private bool StrikeToss(in Contact contact)
    {
        if (StrikeOwn(contact))
        {
            return true;
        }
        if (IsFree)
        {
            return ServeWith(contact, HitKind.Free); // Without a score even a ball that is dropped on the table is a serve.
        }
        byte why = _serve.Breach(contact);
        if (_swing.IsGuessed && (why != 0 || !Fly(contact, HitKind.Serve) || !IsGood(_spare.Card, HitKind.Serve)))
        {
            return LetThrough(contact);
        }
        if (why == 0)
        {
            return ServeWith(contact, HitKind.Serve);
        }
        StrikeDead(contact, HitKind.Serve);
        _serve.Struck();
        EndServe(why, true, contact.Ball);
        return true;
    }

    private bool ServeWith(in Contact contact, HitKind kind)
    {
        if (!Hit(contact, kind, kind == HitKind.Serve && !IsFriendReady))
        {
            return false;
        }
        _serve.Struck();
        return true;
    }

    /// <summary>The bat has let the toss through: the hand may take it back, or it comes down.</summary>
    private void CatchBall()
    {
        if (IsFree && IsMyTurn)
        {
            GrabFlying();
            return;
        }
        BallHand before = _serve.State;
        _serve.Catch(_shown, _input.Hand, _myBat);
        if (_serve.TakeEnd(out byte why) && why != 0 && !IsFree && HasWord && _phase == Phase.Hold)
        {
            // By strict rules a miss costs the point, but not when the controller was out of sight.
            bool wasLost = _track.LostWithin(_shown, _shown - _serve.TossZero) > 0.0;
            EndServe(wasLost ? TossAgain : why, false, _serve.Ball);
        }
        TellHand(before, false);
    }

    /// <summary>What a serve costs that never became one: it is played again, or by strict rules a warning or a point.</summary>
    private void EndServe(byte why, bool isStruck, V3 where)
    {
        Fact fact = isStruck && why != TossAgain ? Fact.Hit : Fact.Floor;
        _look.CopyFrom(Truth);
        _look.Step(new RefereeEvent { Kind = Fact.Toss, Who = Me });
        if (_look.Step(new RefereeEvent { Kind = fact, Who = Me, Why = why }).Verdict == Verdict.Again)
        {
            SayRule(new RuleMessage { What = RuleKind.Again, Who = Me, Why = why });
        }
        else
        {
            SayEnd(new EndMessage { IsTossed = true, Fact = fact, Who = Me, Breach = why, Where = where });
        }
    }

    /// <summary>Tells the hand when it gets the ball and when the ball leaves it.</summary>
    /// <param name="wasOnBat">It lay on the bat before, so no hand has thrown it.</param>
    private void TellHand(BallHand before, bool wasOnBat)
    {
        BallHand now = _serve.State;
        if (now == BallHand.None || (now == before && wasOnBat == _serve.IsOnBat))
        {
            return;
        }
        if (now == BallHand.Tossed)
        {
            if (!wasOnBat)
            {
                Tell(new News { Kind = NewsKind.BallThrown, At = _shown, Place = _serve.Ball, Strength = _serve.Toss.Start.V.Len });
            }
            Show(Drawn.InMyHand, _serve.Toss);
        }
        else
        {
            HushAfter(_shown);
            Tell(new News { Kind = NewsKind.BallTaken, At = _shown, Place = _serve.Ball });
            Show(Drawn.InMyHand, null);
        }
    }

    private HandMessage MyHand()
    {
        if (_input.Hand.IsTracked)
        {
            _palm = _input.Hand.Palm;
        }
        V3 speed = _input.Hand.IsTracked ? _input.Hand.Speed : default;
        if (_serve.State == BallHand.Tossed)
        {
            _serve.Toss.At(_shown - _serve.TossZero, out _, out speed, out _);
        }
        else if (_serve.IsOnBat)
        {
            speed = _serve.Bat.Speed;
        }
        return new HandMessage
        {
            Palm = _palm, Ball = _serve.State == BallHand.None ? _palm : _serve.Ball, BallSpeed = speed, State = _serve.State,
        };
    }
}
