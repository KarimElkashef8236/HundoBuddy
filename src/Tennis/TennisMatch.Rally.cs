using System;
using System.Collections.Generic;

namespace HundoBuddy.Tennis;

/// <summary>
/// The ball that I have to play, as the referee hears of it: when it bounces, when it is over, and what excuses a miss.
///
/// Truth only knows what was sent. What the ball does in my picture goes into a copy of it called Preview, and as soon as
/// that one makes a call, the call goes out. So it is made at the moment in which I see it, and only once.
/// </summary>
internal sealed partial class TennisMatch
{
    private const double LiesStill = 1.0;      // Seconds. In free play it is over then.
    private const double LiesTooLong = 5.0;    // Seconds after the hit. A ball that never rolls off the table.
    private const double Remembers = 0.5;      // Seconds before the ball passed in which a lost bat counts as an excuse.
    private const double LostEnough = 0.1;     // Seconds of these.
    private const double BehindReach = 0.3;    // Metres behind the usual place of my strokes. There the ball has passed me.
    private const byte BatLost = 32, SlowLine = 33;

    private struct Moment
    {
        public double Time;                    // Ball time.
        public RefereeEvent What;
        public bool IsOfCard;
    }

    private readonly IReferee _preview, _look;
    private readonly List<RefereeEvent> _cardEvents = new(4);
    private readonly List<Moment> _moments = new(140);
    private int _nextMoment, _passed;          // Passed: how many of the card were given to Preview.

    // The friend's last ball and mine, and room for the next one. They take turns, so nothing is made anew.
    private Flight _in = new(), _out = new(), _spare = new();
    private double _inZero, _outZero;          // The shown time of their ball time 0.
    private byte _inN;
    private readonly Middle _myPlaces = new(9), _hisPlaces = new(9); // Metres behind the end line where we usually strike.

    // What may excuse a miss of this ball.
    private double _strikeGap;                 // How far his bat was from the ball in my picture when he struck it.
    private double _arrived, _startGap, _leftAtStart, _late, _passesAt;
    private bool _isLateKnown, _wasLostNearBall, _hasPassed, _wasLostBefore, _hadLongFrame;
    private V3 _fromBat;                       // The ball, seen from the bat, in the last picture.
    private bool _hasFromBat;

    private bool IsLastHitMine => _chain.LastHit.Launch.By == Me;

    /// <summary>I am the one who has to play the ball or say how it ends, and it is in my picture.</summary>
    private bool IsMyTurn => HasWord && !_hasNewBall && ChainRules.IsRally(_phase);

    private Flight LiveBall => IsLastHitMine ? _out : _in;
    private double LiveZero => IsLastHitMine ? _outZero : _inZero;

    // ---------- His hit ----------

    /// <summary>A hit of his came since the last picture. Its ball starts in this one, and from then on nothing changes it.</summary>
    private void StartBall()
    {
        if (!_hasNewBall)
        {
            return;
        }
        _hasNewBall = false;
        bool wasDrawn = TryBall(out V3 before, out V3 speed, out _);
        _spare.Compute(_newHit.Launch);
        _chain.LastFlight = _spare;
        if (_newHit.Launch.By == Me)
        {
            // From a sheet, in free play: a ball of mine that didn't go over. It lies somewhere by now.
            (_out, _spare) = (_spare, _out);
            _outZero = _shown - LiesTooLong - LiesStill;
            _slide.Start(_outZero, 0.0, 0.0, false);
            _drawn = Drawn.Outgoing;
            return;
        }
        (_in, _spare) = (_spare, _in);
        _inN = _newHit.N;
        // How long ago he struck it. For a return nothing tells that better than the ball that he struck: I know when that one
        // started in his picture, and the message says how long it had flown. Else it is what the packet said, which only
        // knows how late it is itself, or the message, which doesn't even know that.
        double ago = _shown - _slide.StartedForHim - _newHit.BeforeTime;
        ago = _newHit.BeforeTime > 0.0 && _drawn == Drawn.Outgoing && !double.IsNaN(ago) ? ago : _newAlong;
        double along = Math.Min(MostAlong, Math.Max(0.0, ago + TennisNumbers.HeadStart));
        _inZero = _shown - along;
        // His stroke lies between two of my pictures, or a few pictures ago. Both balls are compared at that moment, or at my
        // last picture if I have seen the old one fly past his bat since then. So neither does it do so in one picture more,
        // nor does it jump back.
        V3 strike = _newHit.Launch.P;
        double since = Math.Min(along, _shown - _shownBefore);
        _in.At(along - since, out V3 start, out _, out _);
        double ahead = Math.Max(-MostAlong, Math.Min(MostAlong, ago));
        _strikeGap = wasDrawn ? (V3.Add(before, speed, -ahead) - strike).Len : 0.0;
        before = wasDrawn ? V3.Add(before, speed, -since) : start;
        _startGap = (before - start).Len;
        _blend.Start(_shown, before, start);
        _friendTime.PullTo(_shown, strike);
        if (_newHit.BeforeTime > 0.0 && _drawn == Drawn.Outgoing)
        {
            _hisPlaces.Add(-Sides.Sign(Me) * _newHit.Launch.P.x - Ball.HalfLength);
        }
        HushAfter(_shown);
        Tell(new News
        {
            Kind = NewsKind.FriendStroke, At = _shown, Place = strike, Strength = _newHit.Impact, Turns = TurnsOf(_newHit.Launch),
            IsBlack = V3.Dot(_hisBat.Pose.Way.Turn(new V3(1, 0, 0)), _newHit.Launch.V) < 0.0, // The side that looks after the ball.
        });
        Show(Drawn.Incoming, _in);
        ForgetExcuses();
        if (!IsFree)
        {
            FindMoments();
        }
    }

    /// <summary>
    /// When the referee hears what. First what the card says, which is what counts on both PCs; then what the ball does
    /// after that.
    /// </summary>
    private void FindMoments()
    {
        HitMessage hit = _chain.LastHit;
        _preview.CopyFrom(Truth);
        _moments.Clear();
        _cardEvents.Clear();
        _nextMoment = _passed = 0;
        ChainRules.CardEvents(hit.Card, hit.Launch.Kind == HitKind.Serve, hit.Launch.By, _cardEvents);
        bool isSame = hit.Card == _in.Card;
        if (!isSame && Plugin.Log != null)
        {
            Plugin.LogOnce("tennis-card", $"Table tennis: the friend's ball ends otherwise here, {hit.Card} and {_in.Card}.");
        }
        int at = 0;
        for (int i = 0; i < _cardEvents.Count; i++)
        {
            double time = _in.CardTime;
            // A ball that fell to the floor beside the table is out by then, not only when it rolls past the end line.
            for (int k = at; isSame && k < _in.EventCount && _in.Event(k).Time <= _in.CardTime; k++)
            {
                if (IsThis(_in.Event(k), _cardEvents[i]))
                {
                    time = _in.Event(k).Time;
                    at = k + 1;
                    break;
                }
            }
            _moments.Add(new Moment { Time = time, What = _cardEvents[i], IsOfCard = true });
        }
        for (int k = 0; k < _in.EventCount; k++)
        {
            FlightEvent touch = _in.Event(k);
            Fact fact = touch.What switch
            {
                Mark.Court => Fact.Court,
                Mark.Side => Fact.TableSide,
                Mark.Floor or Mark.Wall => Fact.Floor,
                _ => Fact.None,
            };
            if (touch.Time > _in.CardTime && fact != Fact.None)
            {
                _moments.Add(new Moment { Time = touch.Time, What = new RefereeEvent { Kind = fact, Who = touch.On } });
            }
        }
        _moments.Add(new Moment { Time = LiesTooLong, What = new RefereeEvent { Kind = Fact.Floor } });
    }

    private static bool IsThis(in FlightEvent touch, in RefereeEvent what) => what.Kind switch
    {
        Fact.Court => touch.What == Mark.Court && touch.On == what.Who,
        Fact.Net => touch.What == Mark.Net,
        Fact.TableSide => touch.What == Mark.Side,
        Fact.Past => touch.What == Mark.Past,
        Fact.Floor => touch.What is Mark.Floor or Mark.Wall,
        _ => false,
    };

    // ---------- How it ends ----------

    /// <summary>Nothing was struck in this frame. Is the ball over by now?</summary>
    private void JudgeBall()
    {
        if (!IsMyTurn || IsWaiting)
        {
            return; // Nobody loses a point while the line is dead.
        }
        double time = _shown - LiveZero - TennisNumbers.Grace;
        if (IsFree)
        {
            JudgeFree(time);
        }
        else
        {
            JudgeUntil(time);
        }
    }

    /// <summary>Gives Preview what has happened up to this ball time.</summary>
    /// <returns>True when that has ended the rally.</returns>
    private bool JudgeUntil(double time)
    {
        for (; _nextMoment < _moments.Count && _moments[_nextMoment].Time <= time; _nextMoment++)
        {
            Moment next = _moments[_nextMoment];
            byte excuse = next.IsOfCard ? (byte)0 : Excuse();
            if (excuse != 0)
            {
                _preview.Step(new RefereeEvent { Kind = Fact.Excuse, Who = Me, Why = excuse });
            }
            Call call = _preview.Step(next.What);
            if (call.Verdict != Verdict.None)
            {
                _in.At(next.Time, out V3 where, out _, out _);
                SayEnd(new EndMessage
                {
                    Passed = (byte)_passed, Fact = next.What.Kind, Who = next.What.Who, Excuse = excuse, Where = where,
                });
                return true;
            }
            _passed += next.IsOfCard ? 1 : 0;
        }
        return false;
    }

    /// <summary>
    /// The bat is there at this ball time. What came before it counts, but not what would end the rally: that has waited a
    /// few milliseconds for the bat.
    /// </summary>
    private void LetPass(double time)
    {
        for (; _nextMoment < _moments.Count && _moments[_nextMoment].Time <= time; _nextMoment++)
        {
            _look.CopyFrom(_preview);
            if (_look.Step(_moments[_nextMoment].What).Verdict != Verdict.None)
            {
                return;
            }
            _preview.Step(_moments[_nextMoment].What);
            _passed += _moments[_nextMoment].IsOfCard ? 1 : 0;
        }
    }

    /// <summary>
    /// Without a score the ball is over when it is on the floor, or hops so low that no bat gets under it. It belongs to the
    /// side where it is then. Waiting until it lay still took six seconds after each ball into the net.
    /// </summary>
    private void JudgeFree(double time)
    {
        Flight ball = LiveBall;
        double over = ball.End + LiesStill;
        for (int i = 0, count = ball.EventsUntil(time); i < count; i++)
        {
            FlightEvent touch = ball.Event(i);
            if (touch.What == Mark.Floor || (touch.What == Mark.Court && touch.Impact < TennisNumbers.DeadBounce))
            {
                over = Math.Min(over, touch.Time);
                break;
            }
        }
        if (time >= over)
        {
            ball.At(over, out V3 where, out _, out _);
            SayEnd(new EndMessage { Fact = Fact.Floor, Who = where.x < 0.0 ? Side.A : Side.B, Where = where });
        }
    }

    // ---------- Excuses ----------

    private void ForgetExcuses()
    {
        _arrived = _shown - Math.Max(0.0, _newHit.Age);
        double passes = _in.PassesAt(0.0), behind = _myPlaces.Count == 0 ? BehindReach : Math.Max(0.0, _myPlaces.Value) + BehindReach;
        _leftAtStart = double.IsNaN(passes) ? double.PositiveInfinity : passes - (_shown - _inZero);
        _passesAt = _in.PassesAt(behind);
        _isLateKnown = _isOldNews;
        _late = _isOldNews ? double.PositiveInfinity : 0.0;
        _wasLostNearBall = _hasPassed = _wasLostBefore = _hadLongFrame = _hasFromBat = false;
        _deafUntil = double.NegativeInfinity;
    }

    /// <summary>Every frame while his ball comes: what may go wrong now that I can't be blamed for.</summary>
    private void WatchBall()
    {
        if (!IsMyTurn || IsLastHitMine)
        {
            return;
        }
        // How late it was, against when it started in his own picture. His next packet tells.
        _isLateKnown = _isLateKnown || _friendTime.TryHitLateness(_inN, _arrived, out _late);

        double time = _shown - _inZero;
        _in.At(time, out V3 ball, out _, out _);
        V3 fromBat = ball - _myBat.Place;
        if ((!_input.Bat.IsValid || _track.IsComingBack) && Closest(_hasFromBat ? _fromBat : fromBat, fromBat) < TennisNumbers.NearBat)
        {
            _wasLostNearBall = true;
        }
        _fromBat = fromBat;
        _hasFromBat = true;
        if (!_hasPassed && time >= _passesAt)
        {
            LookBack();
        }
    }

    /// <summary>The ball has passed me. What happened just before that is what counts, not what happens while it falls.</summary>
    private void LookBack()
    {
        _hasPassed = true;
        _wasLostBefore = _track.LostWithin(_shown, Remembers) >= LostEnough;
        _hadLongFrame = _shown - _longFrameAt < Remembers;
    }

    private static double Closest(V3 from, V3 to)
    {
        V3 way = to - from;
        double length = V3.Dot(way, way), part = length > 1e-12 ? Math.Max(0.0, Math.Min(1.0, -V3.Dot(from, way) / length)) : 0.0;
        return V3.Add(from, way, part).Len;
    }

    /// <summary>His hit came so late that nobody can ask me to get it back.</summary>
    private bool IsTooLate => _late > TennisNumbers.VeryLate || (_late > TennisNumbers.Late && _leftAtStart < TennisNumbers.StillTime)
        || (_late >= TennisNumbers.GapLate && _startGap > TennisNumbers.LateGap);

    private byte Excuse()
    {
        if (!_hasPassed)
        {
            LookBack(); // It never got as far as that.
        }
        return _wasLostBefore || _wasLostNearBall ? BatLost : IsTooLate || _hadLongFrame ? SlowLine : (byte)0;
    }
}
