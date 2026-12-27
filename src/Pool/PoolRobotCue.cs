using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// The computer player's cue as one sees it. While you play it is held upright, away from the table. For its own shot it is
/// carried round the table, comes down behind the cue ball, finds its line, strokes to and fro, stops for a moment and
/// strikes. RobotWalk knows the way round the table, and PoolDrone is the one that holds it.
///
/// Every place of a shot is worked out from the time, so it is the same at 36 and at 120 pictures a second. Where one of
/// these movements ends and the next one begins, it slides from the place where it was seen last.
/// </summary>
internal sealed class PoolRobotCue
{
    // Seconds.
    private static double _walkLeast = 0.3, _walkMost = 5, _comesDown = 0.85, _aims = 0.6, _strokes = 0.6, _goesBack = 0.5, _stops = 0.12, _stays = 0.5,
        _leaves = 1.35, _slides = 0.5, _holds = 5, _holdsQuickly = 2, _turnsAfter = 0.6, _fades = 0.25;

    // Metres: the fist from the tip and over the cloth while it is carried, the bridge from the ball, the tip from the ball
    // while it aims, the walk in a second when it knows its shot, and how far over the rail the cue comes in.
    private static double _fist = 1.08, _carried = 0.25, _bridge = 0.22, _waits = 0.022, _walks = 3.4;

    // Coming down has parts that overlap: the cue leans over, comes in over the table, and sinks to the cloth. On the way it
    // dips first and rises again, because it has to go under the lamp and over the rail.
    private static double _leansFrom = 0.1, _leansTill = 0.56, _movesFrom = 0.3, _movesTill = 0.8, _sinksFrom = 0.65, _dips = -0.03, _overRail = 0.14, _steepTakes = 1.8;

    // Radians that the line is off when it comes down, and how much it sways while it stands and waits.
    private static double _searches = 0.02, _sways = 0.012;

    private RobotWalk _round = new();
    private double _from, _way, _awayFrom, _speedFrom; // Along the way round the table when it set out for the shot, and how far that is.
    private bool _hasStood, _isSet, _isOut, _isQuick, _hasThought, _mayCrowd; // It has decided, and it has set out.
    private V3 _touch, _along, _leanFrom;
    private double _side, _high, _part, _speed, _back, _through, _arrives, _down, _walk, _aim, _stroke, _strikesAt;
    private double _zero, _posed, _rate, _heldFor, _heldHere; // When it set out, and the clock of that, which stands still while you are in its way.
    private double _vanishes, _fadesAt; // From when on it doesn't wait any more, and when it began to vanish.
    private bool _isHeld;
    private double _offFirst, _offUp, _beat, _began, _phase;
    private int _count, _luck;
    private V3 _seenGrip, _seenWay, _offGrip, _offWay; // How it was seen last, and how far that is from what begins now.
    private bool _isSeen, _begins;

    public PoolRobotCue(int seed)
    {
        _phase = 0.7 * (seed & 7);
    }

    /// <summary>What it knows of you. In each picture, before the cue is asked for.</summary>
    public void See(in RobotRoom room) => _round.See(room);

    /// <summary>A new match.</summary>
    /// <param name="before">The one of the last match: it goes on from where that one is. Null: there was none.</param>
    public void Enter(TablePlan table, PoolRobotCue before)
    {
        if (before == null || !before._isSeen)
        {
            _round.Enter(table);
            return;
        }
        // Only looked at: that match may be played on another time.
        _round = before._round.Copy();
        (_isSeen, _seenGrip, _seenWay) = (true, before._seenGrip, before._seenWay);
        if (before._isOut)
        {
            _round.Put(_round.At, _round.Away, 0);
        }
        _round.Leave();
        Round(table);
    }

    /// <summary>So often it was put somewhere else while you saw nothing.</summary>
    public int Jumps => _round.Jumps;

    /// <summary>Seconds after the strike until it carries its cue away again.</summary>
    public double Leaves => 2 * _through / _speed + _stays + _leaves * _down / _comesDown;

    /// <summary>Its turn begins. While it thinks, it already goes to where the cue ball lies.</summary>
    public void Leave(TablePlan table, double cueX, double cueY)
    {
        Round(table);
        Arrive();
        _round.Come(cueX, cueY);
        _hasStood = false;
    }

    // You have stepped into its way: it stops a step before you. When you stay there it goes round the other side. When you step
    // into its way again and again, it doesn't wait for ever, and it never goes through you either: it vanishes softly, and
    // comes up at the place of its shot.
    private void Hold(double seconds)
    {
        double step = Math.Max(0, Math.Min(0.1, seconds - _posed)), now = seconds - _zero, ends = Math.Min(_arrives, _walk - _down);
        _posed = seconds;
        if (now >= ends)
        {
            _isHeld = false;
            return;
        }
        if (step == 0)
        {
            return;
        }
        double left = _from + _way - _round.At;
        _isHeld = _round.IsMet(left, RobotWalk.Near, _mayCrowd);
        _heldFor += _isHeld ? step : 0;
        _heldHere = _isHeld ? _heldHere + step : 0;
        if (_isHeld && seconds > _vanishes && double.IsNaN(_fadesAt))
        {
            _fadesAt = seconds;
        }
        if (seconds - _fadesAt >= _fades)
        {
            _round.Jump(_from + _way, RobotWalk.Near);
            (_from, _way, _speedFrom, _awayFrom) = (_round.At, 0, 0, RobotWalk.Near);
            _zero = seconds - ends;
            _offGrip = _offWay = default;
            _isHeld = false;
            return;
        }
        if (_heldHere > _turnsAfter && _rate <= 0 && _round.WayTo(_from + _way) * left < 0)
        {
            SetOut();
            _heldHere = 0;
            _zero = seconds;
            return;
        }
        // When you still come nearer it goes back the way it came.
        double wanted = !_isHeld && double.IsNaN(_fadesAt) ? 1 : _isHeld && now > 0.1 && _round.IsClose ? -1 : 0;
        _rate += Math.Max(-5 * step, Math.Min(2.5 * step, wanted - _rate));
        _zero += step * (1 - _rate);
    }

    /// <summary>1, but for the moment in which it vanishes and comes up somewhere else.</summary>
    private double Solid(double seconds)
    {
        double since = (seconds - _fadesAt) / _fades;
        return since >= 0 && since < 2 ? Smooth(Math.Abs(since - 1)) : 1;
    }

    /// <summary>It would like to go on, and you don't let it by.</summary>
    public bool IsHeld => _isOut && _isHeld && _heldFor > 1;

    /// <summary>You stand where it has to stand for the shot that it has decided on.</summary>
    public bool IsInWay => _isSet && _round.IsInWay(_touch, Grip(_back), _along);

    /// <summary>A shot has been decided on.</summary>
    /// <param name="layout">With the cue ball where it is struck.</param>
    /// <param name="isQuick">Speed pool: the clock runs.</param>
    /// <param name="hasThought">It took its time already: a shorter look along the line, and never a third stroke.</param>
    /// <param name="chance">Any number: no two shots look alike.</param>
    public void Set(in PoolStrike strike, TablePlan table, TableBody body, PoolLayout layout, bool isQuick, bool hasThought,
        int chance)
    {
        Round(table);
        double cueX = layout.XOf(PoolBalls.Cue), cueY = layout.YOf(PoolBalls.Cue);
        _along = strike.Way;
        strike.Level(out double x, out double y);
        double level = _along.x * x + _along.y * y, down = -_along.z;
        double tip = CueKinds.Of(table.Kind, strike.Cue).TipRadius, reach = body.R + tip;
        _side = strike.SideMetres;
        _high = strike.HighMetres;
        _part = Math.Sqrt(_side * _side + _high * _high) / body.R;
        // Where the front of the tip meets the ball, as in PoolStrike.
        double before = tip - Math.Sqrt(Math.Max(0, reach * reach - _side * _side - _high * _high));
        _touch = new V3(cueX + _along.x * before + y * _side + down * x * _high, cueY + _along.y * before - x * _side + down * y * _high,
            body.R + _along.z * before + level * _high);
        _speed = strike.MetresPerSecond;
        _back = Math.Max(0.07, Math.Min(0.36, 0.06 + 0.055 * _speed));
        _through = Math.Max(0.06, Math.Min(0.22, 0.04 + 0.04 * _speed));

        if (down > 0.05)
        {
            _through = Math.Min(_through, Math.Max(0.02, (_touch.z - tip) / down)); // A steep cue stops at the cloth.
        }
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            // Nobody drives his cue through a ball that lies close in front.
            double ox = layout.XOf(ball) - cueX, oy = layout.YOf(ball) - cueY, ahead = ox * x + oy * y;
            bool isInWay = PoolBalls.Has(layout.On, ball) && ahead > 0 && Math.Abs(ox * y - oy * x) < body.R + tip;
            _through = isInWay ? Math.Min(_through, Math.Max(0.03, ahead - body.R)) : _through;
        }

        V3 fist = Grip(_back);
        _round.Come(fist.x, fist.y);
        // It never lifts itself out of the way of the cloth: only the first look along the line is off, and only sideways and up.
        _offFirst = _searches * ((chance >> 2 & 7) - 3.5) / 3.5;
        _offUp = 0.6 * _searches * ((chance >> 5 & 7) + 1) / 8;
        _beat = 0.85 + 0.3 * (chance >> 8 & 15) / 15;
        _isQuick = isQuick;
        _hasThought = hasThought;
        _luck = chance;
        _isSet = true;
        _isOut = _mayCrowd = false;
    }

    /// <summary>It has asked you to step aside, and you have stayed: it comes as near to you as this shot needs.</summary>
    public void Crowd() => _mayCrowd = true;

    /// <summary>From where it is now to the place of the shot. From here on the moment of the strike stands.</summary>
    private void SetOut()
    {
        double goal = _round.Goal(Grip(_back), _along);
        if (!_isSeen)
        {
            _round.Put(goal, RobotWalk.Near, 0); // No picture has shown it yet, so there is nowhere that it would have to come from.
        }
        _from = _round.At;
        _way = _round.WayTo(goal);
        _awayFrom = _round.Away;
        double far = Math.Abs(_way);
        _arrives = Math.Max(_walkLeast, Math.Min(_walkMost, 0.25 + far / _walks));
        _down = _comesDown * (1 + _steepTakes * Math.Max(0, -_along.z));
        _count = _isQuick ? 1 : 2 + (far < 0.6 && !_hasThought && (_luck & 3) != 0 ? 1 : 0);
        _aim = _hasThought ? 0.6 * _aims : _aims;
        _stroke = _strokes;
        if (_isQuick)
        {
            _arrives = 0.75 * _arrives;
            _down = 0.75 * _down;
            _aim = 0.2;
            _stroke = 0.45;
        }
        // As fast as it goes already, but never so fast that it would go too far.
        _speedFrom = Math.Max(-2 * far / _arrives, Math.Min(2 * far / _arrives, _round.Speed));
        _walk = _arrives + (1 - _movesFrom) * _down;
        _strikesAt = _walk + _aim + _count * _stroke + _goesBack + _stops + 2 * _back / _speed;
        _isOut = _begins = true;
    }

    private void Round(TablePlan table)
    {
        if (_round.Round(table))
        {
            _hasStood = _isSeen = _isSet = _isOut = false;
        }
    }

    /// <summary>What comes now goes on from where the last shot has left it.</summary>
    private void Arrive()
    {
        if (_isOut)
        {
            _round.Put(_round.At, _round.Away, 0);
        }
        _isSet = _isOut = false;
    }

    // ---------- Standing ----------

    public void Wait(double shown, TablePlan table, out CueView view)
    {
        Round(table);
        if (_isOut)
        {
            Arrive(); // That shot is over.
            _round.Leave();
        }
        if (!_hasStood)
        {
            _hasStood = _begins = true;
            _began = shown;
        }
        _round.Step(shown);
        double since = shown - _began, ramp = Smooth(since / 1.5);
        _leanFrom = new V3(ramp * _sways * Math.Sin(0.9 * shown + _phase), ramp * _sways * Math.Sin(0.63 * shown + 2 * _phase), 0);
        V3 grip = Stand(_round.At, _round.Away), way = Upright(_leanFrom);
        Slide(since, ref grip, ref way);
        view = View(CueState.InOneHand, grip, way);
        view.Behind = 1;
    }

    /// <summary>Its turn is over, or it was none: it goes back to where it waits.</summary>
    public void Rest() => _round.Leave();

    /// <summary>What begins now may begin somewhere else than where it was seen last. The difference fades away.</summary>
    /// <param name="since">Seconds since it began.</param>
    private void Slide(double since, ref V3 grip, ref V3 way)
    {
        if (_begins)
        {
            _begins = false;
            _offGrip = _isSeen ? _seenGrip - grip : default;
            _offWay = _isSeen ? _seenWay - way : default;
        }
        double left = 1 - Smooth(since / _slides);
        if (left > 0)
        {
            grip = V3.Add(grip, _offGrip, left);
            way = V3.Add(way, _offWay, left);
            way *= 1 / way.Len;
        }
        _isSeen = true;
        _seenGrip = grip;
        _seenWay = way;
    }

    private static V3 Upright(V3 lean)
    {
        double length = Math.Sqrt(1 + lean.x * lean.x + lean.y * lean.y);
        return new V3(lean.x / length, lean.y / length, 1 / length);
    }

    /// <summary>The fist when the cue is carried there.</summary>
    private V3 Stand(double at, double away)
    {
        _round.On(at, away, out double x, out double y);
        return new V3(x, y, _carried);
    }

    // ---------- The shot ----------

    /// <param name="seconds">Since the plan stood.</param>
    /// <param name="strikesAt">Always the same, but later when you were in its way.</param>
    public void Pose(double seconds, TablePlan table, PoolLayout layout, out CueView view, out double strikesAt)
    {
        if (!_isSet)
        {
            Wait(seconds, table, out view);
            strikesAt = double.PositiveInfinity;
            return;
        }
        if (!_isOut)
        {
            SetOut();
            (_zero, _posed, _rate, _heldFor, _heldHere, _fadesAt, _isHeld) = (seconds, seconds, 1, 0, 0, double.NaN, false);
            _vanishes = seconds + _arrives + (_isQuick ? _holdsQuickly : _holds);
        }
        Hold(seconds);
        strikesAt = _zero + _strikesAt;
        double solid = Solid(seconds);
        seconds -= _zero;
        _hasStood = false;
        double behind = Behind(seconds), over = seconds - _strikesAt - 2 * _through / _speed - _stays;
        V3 way = Way(seconds), grip = Grip(behind);
        if (way.x != _along.x || way.y != _along.y)
        {
            // While it still looks for its line, it turns about the bridge.
            double toBridge = _bridge - behind;
            V3 bridge = _touch - _along * _bridge;
            grip = V3.Add(bridge, way, toBridge - _fist);
        }
        double lies = seconds < _walk ? (seconds - _walk + _down) / _down : over > 0 ? 1 - over / (_leaves * _down / _comesDown) : 1;
        if (lies < 1)
        {
            double time = Math.Max(0, Math.Min(1, seconds / _arrives)), left = 1 - time, gone = Smooth(time);
            _round.Move(_from + _way * gone + _speedFrom * _arrives * time * left * left, RobotWalk.Near + (_awayFrom - RobotWalk.Near) * (1 - gone));
            V3 stand = Stand(_round.At, _round.Away);
            V3 upright = Upright(_leanFrom * left);
            double leans = Smooth((lies - _leansFrom) / (_leansTill - _leansFrom)), moves = Smooth((lies - _movesFrom) / (_movesTill - _movesFrom)),
                sinks = Smooth((lies - _sinksFrom) / (1 - _sinksFrom));
            double end = grip.z, low = stand.z + (_dips - stand.z) * Smooth(lies / 0.25);
            grip = V3.Add(stand, grip - stand, moves);
            way = Turned(upright, way, leans);
            // As high as it has to be for what is over the rail: the cue in front of the fist while its tip is up, and for a
            // steep shot the tip itself. The higher one of the two, without a corner in between.
            double level = Math.Sqrt(way.x * way.x + way.y * way.y);
            double high = _overRail - (way.z > 0 ? RobotWalk.Near * way.z / Math.Max(0.1, level) : _fist * way.z), apart = low - high;
            high += 0.5 * (apart + Math.Sqrt(apart * apart + 0.0016));
            grip.z = high + (end - high) * sinks;
        }
        Slide(seconds, ref grip, ref way);
        view = View(lies < 1 ? CueState.InOneHand : CueState.Planted, grip, way);
        view.Solid = solid;
        view.Behind = behind;
        view.Speed = (behind - Behind(seconds + 0.001)) / 0.001;
        if (lies >= 1)
        {
            view.Side = _side;
            view.High = _high;
            view.FromMiddle = _part;
        }
    }

    /// <summary>
    /// From one way to the other, evenly. For a steep shot that is far more than a quarter of a turn, and on the straight
    /// line between the two nearly all of it would come at once.
    /// </summary>
    private static V3 Turned(V3 from, V3 to, double share)
    {
        double whole = Math.Acos(Math.Max(-1, Math.Min(1, V3.Dot(from, to)))), sin = Math.Sin(whole);
        return sin > 1e-3 ? V3.Add(from * (Math.Sin((1 - share) * whole) / sin), to, Math.Sin(share * whole) / sin) : share < 0.5 ? from : to;
    }

    /// <summary>The fist when the tip is so far behind the ball.</summary>
    private V3 Grip(double behind) => V3.Add(_touch, _along, -behind - _fist);

    private V3 Way(double seconds)
    {
        double begins = _walk - 0.5 * _down, found = (seconds - begins) / (0.5 * _down + _aim + 0.5 * _stroke), left = 1 - Smooth(found);
        if (left <= 0)
        {
            return _along;
        }
        double level = Math.Sqrt(_along.x * _along.x + _along.y * _along.y), aside = left * _offFirst;
        V3 way = _along + new V3(-_along.y / level * aside, _along.x / level * aside, -left * _offUp);
        return way * (1 / way.Len);
    }

    /// <summary>Metres of the tip behind the place where it meets the ball.</summary>
    private double Behind(double seconds)
    {
        double strokes = _walk + _aim, back = strokes + _count * _stroke, forward = _strikesAt - 2 * _back / _speed;
        if (seconds < strokes)
        {
            return _waits + 0.05 * (1 - Smooth((seconds - _walk + 0.4 * _down) / (0.4 * _down + _aim)));
        }
        if (seconds < back)
        {
            // Not each one is as long as the last.
            double at = (seconds - strokes) / _stroke, one = Math.Floor(at), far = _back * (0.55 + 0.2 * _beat * (one % 2));
            return _waits + 0.5 * far * (1 - Math.Cos(2 * Math.PI * (at - one)));
        }
        if (seconds < forward)
        {
            return _waits + (_back - _waits) * Smooth((seconds - back) / _goesBack);
        }
        double after = seconds - _strikesAt;
        if (after < 0)
        {
            return _back * (1 - Square(1 + after * _speed / (2 * _back))); // Evenly faster, up to the speed of the strike.
        }
        double stops = 2 * _through / _speed, share = Math.Min(1, after / stops);
        return -_through * share * (2 - share);
    }

    private static double Square(double value) => value * value;

    private static CueView View(CueState state, V3 grip, V3 way) => new()
    {
        State = state, Way = way, Grip = grip, Tip = V3.Add(grip, way, _fist), Bridge = V3.Add(grip, way, _fist - _bridge), Solid = 1,
    };

    private static double Smooth(double share)
    {
        share = Math.Max(0, Math.Min(1, share));
        return share * share * (3 - 2 * share);
    }
}
