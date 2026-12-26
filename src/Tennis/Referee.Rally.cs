namespace HundoBuddy.Tennis;

/// <summary>What happens to the ball, and what it means: in a match, in free play and with the ball machine.</summary>
internal sealed partial class Referee
{
    /// <summary>The ball waits in a hand. Whatever is known of the last rally is gone, but not the call on the board.</summary>
    private void Hold()
    {
        _now.Phase = Phase.Hold;
        _now.Striker = Side.None;
        _now.IsNet = _now.IsUnready = false;
        _now.GoesOver = true;
        _now.Excuse = 0;
        _now.Strokes = _now.Landed = _now.Kmh = 0;
        // Both count as ready again. Otherwise one "not ready" would make every later serve a let. Only a break empties it.
        _now.IsReadyA = _now.IsReadyB = true;
    }

    private void Toss()
    {
        _now.Phase = Phase.Toss;
        _now.LastCall = default;
    }

    /// <summary>The rally is decided.</summary>
    /// <param name="winner">None: a let.</param>
    private Call End(Side winner, byte why)
    {
        if (Rules.Mode != PlayMode.Match)
        {
            _now.Phase = Phase.Called;
            _now.Rallies++;
            _now.Result = Side.None;
            KeepLongest();
            return Say(Verdict.RallyOver, Side.None, why);
        }
        bool isBadServe = (_now.Phase is Phase.Served or Phase.Cross) && winner != Side.None && winner != _now.Striker;
        if (isBadServe && Rules.Serve == ServeRules.Easy && !_now.IsSecond)
        {
            Hold();
            _now.IsSecond = true; // As in tennis: the first bad serve of a point is played again.
            return Say(Verdict.Again, Side.None, why);
        }
        if (winner != Side.None)
        {
            if (winner == _now.Striker && _now.Strokes == 1 && _now.Landed == 1)
            {
                _now.AcesA += winner == Side.A ? 1 : 0;
                _now.AcesB += winner == Side.B ? 1 : 0;
            }
            _points.Add(winner);
            _now.IsSecond = false;
        }
        _now.Phase = Phase.Called;
        _now.Rallies++;
        _now.Result = winner;
        KeepLongest();
        return Say(winner == Side.None ? Verdict.Let : Verdict.Point, winner, why);
    }

    private void KeepLongest()
    {
        if (_now.Landed > _now.Longest)
        {
            _now.Longest = _now.Landed;
        }
    }

    // ---------- A match ----------

    /// <summary>The server's own PC has judged the toss and the strike. All that is left is what it costs.</summary>
    private Call Tossed(in RefereeEvent e)
    {
        Side server = Score.Server;
        bool isStrict = Rules.Serve == ServeRules.Strict;
        switch (e.Kind)
        {
            case Fact.Hit when e.Who == server:
                if (e.Why == 0)
                {
                    _now.Phase = Phase.Served;
                    _now.Striker = server;
                    _now.Strokes = 1;
                    _now.Kmh = e.Kmh;
                    _now.IsUnready = !IsReady(Sides.Other(server));
                    return default;
                }
                if (!isStrict)
                {
                    Hold();
                    return Say(Verdict.Again, Side.None, e.Why);
                }
                if (IsWarned(server))
                {
                    return End(Sides.Other(server), e.Why);
                }
                End(Side.None, e.Why);
                _now.IsWarnedA |= server == Side.A;
                _now.IsWarnedB |= server == Side.B;
                return Say(Verdict.Warning, server, e.Why);
            case Fact.Catch when e.Who != server:
                return default;
            case Fact.Court or Fact.Net or Fact.TableSide or Fact.Floor or Fact.Catch:
                if (isStrict && e.Why == ServeMissed && _now.Excuse == 0)
                {
                    return End(Sides.Other(server), ServeMissed);
                }
                Hold();
                return Say(Verdict.Again, Side.None, TossAgain);
            case Fact.Excuse:
                _now.Excuse = e.Why;
                return default;
            default:
                return default;
        }
    }

    /// <summary>x is who hit last, y is who has to hit next.</summary>
    private Call Rally(in RefereeEvent e)
    {
        Side x = _now.Striker, y = Opponent;
        switch (e.Kind)
        {
            case Fact.Excuse:
                if (e.Who == y)
                {
                    _now.Excuse = e.Why;
                }
                return default;
            case Fact.Hit or Fact.Catch:
                return Touched(e, x, y);
        }
        bool isPast = e.Kind == Fact.Past && e.Who == y;
        switch (_now.Phase)
        {
            case Phase.Served: // It has to touch x's court. After anything else no way leads back to a good serve.
                if (e.Kind == Fact.Court && e.Who == x)
                {
                    _now.Phase = Phase.Cross;
                    return default;
                }
                return e.Kind == Fact.Court ? End(y, ServeOtherSide)
                    : e.Kind == Fact.Net ? End(y, ServeNet)
                    : e.Kind is Fact.TableSide or Fact.Floor || isPast ? End(y, ServeOut)
                    : default;
            case Phase.Cross: // It has to touch y's court.
                if (e.Kind == Fact.Net)
                {
                    _now.IsNet = true;
                    return default;
                }
                if (e.Kind == Fact.Court && e.Who == y)
                {
                    if (_now.IsNet)
                    {
                        return End(Side.None, LetNet);
                    }
                    Land();
                    return default;
                }
                return e.Kind == Fact.Court ? End(y, _now.IsNet ? ServeNet : ServeTwice)
                    : e.Kind is Fact.TableSide or Fact.Floor || isPast ? End(y, NotOver())
                    : default;
            case Phase.In: // It touched y's court. y has to hit it.
                return e.Kind == Fact.Court ? Lose(e.Who == y ? DoubleBounce : WentBack)
                    : e.Kind is Fact.TableSide or Fact.Floor ? Lose(NotReturned)
                    : default;
            default: // Fly: x returned it, and it has to touch y's court.
                if (e.Kind == Fact.Net)
                {
                    _now.IsNet = true;
                    return default;
                }
                if (e.Kind == Fact.Court && e.Who == y)
                {
                    Land();
                    return default;
                }
                return e.Kind == Fact.Court ? End(y, _now.IsNet ? Net : OwnSide)
                    : e.Kind == Fact.TableSide ? End(y, TableSide)
                    : e.Kind == Fact.Floor || isPast ? End(y, NotOver())
                    : default;
        }
    }

    /// <summary>A bat meets the ball, or a hand does.</summary>
    private Call Touched(in RefereeEvent e, Side x, Side y)
    {
        bool isHit = e.Kind == Fact.Hit;
        if (e.Who == x)
        {
            return isHit ? default : End(y, Caught); // Hitting it twice is only a fault when it is done on purpose.
        }
        if (_now.Phase == Phase.In)
        {
            if (isHit)
            {
                Strike(e);
                return default;
            }
            return Lose(Caught);
        }
        if (isHit && e.WouldLand && e.EarlyMs <= GraceMs)
        {
            Call bounce = Rally(new RefereeEvent { Kind = Fact.Court, Who = y });
            if (_now.Phase == Phase.In)
            {
                Strike(e);
            }
            return bounce;
        }
        if (!e.IsOverTable && !e.WouldLand)
        {
            return End(y, NotOver()); // The ball was out already.
        }
        return _now.Phase == Phase.Cross && _now.IsNet ? End(Side.None, LetNet) : End(x, TooEarly);
    }

    private void Strike(in RefereeEvent e)
    {
        _now.Phase = Phase.Fly;
        _now.Striker = e.Who;
        _now.IsNet = false;
        _now.Excuse = 0; // Whoever got the ball back needs none.
        _now.Strokes++;
        _now.Kmh = e.Kmh;
    }

    /// <summary>The ball touched the other court, as it should.</summary>
    private void Land()
    {
        _now.Phase = Phase.In;
        _now.IsNet = false;
        _now.Landed++;
        if (_now.Kmh > _now.FastestKmh && _now.Kmh <= FastestPossible)
        {
            _now.FastestKmh = _now.Kmh;
            _now.FastestBy = _now.Striker;
        }
    }

    /// <summary>The ball was good and didn't come back, unless something outside of the game was to blame.</summary>
    private Call Lose(byte why) =>
        _now.IsUnready && _now.Strokes == 1 ? End(Side.None, LetNotReady)
        : _now.Excuse != 0 ? End(Side.None, _now.Excuse)
        : End(_now.Striker, why);

    /// <summary>Why the last stroke didn't get to the other side.</summary>
    private byte NotOver() => _now.Phase is Phase.Served or Phase.Cross
        ? _now.IsNet ? ServeNet : ServeOut
        : _now.IsNet ? Net : Out;

    // ---------- Without a score ----------

    /// <summary>
    /// Nothing is ever a fault. A ball belongs to the side where it died, and a stroke that doesn't go over the net leaves the
    /// word with whoever struck.
    /// </summary>
    private Call FreePlay(in RefereeEvent e)
    {
        if (_now.Phase is Phase.Hold or Phase.Called)
        {
            if (e.Kind == Fact.Toss && e.Who == Word)
            {
                Hold();
                Toss();
            }
            else if (e.Kind == Fact.TakeBall && e.Who != Side.None)
            {
                Hold();
                _now.Holder = e.Who;
            }
            return default;
        }
        switch (e.Kind)
        {
            case Fact.Floor or Fact.Catch:
                Side holder = e.Who == Side.None ? Word : e.Who;
                Call over = End(Side.None, 0);
                Hold();
                _now.Holder = holder;
                return over;
            case Fact.Hit when e.Who == Word:
                bool isServe = _now.Phase == Phase.Toss;
                if (!isServe && !(_now.Phase == Phase.In && e.Who == Opponent))
                {
                    CountAnew();
                }
                Strike(e);
                _now.Phase = isServe ? Phase.Served : Phase.Fly;
                _now.GoesOver = e.GoesOver;
                return default;
            case Fact.Court when _now.Striker != Side.None:
                if (e.Who == Opponent && _now.Phase != Phase.In)
                {
                    Land();
                    return default;
                }
                if (e.Who != _now.Striker || _now.Phase != Phase.Served) // A serve may touch the own side first.
                {
                    CountAnew();
                }
                _now.Phase = Phase.Cross;
                return default;
            default:
                return default;
        }
    }

    private void CountAnew()
    {
        KeepLongest();
        _now.Strokes = _now.Landed = 0;
    }

    /// <summary>One ball of the ball machine. It stands at the Holder's end, and only the other one plays.</summary>
    private Call FromMachine(in RefereeEvent e)
    {
        if (e.Kind == Fact.Feed)
        {
            Hold();
            _now.Phase = Phase.Fly;
            _now.Holder = _now.Striker = e.Who == Side.A ? Side.A : Side.B;
            _now.Strokes = 1;
            _now.LastCall = default;
            return default;
        }
        if (!IsRally)
        {
            return default;
        }
        Side machine = _now.Holder, player = Sides.Other(machine);
        if (_now.Striker == machine)
        {
            switch (e.Kind)
            {
                case Fact.Court when _now.Phase == Phase.Fly:
                    _now.Phase = e.Who == player ? Phase.In : Phase.Fly; // It may serve, too.
                    return default;
                case Fact.Hit:
                    if (_now.Phase != Phase.In)
                    {
                        return End(Side.None, TooEarly);
                    }
                    Strike(e);
                    return default;
                case Fact.Court or Fact.Floor or Fact.TableSide:
                    return End(Side.None, Missed);
                default:
                    return default;
            }
        }
        switch (e.Kind)
        {
            case Fact.Net:
                _now.IsNet = true;
                return default;
            case Fact.Court when e.Who == machine:
                Land();
                End(Side.None, 0);
                return Say(Verdict.Good, player, 0);
            case Fact.Court:
                return End(Side.None, OwnSide);
            case Fact.Floor or Fact.TableSide or Fact.Past:
                return End(Side.None, NotOver());
            default:
                return default;
        }
    }
}
