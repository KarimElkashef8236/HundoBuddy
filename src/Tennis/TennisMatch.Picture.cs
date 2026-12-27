using System;

namespace HundoBuddy.Tennis;

/// <summary>What is drawn, and the sounds that have to be told ahead.</summary>
internal sealed partial class TennisMatch
{
    private const double Quiet = 0.15;            // Metres a second. A softer bounce isn't heard.
    private const double LongPast = 0.05;         // Seconds. It is too late for the sound of such a bounce.
    private const double WellInside = 0.03;       // Metres within the blade, or a stroke isn't told ahead.
    private const double LongestLook = 6.0, LookStep = 0.01, LookBefore = 0.03; // Seconds that his tossed ball flies on.
    private const double AsGoodAsOn = 0.004;      // Metres. A packet rounds the places of bat and ball.
    private const double LiesDown = 0.3;          // m/s upwards after a bounce on the floor. A slower ball stays there.
    private const double HandFades = 0.07;        // Seconds in which a wrong guess of his hand goes away.
    private const double RollsCalm = 0.03;        // Seconds that the ball on his bat is behind its newest place there.

    /// <summary>Which ball is the one in the picture. There is only ever one.</summary>
    private enum Drawn : byte { None, Incoming, Outgoing, InMyHand, InHisHand }

    private readonly GapBlend _blend = new();
    private Picture _picture;
    private Drawn _drawn;

    // His ball as it was drawn last, and how far it was then from what his newest packet says.
    private uint _handSeen;
    private double _handSeenAt = double.NegativeInfinity;
    private V3 _handDrawn, _handSpeed, _handOff;
    private bool _hasCaught;                      // The ball that he threw up is back in his hand by now.
    private bool _liesOnHis;                      // It lies on his bat. Where, by the newest packet, and as it is drawn.
    private V3 _onHis, _drawnOnHis;

    private Flight _sounding;                     // The one whose bounces are told, or null.
    private int _nextTouch;
    // Bounces that were told ahead.
    private readonly double[] _toldAt = { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
    private double _soonAt = double.NaN;          // My stroke that was told ahead.

    private void Show(Drawn ball, Flight sounding)
    {
        _drawn = ball;
        _sounding = sounding;
        _nextTouch = 0;
    }

    private void Draw()
    {
        ChooseBall();
        _picture.MyBat = _myBat;
        _picture.MyBatSolid = _track.Solid;
        _picture.MyTremble = _track.Trembles;
        DrawBall();
        _picture.HasFriendBat = _friendTime.TryPose(_shown, out _picture.FriendBat, out _picture.IsFriendFresh);
        _picture.IsFriendLeft = _hisBat.IsLeft;
        _picture.IsFriendPen = _hisBat.IsPen;
        _picture.FriendBatKind = _hisBat.Bat;
        _picture.HasFriendPalm = _hasHisHand && _shown - _hisHandAt < FriendGone;
        _picture.FriendPalm = HisPalm();
        _picture.RoundTrip = _trip;
        _picture.OutgoingRate = _drawn == Drawn.Outgoing ? _slide.Rate : 1.0;
        _picture.LastGap = _strikeGap;
        _picture.FriendRate = _hisRate;
        _picture.IsWaiting = IsWaiting;
        _picture.IsCut = _now - _heardAt >= CutAfter;
        _picture.IsLateBall = IsMyTurn && !IsLastHitMine && !IsFree && IsTooLate;
        TellTouches();
        TellStrokeAhead();
    }

    /// <summary>
    /// The ball flies on after a call, until the next one is in a hand. So nobody sees a ball vanish in the air, or two of
    /// them.
    /// </summary>
    private void ChooseBall()
    {
        bool isHeld = _phase == Phase.Hold && Truth.Word == _friend && _hasHisHand && _hisHand.State != BallHand.None;
        if (_serve.State != BallHand.None)
        {
            _drawn = Drawn.InMyHand;
        }
        else if (isHeld)
        {
            if (_drawn != Drawn.InHisHand)
            {
                HushAfter(_shown);
                Show(Drawn.InHisHand, null);
            }
        }
        else if (_drawn is Drawn.InMyHand or Drawn.InHisHand)
        {
            Show(Drawn.None, null);
        }
    }

    private void DrawBall()
    {
        _picture.HasBall = TryBall(out _picture.Ball, out _picture.BallSpeed, out _picture.BallSpin);
        _picture.IsBallHeld = (_drawn == Drawn.InMyHand && _serve.State == BallHand.InHand)
            || (_drawn == Drawn.InHisHand && (_hisHand.State == BallHand.InHand || _hasCaught));
    }

    /// <summary>The ball as it is drawn in this frame.</summary>
    private bool TryBall(out V3 place, out V3 speed, out V3 spin)
    {
        place = speed = spin = default;
        switch (_drawn)
        {
            case Drawn.Incoming:
                _in.At(_shown - _inZero, out place, out speed, out spin);
                place = _blend.Add(_shown, place);
                return true;
            case Drawn.Outgoing:
                _out.At(_slide.BallTime(_shown), out place, out speed, out spin);
                place = _blend.Add(_shown, place);
                speed *= _slide.Rate;
                return true;
            case Drawn.InMyHand:
                place = _serve.Ball;
                if (_serve.State == BallHand.Tossed)
                {
                    _serve.Toss.At(_shown - _serve.TossZero, out _, out speed, out spin);
                    place = _serve.Bat.Drawn(_shown, place);
                }
                else if (_serve.IsOnBat)
                {
                    speed = _serve.Bat.Speed;
                    spin = _serve.Bat.Spin;
                }
                return true;
            case Drawn.InHisHand:
                HisHand(out place, out speed);
                return true;
            default:
                return false;
        }
    }

    private V3 HisPalm()
    {
        if (!_hasHisHand)
        {
            // Nobody sees it now, in all of a rally. The ball of his last toss would be followed for seconds in each picture.
            _handSeenAt = double.NegativeInfinity;
            return _hisHand.Palm;
        }
        HisHand(out V3 ball, out _);
        return _hisHand.State == BallHand.InHand && !_liesOnHis ? V3.Add(_hisHand.Palm, ball - _hisHand.Ball, 1.0) : _hisHand.Palm;
    }

    /// <summary>
    /// His ball before he strikes it. When the packet with the throw is lost, the next one has the ball 20 cm higher. So what
    /// a new packet changes fades in, or it would jump.
    /// </summary>
    private void HisHand(out V3 place, out V3 speed)
    {
        ReckonHand(out place, out speed);
        if (!_hasHisHand)
        {
            _handSeenAt = double.NegativeInfinity; // From the last serve. The next ball doesn't come from there.
            return;
        }
        double time = _shown - _handSeenAt;
        if (_liesOnHis && _friendTime.TryPose(_shown, out BatPose bat, out _))
        {
            _drawnOnHis = V3.Add(_drawnOnHis, _onHis - _drawnOnHis, time < HandFades ? 1.0 - Math.Exp(-time / RollsCalm) : 1.0);
            V3 arm = bat.Way.Turn(_drawnOnHis);
            place = bat.Place + arm;
            speed = bat.Speed + V3.Cross(bat.Turning, arm);
            _handSeen = _hisHandStamp;
            _handOff = default;
            _handSeenAt = _shown;
            _handDrawn = place;
            _handSpeed = speed;
            return;
        }
        if (_hisHandStamp != _handSeen)
        {
            _handSeen = _hisHandStamp;
            _handOff = time < HandFades ? V3.Add(_handDrawn, _handSpeed, time) - place : default;
        }
        _handOff *= Math.Max(0.0, 1.0 - time / HandFades);
        place += _handOff;
        place.z = Math.Max(place.z, Ball.FloorHeight + Ball.R);
        _handSeenAt = _shown;
        _handDrawn = place;
        _handSpeed = speed;
    }

    /// <summary>
    /// Whether the ball in his newest packet lies on his bat. Then it is drawn on the bat as that is drawn here, or the two
    /// would slide against each other, for they are smoothed in different ways. An older version never says so, but it never
    /// has a ball there either.
    /// </summary>
    private void LookOnHisBat(bool isNew)
    {
        bool wasThere = _liesOnHis && !isNew;
        _onHis = _hisBat.Pose.Way.Back().Turn(_hisHand.Ball - _hisBat.Pose.Place);
        _liesOnHis = _hisHand.State == BallHand.InHand && Math.Abs(Math.Abs(_onHis.x) - Swing.Reach) < AsGoodAsOn && Swing.IsWithin(_onHis.y, _onHis.z, AsGoodAsOn);
        _drawnOnHis = wasThere ? _drawnOnHis : _onHis;
    }

    /// <summary>
    /// Where it is by his newest packet. One that is thrown up falls by itself, down to his hand. When there is no hand under
    /// it, it falls on: it once stopped at that height until the next packet came, and went to the floor in leaps.
    /// </summary>
    private void ReckonHand(out V3 place, out V3 speed)
    {
        place = _hisHand.Ball;
        speed = _hisHand.BallSpeed;
        _hasCaught = false;
        double since = Math.Max(-LookBefore, _shown - _friendTime.Mine(_hisHandStamp, _hisHandAt));
        if (_hisHand.State != BallHand.Tossed)
        {
            place = V3.Add(place, speed, Math.Min(since, TennisNumbers.ShowAhead));
            speed = since > TennisNumbers.ShowAhead ? default : speed;
            return;
        }
        V3 spin = default, off = place - _hisHand.Palm;
        bool isOverHand = off.z > 0.0 && off.x * off.x + off.y * off.y <= TennisNumbers.CatchSide * TennisNumbers.CatchSide;
        for (double left = Math.Min(since, LongestLook); Math.Abs(left) > 1e-6;)
        {
            if (isOverHand && place.z <= _hisHand.Palm.z && speed.z <= 0.0)
            {
                speed = default; // As the next packet will say.
                _hasCaught = true;
                return;
            }
            double step = Math.Min(LookStep, left);
            Ball.Advance(ref place, ref speed, ref spin, step, false, out _);
            double deep = Ball.FloorHeight + Ball.R - place.z;
            if (deep > 0.0 && step < 0.0 && speed.z > 0.0)
            {
                // The packet is from just after the bounce and came early. A moment before, the ball was on its way down.
                place.z += deep + deep / Ball.FloorBounce;
                speed.z /= -Ball.FloorBounce;
            }
            else if (deep > 0.0 && speed.z < 0.0)
            {
                place.z += deep;
                Ball.HallBounce(Ball.FloorPlane, new V3(0, 0, 1), ref speed, ref spin);
                if (speed.z < LiesDown)
                {
                    speed = default;
                    return;
                }
            }
            left -= step;
        }
        speed = since > LongestLook ? default : speed;
    }

    // ---------- Sounds ahead ----------

    /// <summary>When the picture will show this moment of the ball.</summary>
    private double ShownAt(double ballTime) =>
        _drawn == Drawn.Outgoing ? _slide.ShownAt(ballTime) : ballTime + (_drawn == Drawn.Incoming ? _inZero : _serve.TossZero);

    /// <summary>What the ball will touch in the next moments. Each touch is told once.</summary>
    private void TellTouches()
    {
        double zero = _drawn == Drawn.Outgoing ? _outZero : _drawn == Drawn.Incoming ? _inZero : _serve.TossZero;
        while (_sounding != null && _nextTouch < _sounding.EventsUntil(_shown + TennisNumbers.BounceAhead - zero))
        {
            FlightEvent touch = _sounding.Event(_nextTouch);
            double at = ShownAt(touch.Time);
            if (at > _shown + TennisNumbers.BounceAhead)
            {
                return;
            }
            _nextTouch++;
            if (touch.What == Mark.Past || touch.Impact < Quiet || at < _shown - LongPast)
            {
                continue;
            }
            _toldAt[_nextTouch % _toldAt.Length] = at;
            Tell(new News
            {
                Kind = touch.What switch
                {
                    Mark.Court => touch.IsEdge ? NewsKind.EdgeBounce : NewsKind.TableBounce,
                    Mark.Side => NewsKind.EdgeBounce,
                    Mark.Net => NewsKind.NetTouch,
                    _ => NewsKind.FloorBounce,
                },
                At = at, Place = touch.Place, Strength = touch.Impact,
            });
        }
    }

    /// <summary>The ball goes another way from this moment on, so what was told for later doesn't happen.</summary>
    private void HushAfter(double shown)
    {
        for (int i = 0; i < _toldAt.Length; i++)
        {
            if (_toldAt[i] > shown)
            {
                Tell(new News { Kind = NewsKind.Silence, At = _toldAt[i] });
            }
            _toldAt[i] = double.NegativeInfinity;
        }
    }

    /// <summary>
    /// My own stroke would be heard later than it is seen. So when the bat is clearly on its way to the ball, the sound may
    /// start a moment before. It is only a sound: the hit itself never comes from this guess.
    /// </summary>
    private void TellStrokeAhead()
    {
        if (!double.IsNaN(_soonAt))
        {
            if (_shown > _soonAt + TennisNumbers.NotStruck)
            {
                Tell(new News { Kind = NewsKind.Silence, At = _soonAt });
                _soonAt = double.NaN;
            }
            return;
        }
        bool isToss = IsTossPlayable;
        if (!_track.MayStrike || _track.IsUnsure || _track.IsSliding || (!isToss && !IsMyTurn))
        {
            return;
        }
        Flight ball = isToss ? _serve.Toss : LiveBall;
        double zero = isToss ? _serve.TossZero : LiveZero;
        if (!_swing.Foresee(ball, zero, _shown + TennisNumbers.StrokeAhead, WellInside, out Contact soon) || soon.Shown < _deafUntil)
        {
            return;
        }
        _soonAt = soon.Shown;
        Tell(new News
        {
            Kind = NewsKind.MyStrokeSoon, At = soon.Shown, Place = soon.Ball, Strength = soon.Impact, Turns = soon.BallSpin.Len / (2.0 * Math.PI),
            Ring = soon.Ring, Brush = soon.Brush, IsBlack = !soon.IsRed,
        });
    }
}
