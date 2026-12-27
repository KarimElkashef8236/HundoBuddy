using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// The cue after its strike, while the cue ball rolls: does the tip meet it once more (POOL2.md A)?
///
/// The ball leaves a third faster than the tip, so an ordinary follow-through never sees it again. A hand that goes on
/// and gets faster does: that is a push, and it carries the ball along in small touches. So does a slow hand. The ball
/// slows the cue in it, the hand brings it back, and the two stay together. The tip is drawn where the hand is, a few
/// millimetres further on.
///
/// Nothing stops a hand in VR, no wood and no ball, so it always goes through further than on a real table. So whoever
/// only goes on after a stroke touches the ball again in one case only: another ball right in front has stopped it. That
/// is the setting "Second touch". Whether it is a foul is for the rules to say.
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
    private static double _gentle = 0.8, _aheadGentle = 0.30, _longestGentle = 1.5; // m/s. A strike that is no faster is a slow push.
    private static double _hand = 40, _damped = 0.7;               // 1/s: how a hand brings back a cue that the ball has slowed.
    private static double _aheadSecond = 0.08, _stoppedWithin = 0.09; // For a second touch: from there, and so far from where the ball lay.
    // How much deeper the tip may be when the strike was only seen a picture later. With a second touch it is as deep as it
    // got since then, with this many seconds more for a hand that gets faster.
    private static double _late = 0.02, _uneven = 0.003;
    private static double _apart = 0.012, _apartSecond = 0.017;    // Between two touches. The strike's own cue goes on that long.
    private static double _going = 0.02, _pauses = 0.08;           // m/s. A slower hand doesn't go forward any more. A slow push may tremble so long.
    private static double _faster = 1.40, _fasterBy = 0.02;        // Than the strike: then it is a push and no follow-through.
    private static double _closing = 0.04, _closingShare = 0.08;   // m/s that the tip has to be faster than the ball, and its part of the strike.
    private static double _closingSecond = 0.05, _secondShare = 0.40; // For a hand that didn't get faster.
    private static double _closingPush = 0.02;
    // The part of its first speed that a ball has at the most after another one has stopped it, and m/s2 that the cloth takes.
    private static double _stopped = 0.6, _slides = 1.96;
    private static double _catchUp = 50, _catchShare = 0.25;       // 1/s: what a push adds, so that the ball doesn't stay in the tip.
    private static double _cloth = 5.0, _clothBy = 0.05;           // m/s2 and m/s. What slows a ball more than this was no cloth.
    private static double _leaves = 0.5;                           // Part of the tip's speed. A ball that is slower has met another one at once.
    private static double _sameWay = 0.99;                         // The cosine of 8 degrees: a touch has the direction of the strike.
    private static double _still = 0.06, _stillFor = 0.12, _leftFor = 0.35, _taken = 0.03, _coming = 0.03;
    private const double Piece = 0.003, Fine = 0.001;              // Seconds between two looks at the ball, and steps of the slowed cue.
    private const int MostTouches = 40;

    private bool _isOn, _isPush, _isBack, _isGentle, _hasSecond, _isSlowed;
    private double _began, _deaf, _speed, _ballSpeed, _ballAt, _pushed, _furthest, _stillSince;
    private double _left;                                          // m/s with which the ball has left the tip.
    private double _wentAt, _deepest, _loses, _lag, _lagSpeed, _lagAt; // How far the tip is before where the hand has it, less than 0, and how fast that changes.
    private V3 _way, _from;
    private int _touches;

    /// <summary>It can still meet the ball from behind.</summary>
    public bool IsSolid { get; private set; }

    public void Begin(in CueStrike strike, CueScene scene)
    {
        TableSize table = scene.Table.Kind;
        CueKinds.Numbers cue = CueKinds.Of(table, strike.Cue);
        double ball = TableBodies.Of(table, ClothSpeed.Normal).m;
        _loses = (1 + cue.Bounce) * ball / (ball + cue.Mass); // Of the speed between the two, with each touch.
        // A ball struck beside its middle leaves slower, below the speed of the tip from 0.4 of the radius on. After a slip it
        // is slower still, and the tip has gone by.
        double beside = Math.Sqrt(strike.Side * strike.Side + strike.High * strike.High) / (scene.Table.Radius + cue.TipRadius);
        _left = strike.Speed * (1 + cue.Bounce) / (1 + ball / cue.Mass + 3.25 * beside * beside);
        _hasSecond = strike.HasSecondTouch && beside < CueChalk.Slips(strike.Friction);
        _isGentle = strike.Speed <= _gentle;
        _from = new V3(scene.Layout.XOf(PoolBalls.Cue), scene.Layout.YOf(PoolBalls.Cue), scene.Table.Radius);
        _lag = 0;
        _isSlowed = _isGentle || _hasSecond;
        _lagSpeed = _isSlowed ? -_loses * strike.Speed : 0;
        _lagAt = _wentAt = strike.At;
        // The direction that is played and sent, not the one before it was rounded.
        _way = strike.Round().Way;
        _began = strike.At;
        _speed = _pushed = strike.Speed;
        _deaf = strike.At + (_hasSecond ? _apartSecond : _apart);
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
        _wentAt = speed >= _going ? now.Time : _wentAt;
        if (now.Time - _wentAt > (_isGentle ? _pauses : 0) || now.Time - _began > (_isGentle ? _longestGentle : _longest) || V3.Dot(now.Way, _way) < _sameWay)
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
        double late = _hasSecond ? _speed * (from - _deaf + _uneven) : Math.Min(_late, _speed * (from - _deaf));
        _deepest = _deep + (_touches == 0 && double.IsNaN(_ballAt) ? late : 0);
        int pieces = Math.Max(1, (int)Math.Ceiling(length / Piece));
        Slow(from);
        double radius = scene.Table.Radius, gap = Gap(before, now, from, ball, radius, tipRadius, out _, out _) - _lag;
        for (int i = 1; i <= pieces; i++)
        {
            double time = from + length * i / pieces, gapBefore = gap;
            V3 ballBefore = ball;
            if (!scene.Rolls(time, out ball))
            {
                End(); // It has fallen into a pocket.
                return false;
            }
            Slow(time);
            gap = Gap(before, now, time, ball, radius, tipRadius, out double side, out double high) - _lag;
            double ballSpeed = V3.Dot(ball - ballBefore, _way) * pieces / length, tip = speed + _lagSpeed;
            bool meets = side * side + high * high < radius * radius
                && (IsSolid ? Catches(gapBefore, gap, tip, V3.Dot(ball - _from, _way), ballSpeed, time) : gapBefore > 0 && gap <= 0 && ballSpeed < -_coming);
            _ballSpeed = ballSpeed;
            _ballAt = time;
            if (meets)
            {
                if (IsSolid && gapBefore > 0 && gap < 0)
                {
                    // It was in between: a fast tip is a centimetre further on after one piece.
                    time -= length / pieces * gap / (gap - gapBefore);
                    scene.Rolls(time, out ball);
                    Gap(before, now, time, ball, radius, tipRadius, out side, out high);
                    gap = 0;
                }
                double most = isHeld ? 0 : tip + Math.Min(_catchUp * Math.Max(0, -gap), _catchShare * tip);
                _lagSpeed -= _isSlowed && !isHeld ? _loses * Math.Max(0, tip - ballSpeed) : 0;
                touch = PoolTouch.Round(time - _began + PoolStrike.TouchAt, most, side, high);
                if (touch.Time >= PoolTouch.Latest)
                {
                    End(); // Nobody could tell the friend.
                    return false;
                }
                _touches++;
                _deaf = time + (_hasSecond ? _apartSecond : _apart);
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
    /// <param name="gone">Metres that the ball is from where it was struck.</param>
    private bool Catches(double gapBefore, double gap, double speed, double gone, double ballSpeed, double time)
    {
        // The first one is never so while the time isn't known. Before a slow push the cloth alone slows a ball as much as the second.
        bool isStopped = _ballSpeed - ballSpeed > _cloth * (time - _ballAt) + _clothBy
            || (ballSpeed < _leaves * _pushed && (!_isGentle || double.IsNaN(_ballAt)));
        bool isNear = _hasSecond && gone < _stoppedWithin;
        if (gap > (_isGentle ? _aheadGentle : isNear ? _aheadSecond : _ahead) || (gap < -_deepest && gapBefore <= 0) || (isStopped && !isNear))
        {
            IsSolid = false;
            return false;
        }
        double closing = speed - ballSpeed;
        isNear &= ballSpeed + _slides * (time - _began) < _stopped * _left;
        return gap <= 0 && (((_isPush || _isGentle) && closing > _closingPush) || (isNear && closing > _closingSecond + _secondShare * _speed)
            || (closing > _closing + _closingShare * _speed && speed > _faster * _speed + _fasterBy));
    }

    /// <summary>The cue in the hand until then: it was slowed by the ball, and is brought back.</summary>
    private void Slow(double time)
    {
        while (_isSlowed && _lagAt < time - 1e-9)
        {
            double step = Math.Min(Fine, time - _lagAt), pull = _hand * _hand * step;
            _lagSpeed = (_lagSpeed - pull * _lag) / (1 + 2 * _damped * _hand * step + pull * step);
            _lag += _lagSpeed * step;
            _lagAt += step;
        }
    }

    private double Gap(in CueMoment before, in CueMoment now, double time, V3 ball, double radius, double tipRadius, out double side, out double high)
    {
        double length = now.Time - before.Time, share = length > 0 ? (time - before.Time) / length : 1;
        return CueMoment.Behind(CueMoment.Between(before, now, share).Tip, _way, ball, radius, tipRadius, out side, out high);
    }
}
