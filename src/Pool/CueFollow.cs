using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// The cue after its strike, while the cue ball rolls: does the tip meet it once more (POOL2.md A)?
///
/// The ball leaves a third faster than the tip, so an ordinary follow-through never sees it again. A hand that goes on
/// and gets faster does: that is a push, and it carries the ball along in small touches. Nothing stops a hand in VR, no
/// wood and no ball, so it always goes through further than on a real table. So whoever only goes on gets no second touch
/// from it, and neither does a ball that was stopped by another one, unless "Double hits" says that everything counts
/// as on a real table.
///
/// As soon as the hand slows to a stop or goes back, or the ball is out of reach, the cue is soft and everything passes
/// through it: in a usual match a ball that is drawn back never stops at your own cue. Only on the practice table and with
/// "Double hits" it gets hard once more, when it is held still. Taken back a little, that is so at once. Left where the
/// stroke ended it takes longer than a hand needs to turn around: whoever draws the cue back, slowly or fast, doesn't touch
/// the ball, and neither does one who lifts it off the bridge.
/// </summary>
internal sealed class CueFollow
{
    // Metres and seconds. When it is over: the ball so far ahead, the tip so deep in it, the time since the strike.
    private static double _ahead = 0.03, _deep = 0.008, _longest = 0.6;
    private static double _apart = 0.012, _apartStrict = 0.020;    // Between two touches. The strike's own cue goes on that long.
    private static double _going = 0.02;                           // m/s. A slower hand doesn't go forward any more.
    private static double _faster = 1.40, _fasterBy = 0.02;        // Than the strike: then it is a push and no follow-through.
    private static double _closing = 0.04, _closingShare = 0.08;   // m/s that the tip has to be faster than the ball, and its part of the strike.
    private static double _closingStrict = 0.05, _strictShare = 0.40; // With "Double hits", for a hand that didn't get faster.
    private static double _closingPush = 0.02;
    private static double _catchUp = 50, _catchShare = 0.25;       // 1/s: what a push adds, so that the ball doesn't stay in the tip.
    private static double _cloth = 5.0, _clothBy = 0.05;           // m/s2 and m/s. What slows a ball more than this was no cloth.
    private static double _leaves = 0.5;                           // Part of the tip's speed. A ball that is slower has met another one at once.
    private static double _sameWay = 0.99;                         // The cosine of 8 degrees: a touch has the direction of the strike.
    private static double _still = 0.06, _stillFor = 0.12, _leftFor = 0.35, _taken = 0.03, _coming = 0.03;
    private const double Piece = 0.003;                            // Seconds between two looks at the ball.
    private const int MostTouches = 40;

    private bool _isOn, _isPush, _isBack;
    private double _began, _deaf, _speed, _ballSpeed, _ballAt, _pushed, _furthest, _stillSince;
    private V3 _way;
    private int _touches;

    /// <summary>It can still meet the ball from behind.</summary>
    public bool IsSolid { get; private set; }

    public void Begin(in CueStrike strike, bool isStrict)
    {
        // The direction that is played and sent, not the one before it was rounded.
        _way = strike.Round().Way;
        _began = strike.At;
        _speed = _pushed = strike.Speed;
        _deaf = strike.At + (isStrict ? _apartStrict : _apart);
        _isOn = IsSolid = true;
        _isPush = _isBack = false;
        _touches = 0;
        _furthest = double.NegativeInfinity;
        _ballAt = _stillSince = double.NaN;
    }

    public void End() => _isOn = IsSolid = false;

    /// <summary>The bridge was taken away, or the hand was lost.</summary>
    public void LetGo() => IsSolid = false;

    /// <summary>The bridge stands again. If the ball comes there, it was meant.</summary>
    public void Replanted() => _isBack = true;

    /// <summary>One picture.</summary>
    /// <param name="speed">Of the hand along the cue. Not a number: nobody knows, and then the cue isn't held still.</param>
    public bool Step(in CueMoment before, in CueMoment now, double speed, CueScene scene, double tipRadius, out PoolTouch touch)
    {
        touch = default;
        if (!_isOn || scene.Rolls == null)
        {
            return false;
        }
        double place = V3.Dot(now.Tip, _way);
        _furthest = Math.Max(_furthest, place);
        if (place < _furthest - _taken)
        {
            _isBack = true;
            IsSolid = false;
        }
        _stillSince = !(Math.Abs(speed) <= _still) ? double.NaN : double.IsNaN(_stillSince) ? now.Time : _stillSince;
        if (!(speed >= _going) || now.Time - _began > _longest || V3.Dot(now.Way, _way) < _sameWay)
        {
            IsSolid = false;
        }
        bool isHeld = !IsSolid && (scene.IsPractice || scene.IsStrict) && now.Time - _stillSince >= (_isBack ? _stillFor : _leftFor)
            && V3.Dot(now.Way, _way) >= _sameWay;
        double from = Math.Max(before.Time, _deaf), length = now.Time - from;
        if ((!IsSolid && !isHeld) || !(length > 1e-6) || _touches >= MostTouches || !scene.Rolls(from, out V3 ball))
        {
            _ballAt = double.NaN;
            return false;
        }
        int pieces = Math.Max(1, (int)Math.Ceiling(length / Piece));
        double radius = scene.Table.Radius, gap = Gap(before, now, from, ball, radius, tipRadius, out _, out _);
        for (int i = 1; i <= pieces; i++)
        {
            double time = from + length * i / pieces, gapBefore = gap;
            V3 ballBefore = ball;
            if (!scene.Rolls(time, out ball))
            {
                End(); // It has fallen into a pocket.
                return false;
            }
            gap = Gap(before, now, time, ball, radius, tipRadius, out double side, out double high);
            double ballSpeed = V3.Dot(ball - ballBefore, _way) * pieces / length;
            bool meets = side * side + high * high < radius * radius
                && (IsSolid ? Catches(scene, gap, speed, ballSpeed, time) : gapBefore > 0 && gap <= 0 && ballSpeed < -_coming);
            _ballSpeed = ballSpeed;
            _ballAt = time;
            if (meets)
            {
                double most = isHeld ? 0 : speed + Math.Min(_catchUp * Math.Max(0, -gap), _catchShare * speed);
                touch = PoolTouch.Round(time - _began + PoolStrike.TouchAt, most, side, high);
                if (touch.Time >= PoolTouch.Latest)
                {
                    End(); // Nobody could tell the friend.
                    return false;
                }
                _touches++;
                _deaf = time + (scene.IsStrict ? _apartStrict : _apart);
                _ballAt = double.NaN; // Its film is made new from here on.
                _isPush = true;
                _pushed = speed;
                return true;
            }
            if (!IsSolid && !isHeld)
            {
                return false;
            }
        }
        return false;
    }

    /// <summary>The tip against a ball in front of it.</summary>
    private bool Catches(CueScene scene, double gap, double speed, double ballSpeed, double time)
    {
        bool isStopped = _ballSpeed - ballSpeed > _cloth * (time - _ballAt) + _clothBy // Never while the time isn't known.
            || ballSpeed < _leaves * _pushed;
        if (gap > _ahead || gap < -_deep || (isStopped && !scene.IsStrict))
        {
            IsSolid = false;
            return false;
        }
        double closing = speed - ballSpeed;
        return gap <= 0 && ((_isPush && closing > _closingPush) || (scene.IsStrict && closing > _closingStrict + _strictShare * _speed)
            || (closing > _closing + _closingShare * _speed && speed > _faster * _speed + _fasterBy));
    }

    private double Gap(in CueMoment before, in CueMoment now, double time, V3 ball, double radius, double tipRadius, out double side, out double high)
    {
        double length = now.Time - before.Time, share = length > 0 ? (time - before.Time) / length : 1;
        return CueMoment.Behind(CueMoment.Between(before, now, share).Tip, _way, ball, radius, tipRadius, out side, out high);
    }
}
