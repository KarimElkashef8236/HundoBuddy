using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>What the computer knows of you and of the room, in the axes of the table. Empty: it is alone in a wide one.</summary>
internal struct RobotRoom
{
    public bool HasEyes, HasCue, HasPanel, HasBoard;

    /// <summary>0 in the hall, 1 in the ship, and in between while one of them becomes the other. See RoomShift.</summary>
    public double Aboard;

    /// <summary>Your eyes, the front of your cue and the way to it, and the middle of the panel.</summary>
    public V3 Eyes, Tip, Way, Panel;

    /// <summary>What you look at: usually the cue ball. And the score board at the other end.</summary>
    public V3 Ball, Board;

    /// <summary>Goes up when you are put somewhere else in a blink.</summary>
    public int Jumps;
}

/// <summary>
/// The surroundings may be changed while it plays. Then the new walls and the launcher don't jump at it: they come from where
/// the old ones were, in a moment, and push it softly to where there is room. Pure.
/// </summary>
internal sealed class RoomShift
{
    private static double _takes = 0.8; // Seconds.

    private double _share = double.NaN;

    /// <summary>For RobotRoom.Aboard, once for each picture.</summary>
    /// <param name="seconds">Since the last one. Below 0: nobody has looked for a while.</param>
    public double Step(bool isAboard, double seconds)
    {
        double to = isAboard ? 1 : 0, step = Math.Max(0, seconds) / _takes;
        _share = double.IsNaN(_share) || seconds < 0 ? to : _share + Math.Max(-step, Math.Min(step, to - _share));
        return PoolLookSums.Eased(_share);
    }
}

/// <summary>
/// How the computer goes round the table, and where it waits while you play: a step back from the table, never where you
/// stand, never between you and the balls, and as seldom as it can somewhere else than before. It goes round the side on
/// which you aren't. All of it is a line round the table: so many metres along, and so far away from its edge. Pure.
/// </summary>
internal sealed class RobotWalk
{
    /// <summary>From the outer edge of the table to its cue: when it plays, and when it waits. Metres.</summary>
    internal static double Near = 0.27, Far = 0.75;

    /// <summary>How far its body is beside the cue that it carries.</summary>
    internal const double Beside = 0.24;

    // Half of the floor on which it can be, from the middle: in the hall, and in the ship. There the launcher stands at one
    // side. Its own size is taken off already.
    private static double _roomX = 3.25, _roomY = 2.40, _aboardX = 2.50, _aboardBack = -1.58, _aboardFront = 1.31;

    private static double _paces = 1.6, _hurries = 3.0, _speedsUp = 6.0, _sidles = 0.9; // Metres a second, and that a second.
    private static double _keeps = 1.6, _least = 0.9, _passes = 0.75, _clearOfCue = 0.6; // Metres from you, and from your cue.
    private static double _meets = 0.7, _lets = 0.08, _asks = 0.42, _crowds = 0.62; // Metres from you: see IsMet, IsInWay and Goal.
    private static double _looksEvery = 0.25, _calm = 0.5;     // Seconds, and how much better another place has to be.
    private static double _hidesFor = 2, _boardHalf = 0.65;    // Seconds that its cue may be in front of the score board, and half of that in metres.
    private const int Places = 72;
    private const double Corner = 0.5; // A corner is as round as it is far from the table, but on the way it counts as if it were this.

    private double _halfX, _halfY, _at, _speed, _away, _to, _goal, _left, _nextLook, _last = double.NaN, _hides;
    private bool _hasPlace, _isComing, _isInWay, _isNew, _isMet;
    private RobotRoom _room;

    /// <summary>Metres along the way round the table, how fast that changes, and how far from its edge.</summary>
    public double At => _at;
    public double Speed => _speed;
    public double Away => _away;

    /// <summary>So often it was put somewhere else in a blink.</summary>
    public int Jumps { get; private set; }

    /// <summary>Another table: it begins at its foot. You stand at the head.</summary>
    /// <returns>True when it is another one.</returns>
    public bool Round(TablePlan table)
    {
        double x = 0.5 * table.OuterLength, y = 0.5 * table.OuterWidth;
        if (x == _halfX && y == _halfY)
        {
            return false;
        }
        (_halfX, _halfY) = (x, y);
        _away = Far;
        _at = _to = _goal = _halfY; // The first corner to the left of the foot.
        _speed = _left = 0;
        _hasPlace = _isComing = false;
        return true;
    }

    /// <summary>A match begins, and nobody has seen it yet: as soon as it knows where you are, it stands where it is out of your way.</summary>
    public void Enter(TablePlan table)
    {
        Round(table);
        _isNew = true;
    }

    /// <summary>The same place and speed, for the next match.</summary>
    public RobotWalk Copy() => (RobotWalk)MemberwiseClone();

    public void See(in RobotRoom room)
    {
        bool isJump = room.Jumps != _room.Jumps && _room.HasEyes;
        _room = room;
        if (_isNew && room.HasEyes)
        {
            _isNew = false;
            _at = _to = Best();
            _left = 0;
            return;
        }
        if (isJump)
        {
            _nextLook = double.NegativeInfinity;
        }
        if (!isJump || _isComing || _halfX == 0 || Cost(_at, Far) < 5)
        {
            return;
        }
        // You came down where it stands. Both of you see nothing in that moment, so it can just be somewhere else.
        _at = _to = Best();
        _away = Far;
        _speed = _left = 0;
        Jumps++;
    }

    // ---------- Going ----------

    /// <summary>To its place, or to the place from which it will play.</summary>
    /// <param name="shown">Any clock that goes on evenly.</param>
    public void Step(double shown)
    {
        double seconds = shown - _last;
        _last = shown;
        seconds = seconds > 0 && seconds < 0.5 ? seconds : 0;
        _isMet = IsMet(_left, _isComing ? Near + 0.2 : Far, false);
        _hides = !_isComing && _room.HasBoard && HidesBoard(_at, _away) ? _hides + seconds : 0;
        if (_isComing)
        {
            Aim(Kept(_goal));
        }
        else if (!_hasPlace || shown >= _nextLook || shown < _nextLook - 1)
        {
            _nextLook = shown + _looksEvery;
            Choose();
        }
        // In steps that are always small, so it goes alike at every rate of pictures.
        for (int left = Math.Max(1, (int)Math.Ceiling(seconds / 0.01)), i = left; i > 0; i--)
        {
            Go(seconds / left);
        }
    }

    private void Go(double seconds)
    {
        double most = _isMet ? 0 : _isComing || _isInWay ? _hurries : _paces; // It stops before you, and never goes through you.
        double far = Math.Abs(_left), wanted = Math.Sign(_left) * Math.Min(most, Math.Sqrt(1.2 * _speedsUp * far));
        double change = _speedsUp * seconds;
        _speed += Math.Max(-change, Math.Min(change, wanted - _speed));
        double step = _speed * seconds;
        if (Math.Abs(step) >= far && far < 0.002)
        {
            step = _left;
            _speed = 0;
        }
        _at += step;
        _left -= step;
        // It steps back when it has arrived, and comes nearer while it goes.
        double off = (_isComing ? Near + 0.2 : Far) - _away;
        _away += off * (1 - Math.Exp(-seconds * 3)) * Math.Min(1, _sidles * 3 / Math.Max(1e-6, Math.Abs(off) * 3 + 1));
    }

    /// <summary>Its turn has begun: to this place.</summary>
    public void Come(double x, double y)
    {
        _isComing = true;
        _goal = Nearest(x, y);
        Aim(Kept(_goal));
    }

    /// <summary>Its turn is over.</summary>
    public void Leave()
    {
        _nextLook = _isComing ? double.NegativeInfinity : _nextLook;
        _hasPlace &= !_isComing;
        _isComing = false;
    }

    /// <summary>For the last way to its shot, which goes by the clock of the shot: from here, so far, round the free side.</summary>
    /// <param name="to">See <see cref="Goal"/>.</param>
    public double WayTo(double to) => Free(to, Near);

    /// <summary>
    /// Where it stands for a shot. Close to you it goes a little to the side for that: its cue comes in over the table from
    /// there just as well.
    /// </summary>
    /// <param name="fist">Where its hand will be, and the way of the cue.</param>
    public double Goal(V3 fist, V3 way)
    {
        double goal = Nearest(fist.x, fist.y), best = goal, most = _room.HasEyes ? ToStand(goal, way) : 9;
        for (double off = 0.05; off < 0.42 && most < _crowds; off += 0.05)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                double far = ToStand(goal + side * off, way);
                (best, most) = far > most ? (goal + side * off, far) : (best, most);
            }
        }
        return best;
    }

    // From you to where it stands for a shot. Its cue leans over from there, and that may come past you a little nearer.
    private double ToStand(double at, V3 way)
    {
        On(at, Near, out double x, out double y);
        var stands = new V3(x, y, 0);
        return Math.Min(FromYou(at, Near), 0.15 + ToLine(V3.Add(stands, way, -0.45), V3.Add(stands, way, 1.1), _room.Eyes.x, _room.Eyes.y));
    }

    /// <summary>On its last way it is there now.</summary>
    public void Move(double at, double away) => (_at, _away) = (at, away);

    /// <summary>It is somewhere else now, and nobody has seen how it got there.</summary>
    public void Jump(double at, double away)
    {
        Move(at, away);
        Jumps++;
    }

    /// <summary>It stands there now.</summary>
    public void Put(double at, double away, double speed)
    {
        _at = at;
        _away = away;
        _speed = speed;
        _left = 0;
        _to = at;
        _hasPlace = false;
        _last = double.NaN;
        _nextLook = double.NegativeInfinity;
    }

    private void Aim(double to)
    {
        if (!_isMet && Math.Abs(Shorter(to - _to)) < 0.03 && Math.Abs(Shorter(_at + _left - to)) < 0.05)
        {
            return; // It is on its way there already, and you don't stand in it.
        }
        _to = to;
        _left = Free(to, _away);
    }

    // ---------- Where to ----------

    private void Choose()
    {
        double best = Best();
        _isInWay = Cost(_at, Far) >= 5;
        // It stays where it is, or goes on to where it is going, as long as that is good.
        if (!_hasPlace || ((Cost(_to, Far) > 3 || Blocked(_left, _away)) && Cost(best, Far) + Way(best) < Cost(_to, Far) + Way(_to) - _calm))
        {
            Aim(best);
        }
        _hasPlace = true;
    }

    private double Best()
    {
        double best = double.MaxValue, at = _to;
        for (int i = 0; i < Places; i++)
        {
            double place = Whole * i / Places, cost = Cost(place, Far) + Way(place);
            if (cost < best)
            {
                (best, at) = (cost, place);
            }
        }
        return at;
    }

    /// <summary>What it costs to go there: a little for each metre, and much to go by where you are.</summary>
    private double Way(double to)
    {
        double left = Free(to, _away);
        return 0.12 * Math.Abs(left) + (Blocked(left, _away) ? 6 : 0);
    }

    /// <summary>How bad it is to stand there while you play. Below 1 it is good, from 5 on nobody would.</summary>
    private double Cost(double at, double away)
    {
        On(at, away, out double x, out double y);
        Body(_halfX, _halfY, _room.Aboard, x, y, out double bodyX, out double bodyY);
        // The corners are where nobody plays from.
        double cost = 0.5 * Math.Min(1, Math.Sqrt(Square(Math.Max(0, _halfX - Math.Abs(bodyX))) + Square(Math.Max(0, _halfY - Math.Abs(bodyY)))));
        if (_room.HasEyes)
        {
            double far = Math.Min(Apart(_room.Eyes, x, y), Apart(_room.Eyes, bodyX, bodyY));
            cost += far < _least ? 20 + 20 * (_least - far) : 4 * Square(Math.Max(0, _keeps - far));
            // Between your eyes and the balls.
            double hides = Math.Min(ToLine(_room.Eyes, _room.Ball, bodyX, bodyY), ToLine(_room.Eyes, default, bodyX, bodyY));
            cost += hides < 0.45 ? 8 : 0;
            // Its cue in front of the score board. For a moment no reason to go away, but there are better places.
            cost += _room.HasBoard && ToLine(_room.Eyes, _room.Board, x, y) < 0.6 ? 0.8 : 0;
            cost += _hides > _hidesFor && HidesBoard(at, away) ? 3 : 0;
        }
        if (_room.HasCue)
        {
            V3 ahead = V3.Add(_room.Tip, _room.Way, 4);
            double beside = Math.Min(ToMyCue(x, y), ToMyCue(bodyX, bodyY));
            cost += beside < _clearOfCue ? 10 : 0;
            cost += ToLine(_room.Tip, ahead, bodyX, bodyY) < 0.35 ? 0.7 : 0; // Nobody likes somebody right behind his pocket.
        }
        if (_room.HasPanel)
        {
            double far = Math.Min(Apart(_room.Panel, x, y), Apart(_room.Panel, bodyX, bodyY));
            cost += far < 0.6 ? 10 : 0;
        }
        return cost;
    }

    /// <summary>As near to this place as it comes without crowding you.</summary>
    private double Kept(double goal)
    {
        for (double off = 0; off < 0.5 * Whole && _room.HasEyes; off += 0.1)
        {
            // Back the way it came first.
            double side = Shorter(_at - goal) < 0 ? -off : off;
            for (int i = 0; i < 2; i++, side = -side)
            {
                if (IsApart(goal + side, _away, _least))
                {
                    return goal + side;
                }
            }
        }
        return goal;
    }

    private bool IsApart(double at, double away, double least)
    {
        On(at, away, out double x, out double y);
        Body(_halfX, _halfY, _room.Aboard, x, y, out double bodyX, out double bodyY);
        return Math.Min(Apart(_room.Eyes, x, y), Apart(_room.Eyes, bodyX, bodyY)) >= least
            && (!_room.HasCue || _isComing || Math.Min(ToMyCue(x, y), ToMyCue(bodyX, bodyY)) >= 0.45)
            && (!_room.HasPanel || Math.Min(Apart(_room.Panel, x, y), Apart(_room.Panel, bodyX, bodyY)) >= 0.45);
    }

    /// <summary>
    /// The way there, along the line: the shorter one, or the other one when you stand in it. When you stand where it wants to
    /// go, both of them end at you, but only one of them would go through you.
    /// </summary>
    /// <param name="away">How far from the table it will be there.</param>
    private double Free(double to, double away)
    {
        double shorter = Shorter(to - _at), longer = shorter > 0 ? shorter - Whole : shorter + Whole;
        return !Blocked(shorter, away) || (Blocked(longer, away) && Least(longer, away) < Least(shorter, away) + 0.05) ? shorter : longer;
    }

    /// <summary>How near to you it comes on this way.</summary>
    private double Least(double way, double away)
    {
        double least = FromYou(_at + way, away), far = Math.Abs(way);
        for (double gone = 0; gone < far; gone += 0.1)
        {
            least = Math.Min(least, FromYou(_at + Math.Sign(way) * gone, Then(gone / far, away)));
        }
        return least;
    }

    // How far from the table it is after a part of its way.
    private double Then(double share, double away) => _away + (away - _away) * share;

    private bool Blocked(double way, double away)
    {
        if (!_room.HasEyes)
        {
            return false;
        }
        double far = Math.Abs(way), sign = Math.Sign(way);
        bool isOut = false; // Whoever stands close to you already may go away from you.
        for (double gone = 0; gone < far; gone += 0.15)
        {
            bool isApart = IsApart(_at + sign * gone, Then(gone / far, away), _passes);
            isOut |= isApart;
            if (!isApart && (isOut || gone > 0.6))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>You are right in front of it on this way.</summary>
    /// <param name="left">So far it still has to go, and so far from the table it will be there.</param>
    /// <param name="mayCrowd">You know that it has to go where you stand, and have stayed there.</param>
    public bool IsMet(double left, double away, bool mayCrowd)
    {
        if (!_room.HasEyes)
        {
            return false;
        }
        double sign = Math.Sign(left), now = FromYou(_at, _away), far = Math.Abs(left), there = FromYou(_at + left, away);
        if (now < 0.35)
        {
            return false; // You have walked into it. Any way is a way out now, and Free has found the shorter one.
        }
        // As near as it has to stand to you in the end it may come on the way.
        double most = mayCrowd || there >= _asks ? Math.Min(_meets, there - _lets) : _meets;
        for (double gone = 0.1; gone < Math.Min(1.1, far); gone += 0.1)
        {
            double then = FromYou(_at + sign * gone, Then(gone / far, away));
            if (then < most && then < now - 0.05)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>You are too near to it where it is.</summary>
    public bool IsClose => _room.HasEyes && FromYou(_at, _away) < 0.62;

    /// <summary>The cue or the body of the drone would hide the score board from you.</summary>
    private bool HidesBoard(double at, double away)
    {
        On(at, away, out double x, out double y);
        Body(_halfX, _halfY, _room.Aboard, x, y, out double bodyX, out double bodyY);
        return Hides(x, y, 0.02) || Hides(bodyX, bodyY, 0.17);
    }

    private bool Hides(double x, double y, double radius)
    {
        double wayX = _room.Board.x - _room.Eyes.x, wayY = _room.Board.y - _room.Eyes.y;
        double share = ((x - _room.Eyes.x) * wayX + (y - _room.Eyes.y) * wayY) / Math.Max(1e-6, wayX * wayX + wayY * wayY);
        return share > 0 && share < 1 && ToLine(_room.Eyes, _room.Board, x, y) < _boardHalf * share + radius;
    }

    private double FromYou(double at, double away)
    {
        On(at, away, out double x, out double y);
        Body(_halfX, _halfY, _room.Aboard, x, y, out double bodyX, out double bodyY);
        return Math.Min(Apart(_room.Eyes, x, y), Apart(_room.Eyes, bodyX, bodyY));
    }

    /// <summary>You stand where it has to stand or where its cue has to go for this shot.</summary>
    /// <param name="ball">The cue ball.</param>
    /// <param name="fist">As for <see cref="Goal"/>. The end of its cue swings behind that.</param>
    public bool IsInWay(V3 ball, V3 fist, V3 way) => _room.HasEyes
        && (ToLine(V3.Add(ball, way, -0.15), V3.Add(fist, way, -0.5), _room.Eyes.x, _room.Eyes.y) < _asks || ToStand(Goal(fist, way), way) < _asks);

    /// <summary>To your cue and as far behind it as you draw it back.</summary>
    private double ToMyCue(double x, double y) => ToLine(_room.Tip, V3.Add(_room.Tip, _room.Way, -1.9), x, y);

    private static double Apart(V3 from, double x, double y) => Math.Sqrt(Square(from.x - x) + Square(from.y - y));

    /// <summary>From a point on the floor to a line between two others, seen from above.</summary>
    private static double ToLine(V3 from, V3 to, double x, double y)
    {
        double wayX = to.x - from.x, wayY = to.y - from.y, whole = wayX * wayX + wayY * wayY;
        double share = whole > 1e-9 ? ((x - from.x) * wayX + (y - from.y) * wayY) / whole : 0;
        share = Math.Max(0, Math.Min(1, share));
        return Math.Sqrt(Square(from.x + share * wayX - x) + Square(from.y + share * wayY - y));
    }

    // ---------- The line round the table ----------

    private double Whole => 4 * (_halfX + _halfY) + 2 * Math.PI * Corner;

    public double Shorter(double way)
    {
        way %= Whole;
        return way > 0.5 * Whole ? way - Whole : way < -0.5 * Whole ? way + Whole : way;
    }

    /// <summary>A place on it. From the middle of the foot of the table to its left (+y), and round.</summary>
    /// <param name="away">Metres from the outer edge of the table. Where the room is small it is less.</param>
    public void On(double at, double away, out double x, out double y)
    {
        double arc = 0.5 * Math.PI * Corner;
        at %= Whole;
        at = at < 0 ? at + Whole : at;
        (double cos, double sin) = (1, 0);
        if (at < _halfY)
        {
            (x, y) = (_halfX, at);
        }
        else if ((at -= _halfY) < arc)
        {
            (x, y, cos, sin) = (_halfX, _halfY, Math.Cos(at / Corner), Math.Sin(at / Corner));
        }
        else if ((at -= arc) < 2 * _halfX)
        {
            (x, y, cos, sin) = (_halfX - at, _halfY, 0, 1);
        }
        else if ((at -= 2 * _halfX) < arc)
        {
            (x, y, cos, sin) = (-_halfX, _halfY, -Math.Sin(at / Corner), Math.Cos(at / Corner));
        }
        else if ((at -= arc) < 2 * _halfY)
        {
            (x, y, cos, sin) = (-_halfX, _halfY - at, -1, 0);
        }
        else if ((at -= 2 * _halfY) < arc)
        {
            (x, y, cos, sin) = (-_halfX, -_halfY, -Math.Cos(at / Corner), -Math.Sin(at / Corner));
        }
        else if ((at -= arc) < 2 * _halfX)
        {
            (x, y, cos, sin) = (-_halfX + at, -_halfY, 0, -1);
        }
        else if ((at -= 2 * _halfX) < arc)
        {
            (x, y, cos, sin) = (_halfX, -_halfY, Math.Sin(at / Corner), -Math.Cos(at / Corner));
        }
        else
        {
            (x, y) = (_halfX, -_halfY + at - arc);
        }
        x += cos * away;
        y += sin * away;
        Inside(_room.Aboard, ref x, ref y);
    }

    /// <summary>The place on it that is nearest to a point.</summary>
    public double Nearest(double x, double y)
    {
        double inX = Math.Max(-_halfX, Math.Min(_halfX, x)), inY = Math.Max(-_halfY, Math.Min(_halfY, y)), arc = 0.5 * Math.PI * Corner;
        double offX = Math.Abs(x) - _halfX, offY = Math.Abs(y) - _halfY;
        if (offX > 0 && offY > 0)
        {
            double round = Corner * Math.Atan2(offY, offX); // From the end of the table to its long side.
            return x > 0 && y > 0 ? _halfY + round
                : x < 0 && y > 0 ? _halfY + arc + 2 * _halfX + (arc - round)
                : x < 0 ? 3 * _halfY + 2 * arc + 2 * _halfX + round
                : 3 * _halfY + 3 * arc + 4 * _halfX + (arc - round);
        }
        if (_halfX - Math.Abs(inX) < _halfY - Math.Abs(inY))
        {
            return inX > 0 ? inY : 2 * _halfY + 2 * arc + 2 * _halfX - inY;
        }
        return inY > 0 ? _halfY + arc + _halfX - inX : 3 * _halfY + 3 * arc + 3 * _halfX + inX;
    }

    /// <summary>
    /// Where its body is beside a cue that stands there. While it waits, a step away from the table, it has the cue at its
    /// side. At the table it is behind it, because there the cue will lean over to any side but that one.
    /// </summary>
    /// <param name="halfX">Half of the whole table.</param>
    internal static void Body(double halfX, double halfY, double aboard, double x, double y, out double bodyX, out double bodyY)
    {
        double outX = x - Math.Max(-halfX, Math.Min(halfX, x)), outY = y - Math.Max(-halfY, Math.Min(halfY, y));
        double far = Math.Sqrt(outX * outX + outY * outY);
        if (far < 1e-6)
        {
            bool isEnd = halfX - Math.Abs(x) < halfY - Math.Abs(y); // Over the table: as at the nearer edge.
            (outX, outY, far) = (isEnd ? Math.Sign(x) : 0, isEnd ? 0 : y < 0 ? -1 : 1, 1);
        }
        double behind = Beside * (1 - PoolLookSums.Eased((far - 0.35) / 0.3)), wantedX = x + behind * outX / far, wantedY = y + behind * outY / far;
        (bodyX, bodyY) = (wantedX, wantedY);
        Inside(aboard, ref bodyX, ref bodyY);
        // As much as there is no room for behind it, it is at its side.
        behind = Math.Max(0, ((bodyX - x) * outX + (bodyY - y) * outY) / far);
        double aside = Math.Sqrt(Math.Max(0, Beside * Beside - behind * behind));
        bodyX = x + (behind * outX + aside * outY) / far;
        bodyY = y + (behind * outY - aside * outX) / far;
        Inside(aboard, ref bodyX, ref bodyY);
    }

    /// <summary>In the free part of the room.</summary>
    /// <param name="aboard">As RobotRoom.Aboard.</param>
    internal static void Inside(double aboard, ref double x, ref double y)
    {
        double wide = Between(_roomX, _aboardX, aboard);
        x = Math.Max(-wide, Math.Min(wide, x));
        y = Math.Max(Between(-_roomY, _aboardBack, aboard), Math.Min(Between(_roomY, _aboardFront, aboard), y));
    }

    internal static double Between(double hall, double ship, double aboard) => hall + (ship - hall) * aboard;

    private static double Square(double value) => value * value;
}
