using System;

namespace HundoBuddy.Tennis;

/// <summary>Its own serve: the free hand throws the ball straight up, and the bat strikes it on its way down.</summary>
internal sealed partial class Robot
{
    private const double Rise = 0.19;                             // Metres. The strictest rules want 0.15.
    private const double LiftFor = 0.16, HandStops = 0.12, HandLeaves = 0.30; // Seconds.
    private const double LeavesBelow = 0.02;                      // Metres that the ball leaves the hand below where it is struck.
    private const double TossStep = 0.002;
    private const double ServeCare = 0.35;                        // It has all the time it wants, so its mistakes are smaller.

    private enum Stage : byte { Waits, Lifts, Strikes }

    private bool _isServing;
    private Stage _stage;
    private RobotServe _serve;
    private int _lastServe = -1;
    private double _tossAt, _releaseAt, _closedUntil;
    private double _serveUp, _serveSideways, _serveTooFast;
    private Glide _hand, _handAfter;
    private double _handTurns;                                    // From here on _handAfter counts.

    private V3 HandHome => new V3(_end * 1.80, _end * 0.28, -0.05);

    private void SeeServe(in RobotView view, double shown)
    {
        if (view.Phase != Phase.Hold || view.Word != view.Me)
        {
            if (_isServing)
            {
                _isServing = false;
                _closedUntil = double.NegativeInfinity;
                HandTo(_shown, HandHome, _shown + 0.4);
                if (_strikeAt > shown + 0.04 && !_isAtRest)
                {
                    Rest(_shown); // Something stopped the match before it could strike.
                }
            }
            return;
        }
        if (!_isServing)
        {
            _isServing = true;
            _closedUntil = double.PositiveInfinity;
            GetReady(view);
        }
        bool isInHand = view.HasBall && view.IsBallHeld;
        switch (_stage)
        {
            case Stage.Waits:
                if (!isInHand)
                {
                    _tossAt = double.PositiveInfinity;
                }
                else if (double.IsPositiveInfinity(_tossAt))
                {
                    _tossAt = shown + (_level == RobotLevel.KnockUp ? Between(0.4, 0.7) : Between(0.6, 1.2));
                }
                else if (shown >= _tossAt)
                {
                    Lift(_shown);
                }
                break;
            case Stage.Lifts:
                if (view.HasBall && !view.IsBallHeld && _shown >= _releaseAt)
                {
                    StrikeToss(view, shown);
                }
                else if (shown > _releaseAt + 0.3)
                {
                    GetReady(view); // It is still in the hand, or somebody took it away.
                }
                break;
            default:
                if (shown > _strikeAt + 0.3 && isInHand)
                {
                    GetReady(view); // Missed. It came back.
                }
                break;
        }
    }

    private void GetReady(in RobotView view)
    {
        RobotServe[] all = RobotServe.Of(_level);
        int next = _chance.Next(all.Length);
        next = view.IsSecondServe ? 0 : next == _lastServe ? (next + 1) % all.Length : next;
        _lastServe = next;
        double aside = Between(-0.08, 0.08), turned = Between(-0.05, 0.05);
        _serve = all[next].At(_end, aside, turned);
        if (Flight.CardOf(new Launch { P = _serve.From, V = _serve.Speed, W = _serve.Spin, By = _me, Kind = HitKind.Serve }, false, out _) != 0)
        {
            _serve = all[next].At(_end, 0.0, 0.0);
        }
        _serveUp = Normal() * _skill.Face * _errors * ServeCare;
        _serveSideways = Normal() * _skill.Face * _errors * ServeCare;
        _serveTooFast = Normal() * _skill.Speed * _errors * ServeCare;
        _stage = Stage.Waits;
        _tossAt = double.PositiveInfinity;
        _closedUntil = double.PositiveInfinity;
        HandTo(_shown, HandHold(TossSpeed), _shown + 0.4);
        _arm.MoveTo(_shown, new V3(_end * 1.95, _serve.From.y, 0.25) + Right * 0.25, ReadyWay, _shown + 0.5);
        _isAtRest = false;
    }

    // ---------- The free hand ----------

    /// <summary>How fast the hand has to be for the ball to rise so high.</summary>
    private static double TossSpeed => Math.Sqrt(2.0 * Ball.G * Rise) * 1.01 / TennisNumbers.TossLift;

    // Where the hand waits: the way that it needs to get this fast below where it lets go.
    private V3 HandHold(double speed) =>
        new V3(_serve.From.x, _serve.From.y, _serve.From.z - LeavesBelow - TennisNumbers.PalmToBall - 0.6 * speed * LiftFor);

    private void HandTo(double start, V3 place, double end)
    {
        MoveHand(start, out V3 from, out V3 speed);
        _hand = new Glide(start, from, speed, end, place, default);
        _handTurns = double.PositiveInfinity;
    }

    private void Lift(double start)
    {
        double speed = TossSpeed;
        V3 hold = HandHold(speed), letsGo = hold;
        letsGo.z += 0.6 * speed * LiftFor;
        _releaseAt = _closedUntil = start + LiftFor;
        _hand = new Glide(start, hold, default, _releaseAt, letsGo, new V3(0, 0, speed));
        // Up a bit more and then out of the way, to the side of the free hand, so that it doesn't take the ball back.
        V3 away = letsGo - Right * 0.28;
        away.z -= 0.10;
        _handTurns = _releaseAt;
        _handAfter = new Glide(_releaseAt, letsGo, new V3(0, 0, speed), _releaseAt + HandStops + HandLeaves, away, default);
        _stage = Stage.Lifts;
    }

    private void MoveHand(double shown, out V3 place, out V3 speed)
    {
        if (shown < _handTurns)
        {
            _hand.At(shown, out place, out speed);
        }
        else
        {
            _handAfter.At(shown, out place, out speed);
        }
    }

    private FreeHand HandAt(double shown)
    {
        MoveHand(shown, out V3 place, out V3 speed);
        return new FreeHand { Palm = place, Speed = speed, Up = new V3(0, 0, 1), IsTracked = true, IsClosed = _isServing && shown < _closedUntil };
    }

    // ---------- The strike ----------

    /// <summary>The ball is in the air. It falls through the height of the serve in about 0.4 s.</summary>
    private void StrikeToss(in RobotView view, double shown)
    {
        V3 p = view.Ball, v = view.BallSpeed, w = default;
        double time = _shown;
        for (int i = 0; i < 1000 && (v.z >= 0.0 || p.z > _serve.From.z); i++)
        {
            Ball.Step(ref p, ref v, ref w, TossStep);
            time += TossStep;
        }
        if (v.z < 0.0)
        {
            double over = (p.z - _serve.From.z) / v.z;
            p = V3.Add(p, v, -over);
            time -= over;
        }
        _stage = Stage.Strikes;
        _strikeAt = time;
        if (time < shown + 0.08)
        {
            return; // Too late. It lets the ball fall and tries again.
        }
        V3 face = default, blade = default;
        bool isFound = false;
        for (double share = 1.0; share > 0.4 && !isFound; share -= 0.1)
        {
            // Now and then no stroke is found for so much spin.
            isFound = Aim.BatFor(Stroke.BatOf(Bat), v, w, _serve.Speed, _serve.Spin.y * share, _serve.Spin.z * share, out face, out blade);
        }
        if (!isFound)
        {
            return;
        }
        face = Tilted(face, _serveUp, _serveSideways);
        blade *= (1.0 + _serveTooFast) / Stroke.Share(Bat);
        // The arm comes from the right, so the tip points to the ball's other side.
        _arm.Strike(_shown, V3.Add(p, face, -Swing.Reach), blade, RobotArm.Facing(face, Right * -1.0, true), time);
        _isAtRest = false;
    }
}
