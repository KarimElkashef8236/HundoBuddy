using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>How the line is held for somebody whose hand shakes. It changes the cue that is drawn, never only the ball.</summary>
internal enum SteadyHelp : byte { Off, Half, Lock }

/// <summary>Both hands and their buttons in one picture, in the axes of the table. Made by <see cref="PoolHands"/>.</summary>
internal struct CueInput
{
    /// <summary>The moment in which the picture is seen, and the seconds since the last one.</summary>
    public double Shown, Seconds;
    /// <summary>You were put somewhere else, or pictures are missing: nothing before this one counts.</summary>
    public bool IsNewPath;
    /// <summary>Somebody plays: no menu is open and nobody chooses his place.</summary>
    public bool IsReady;

    /// <summary>Where the fist of the cue hand closes round the cue, and which way the cue points if only this hand holds it.</summary>
    public V3 Grip, Alone;
    /// <summary>The fist as it was measured, not carried ahead to the picture. Only for the speed: carried ahead alone it is too fast.</summary>
    public V3 GripNow;
    /// <summary>Seconds from that measurement to <see cref="Shown"/>. 0: there is no <see cref="GripNow"/>, only the shown fist counts.</summary>
    public double Lead;
    /// <summary>The palm of the bridge hand.</summary>
    public V3 Bridge;
    /// <summary>The joint of its wrist, and which hand it is: 1 the right one, -1 the left one, 0 when only the palm is known.</summary>
    public V3 Wrist;
    public int Side;
    public bool IsCueSeen, IsBridgeSeen;
    /// <summary>The trigger of the bridge hand, and the trigger and the grip of the cue hand, held.</summary>
    public bool IsPlantHeld, IsTriggerHeld, IsGripHeld;
    /// <summary>The grip of the bridge hand: the bridge gets as high as the hand is.</summary>
    public bool IsHighHeld;
    /// <summary>The eyes, and the way they look with a length of one.</summary>
    public V3 Eyes, Look;
}

/// <summary>Where the cue ball is at a moment of the shot that runs, on the clock of <see cref="CueInput.Shown"/>.</summary>
/// <returns>False when it isn't on the table any more, or no shot runs.</returns>
internal delegate bool CueBallAt(double shown, out V3 place);

/// <summary>What the stroke has to know of the table. Filled by the conductor, the same object every picture.</summary>
internal sealed class CueScene
{
    public TablePlan Table;
    public readonly PoolLayout Layout = new();
    /// <summary>It is my turn, all balls lie still and the cue ball is on the table. Without it the cue passes through.</summary>
    public bool MayStrike;
    /// <summary>The setting: a cue raised by more than 25 degrees strikes only with it.</summary>
    public bool MayJump = true;
    /// <summary>Setting "One hand": the trigger of the cue hand plants the rest.</summary>
    public bool IsOneHanded;
    /// <summary>The setting: what the cue and the bridge hand do by themselves.</summary>
    public HandMagnet Magnet;
    public SteadyHelp Steady;
    public CueKind Cue;
    /// <summary>Of my tip, see <see cref="CueChalk"/>.</summary>
    public double Friction = CueKinds.Fresh;
    /// <summary>The setting: a ball that another one stops right in front of the tip is struck twice.</summary>
    public bool HasSecondTouch = true;
    /// <summary>The rule "Double hits".</summary>
    public bool IsStrict;
    /// <summary>The practice table: a cue that is held still stops a ball that rolls against it. With <see cref="IsStrict"/>, too.</summary>
    public bool IsPractice;
    /// <summary>
    /// The cue ball while the balls run, out of the film. Null while they lie still. Without it there is no second touch:
    /// see <see cref="PoolStroke.TryTouch"/>.
    /// </summary>
    public CueBallAt Rolls;
}

internal enum CueState : byte
{
    /// <summary>In the cue hand only, the bridge hand is far away. Strikes nothing.</summary>
    InOneHand,
    /// <summary>It lies through both hands and follows them.</summary>
    InBothHands,
    /// <summary>The bridge stands. Only now it strikes.</summary>
    Planted,
    /// <summary>The same with a rest instead of the hand.</summary>
    OnRest,
    /// <summary>The cue hand is out of sight for longer than a moment. The cue stands still.</summary>
    Lost,
}

/// <summary>The cue as it is drawn in this picture, which is the one that strikes.</summary>
internal struct CueView
{
    public CueState State;
    /// <summary>The front of the tip, and along the cue towards it with a length of one.</summary>
    public V3 Tip, Way;
    public CueKind Cue;
    /// <summary>Where the cue lies on the bridge, and where the fist is on it.</summary>
    public V3 Bridge, Grip;
    /// <summary>It lies on the bridge hand. While it is still on its way there, that hand is only a hand.</summary>
    public bool HasArrived;
    /// <summary>The bridge hand has come down to where it stands.</summary>
    public bool IsDown;
    /// <summary>Metres that its line passes the middle of the cue ball, to the right and above. Only while planted.</summary>
    public double Side, High;
    /// <summary>
    /// The part of the radius at which the tip meets the ball. From 0.45 on it is orange, from 0.5 on red: right after that
    /// it slips. With less chalk the same place counts for more, so these numbers stay.
    /// </summary>
    public double FromMiddle;
    /// <summary>1 solid, 0.5 when it can't strike now.</summary>
    public double Solid;
    /// <summary>Metres behind the ball along the cue. Below 0 it has gone through.</summary>
    public double Behind;
    /// <summary>m/s along the cue.</summary>
    public double Speed;
}

/// <summary>What the stroke felt in a picture. More than one can come at once.</summary>
[System.Flags]
internal enum CueFeel : ushort
{
    None = 0, Planted = 1, LetGo = 2,
    /// <summary>The cue has slid another 2 cm on the bridge.</summary>
    Slid = 4,
    Struck = 8,
    /// <summary>The hand was lost for the second time in this turn: say how to hold it.</summary>
    LostTwice = 16,
    /// <summary>The bridge hand is far below the cloth, as if somebody leaned on it: warn at once.</summary>
    Leans = 32,
    /// <summary>The trigger was pulled, but the rest stands there instead of the hand. With <see cref="Refused"/>: it would have been the rest.</summary>
    RestCame = 64,
    /// <summary>The tip has met the rolling cue ball again: a push, or a ball that came against a cue that is held still.</summary>
    Touched = 128,
    /// <summary>The trigger was pulled where no bridge can stand: see <see cref="PoolStroke.Refused"/>.</summary>
    Refused = 256,
    /// <summary>With <see cref="LetGo"/>: a hand went away from the bridge, so it is gone.</summary>
    WentAway = 512,
}

/// <summary>A strike as it was done, not rounded yet.</summary>
internal struct CueStrike
{
    /// <summary>When the drawn tip met the ball, on the clock of <see cref="CueInput.Shown"/>.</summary>
    public double At;
    public V3 Way;
    public double Speed, Side, High;
    public CueKind Cue;
    /// <summary>Of the tip on the ball. It is played and sent with the shot.</summary>
    public double Friction;
    /// <summary>See <see cref="CueScene.HasSecondTouch"/>.</summary>
    public bool HasSecondTouch;

    public readonly PoolStrike Round() => PoolStrike.Round(Way, Speed, Side, High, Cue, HasSecondTouch, Friction);
}

/// <summary>The drawn cue at one moment.</summary>
internal struct CueMoment
{
    public double Time;
    /// <summary>The front of the tip, and along the cue towards it with a length of one.</summary>
    public V3 Tip, Way;

    /// <summary>The cue somewhere between two moments.</summary>
    public static CueMoment Between(in CueMoment from, in CueMoment to, double share)
    {
        V3 way = V3.Add(from.Way, to.Way - from.Way, share);
        return new CueMoment
        {
            Time = from.Time + (to.Time - from.Time) * share, Tip = V3.Add(from.Tip, to.Tip - from.Tip, share), Way = way * (1 / way.Len),
        };
    }

    /// <summary>How far the line of a cue passes the middle of a ball, on its right and above it, as <see cref="PoolStrike"/> has it.</summary>
    /// <returns>Metres along the cue until the tip meets the ball. Below 0 it has gone in.</returns>
    public static double Behind(V3 tip, V3 way, V3 ball, double radius, double tipRadius, out double side, out double high)
    {
        double level = Math.Sqrt(way.x * way.x + way.y * way.y), x = way.x / level, y = way.y / level, down = -way.z;
        V3 off = tip - ball;
        side = off.x * y - off.y * x;
        high = (off.x * x + off.y * y) * down + off.z * level;
        double reach = radius + tipRadius;
        return tipRadius - Math.Sqrt(Math.Max(0, reach * reach - side * side - high * high)) - V3.Dot(off, way);
    }
}

/// <summary>
/// From two hands to a cue, and from a cue to a strike (POOL.md 6). The bridge stands still once it is planted, whatever
/// the real hand does, and everything else follows the hand: what you see is what strikes.
///
/// A strike needs a whole stroke: the cue has been behind the ball and stood still there or went back, the hand was seen
/// all the way, its places lie on one smooth curve, and the curve led to the ball before the ball was reached. Whatever
/// else brings the tip to the ball (a jump of the tracking, a gap, a menu, planting, the way back) goes through it.
///
/// Pure sums, one step for each picture, no garbage.
/// </summary>
internal sealed partial class PoolStroke
{
    private const double LongestGap = 0.05;   // Seconds between two pictures. After more of them nobody knows the way.
    private const double LongestLost = 0.045; // Seconds. An arm's way over such a time without tracking is as good as seen.

    // Hands. Metres and seconds.
    private static double _nearest = 0.25, _sticky = 0.1;                              // When the cue lies in both hands: see MagnetNumbers, too.
    private static double _overPalm = 0.045, _held = 0.30;                             // The cue in the open hand, the fist from its end.
    private static double _shortest = 0.25, _fromEnd = 0.05, _back = 0.8;              // Where a fist can be, and m/s that it slides back with.
    private static double _shows = 0.07;                                               // So much of the cue is always in front of the bridge hand.
    private static double _calm = 0.020, _lifts = 0.05;                                // The only filter of the direction, and of the clearance.
    private static double _glides = 0.01;                                              // What the fingers give when the tip glides on the cloth.

    // The bridge.
    private static double _settles = 0.15;                             // Seconds, when a hand was lost for a moment, or the light of the cue changes.
    private static double _tipAt = 0.03;                               // Behind the ball when the bridge has just been planted.
    private static double _nearBall = 0.10, _farBall = 0.40, _fromLine = 0.35;
    private static double _highest = 0.35, _byGrip = 0.02;             // Over the cloth with the grip, which counts from so many metres on.
    // The bridge rises with a butt from so many degrees on, and when the cue points so many radii under the middle of the ball.
    private static double _steepFrom = 8, _steepFull = 10, _lowFrom = 0.5, _lowFull = 1.0;
    private static double _liftOver = 0.06, _liftStill = 0.10;         // Seconds, and m/s: in a stroke the bridge stands still.
    private static double _takenBack = 0.08, _swings = 0.05;           // Metres behind the ball, and what an arm's swing makes there.
    private static double _givesBack = 1.5, _creeps = 0.02;            // Of what it rises, once that is faster than so many m/s.
    private static double _rest = 0.22, _restHand = 0.23, _tooNear = 0.30; // The rest behind the ball, and the fist behind the rest and the ball.

    // The strike.
    private static double _firstBack = 0.02, _nextBack = 0.03, _slowest = 0.05;
    private static double _slant = 1.0, _slantOver = 0.04;             // Sideways against forwards, over so many seconds.
    private static double _blind = 0.03, _goesOn = 0.5;                // Seconds without a picture, and the part of the speed that has to be there after it.
    private static double _steep = 0.4226;                             // The sine of 25 degrees.
    private static double _slips = CueChalk.Slips(CueKinds.Fresh);     // Part of the radius. Further out the tip slips, as the physics has it.

    // Steady: standing still, and how fast the line comes back to the hand then.
    private static double _still = 0.05, _stillFor = 0.15, _return = 0.3, _lockOver = 0.3;

    // A hand that leans on a table that isn't there.
    private static double _leanUnder = 0.06, _leanFrom = 1.0, _leanAgain = 20.0;

    private readonly CuePath _path = new();
    private readonly CueFollow _follow = new();

    private double _at, _seenAt;
    private bool _hasView, _hasSeen, _isLost, _wasGuessed;
    private int _losses;
    private V3 _grip, _hand;                   // Where both hands were seen last.
    private CueState _state;
    private CueMoment _before, _now;
    private double _behind;
    private CueView _view;

    // The cue in the hands.
    private double _fist;                      // From the tip to the fist.
    private CueKind _cue;
    private double _hold;                      // The same as the hand holds it when it isn't at the ball.
    private V3 _way, _lift;                    // Without the help and before it was lifted, and what that adds.
    private double _solid;

    // The bridge.
    private bool _isPlanted, _isRest, _mayPlant, _isPlacing, _isGripSliding, _wasStill;
    private V3 _bridge, _plantedBy;            // Where it was put, and the hand at that moment.
    private V3 _over;                          // Where the cue lies: over that place, as high as it is now.
    private double _raised, _rise, _gripAlong, _slidAt; // Risen with the butt, and over what is in the way.
    private double _gives;                     // Metres that the cue may slide back in the hand while the bridge moves.
    private bool _isHigh;                      // The grip said how high.

    // From one state to the next the cue slides.
    private V3 _slideGrip, _slideWay, _lies;   // The last: where the cue lies in the bridge hand.
    private double _slide, _slideOver, _slideFist, _share;
    private double _drawn, _ahead;             // From the tip to the fist, as it is drawn, and what the fist slides ahead while the cloth holds the tip.
    private double _changes, _inBoth;          // Seconds that the hands say something else than the state, and that the cue lies in both.

    // The strike.
    private bool _isArmed, _hasStruck, _hasStrike, _hasTouch, _isDoubtful;
    private double _unseen;
    private int _ballX, _ballY;
    private bool _isSame;                      // The cue ball lies where it lay in the last picture.
    private double _contact, _offset, _radius;
    private CueStrike _strike;
    private PoolTouch _touch;

    // Steady.
    private const int Ways = 48;
    private readonly V3[] _ways = new V3[Ways];
    private readonly double[] _wayTimes = new double[Ways];
    private int _wayLast, _wayCount;
    private V3 _taken, _locked;
    private double _stillTime;
    private bool _isLocked;

    private double _overAt = double.NegativeInfinity, _leanAt = double.NegativeInfinity;

    // Trial strokes.
    private readonly double[] _trials = { 2, 2, 2 };
    private int _trial, _trialCount;
    private double _fastest;

    public PoolStroke() => Restart();

    /// <summary>A new turn, another table, or somebody has come or gone.</summary>
    public void Restart()
    {
        _path.Restart();
        _follow.End();
        _hasView = _hasSeen = _isLost = _wasGuessed = _isPlanted = _isRest = _mayPlant = _isPlacing = _isGripSliding = false;
        _isArmed = _hasStruck = _hasStrike = _hasTouch = _isDoubtful = _isLocked = _wasStill = false;
        _losses = _wayCount = _trialCount = 0;
        _fist = _hold = _drawn = _slide = _rise = _stillTime = _fastest = _changes = _inBoth = 0;
        ForgetBridge();
        _solid = 0.5;
        _taken = _lift = default;
        _way = new V3(1, 0, 0);
        _now = new CueMoment { Way = _way };
        _state = CueState.Lost;
    }

    /// <summary>One picture.</summary>
    public CueFeel Step(in CueInput input, CueScene scene, out CueView view)
    {
        if (scene.Cue != _cue)
        {
            Restart(); // It is as long as another cue, so the hands are somewhere else on it.
            _cue = scene.Cue;
        }
        _hasStrike = _hasTouch = false;
        double seconds = input.Shown - _at;
        if (double.IsNaN(input.Shown) || (_hasView && Math.Abs(seconds) < 1e-4))
        {
            view = _view; // The same moment twice. There is nothing new in it.
            view.Way = _now.Way;
            return CueFeel.None;
        }
        _numbers = MagnetNumbers.Of(scene.Magnet);
        bool isNew = !_hasView || input.IsNewPath || !(seconds > 0 && seconds <= LongestGap);
        _at = input.Shown;
        double step = Math.Max(0, Math.Min(seconds, LongestGap));
        if (!_hasView)
        {
            step = 0;
            _hold = _fist = _drawn = scene.Table.LengthOf(_cue) - _held;
        }
        bool isSeen = input.IsCueSeen && IsNumber(input.Grip) && IsNumber(input.Alone), hasHand = input.IsBridgeSeen && IsNumber(input.Bridge);
        CueFeel feel = Lean(input, scene, hasHand);
        if (isNew && _isPlanted && ((isSeen && (input.Grip - _grip).Len > 0.3) || (hasHand && (input.Bridge - _hand).Len > 0.3)))
        {
            LetGo(ref feel); // You stand somewhere else.
        }
        Plant(input, scene, isSeen, hasHand, step, ref feel);
        _before = _now;
        double behindBefore = _behind;
        if (isSeen)
        {
            _unseen = input.Shown - _seenAt;
            Follow(input, scene, isNew, step, hasHand);
            _grip = input.Grip;
            _seenAt = input.Shown;
        }
        else
        {
            Guess(input, scene, isNew, ref feel);
        }
        _hand = hasHand ? input.Bridge : _hand;
        _now.Time = input.Shown;
        Judge(input, scene, isNew, isSeen, behindBefore, ref feel);
        Show(input, scene, step, ref feel);
        _wasGuessed = !isSeen;
        _hasView = true;
        view = _view;
        return feel;
    }

    /// <summary>The strike of this picture, once.</summary>
    public bool TryStrike(out CueStrike strike)
    {
        strike = _strike;
        bool isThere = _hasStrike;
        _hasStrike = false;
        return isThere;
    }

    /// <summary>
    /// The tip has met the rolling cue ball again in this picture, once: a push, or a cue that is held still. Give it to
    /// <see cref="PoolRun.Touch"/> before the next picture, and send it.
    /// </summary>
    public bool TryTouch(out PoolTouch touch)
    {
        touch = _touch;
        bool isThere = _hasTouch;
        _hasTouch = false;
        return isThere;
    }

    /// <summary>
    /// A strike that will come within so many seconds if the hand goes on like this, for the sound, which needs time to
    /// get out of the PC. False as soon as he stops: then the sound is taken back.
    /// </summary>
    public bool WillStrike(double within, out double at, out double speed, out bool isMiscue)
    {
        at = speed = 0;
        isMiscue = _view.FromMiddle >= _slips;
        if (!_isArmed || _behind <= 0 || _offset >= _radius || !_path.IsSmooth || !_path.TryWhen(_contact - _fist, within, out double wait, out speed)
            || speed < _slowest)
        {
            return false;
        }
        at = _now.Time + wait;
        return true;
    }

    /// <summary>
    /// m/s: the middle one of the last three trial strokes, 2 at first. That is what <see cref="PoolAids"/> works out the
    /// ways of the balls for.
    /// </summary>
    public double TrialSpeed
    {
        get
        {
            double a = _trials[0], b = _trials[1], c = _trials[2];
            return _trialCount == 0 ? 2.0 : _trialCount == 1 ? a : _trialCount == 2 ? 0.5 * (a + b)
                : Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), c));
        }
    }

    // ---------- Where the cue lies ----------

    private void Follow(in CueInput input, CueScene scene, bool isNew, double step, bool hasHand)
    {
        bool isBack = _isLost || isNew;
        (int x, int y) = (scene.Layout.X[PoolBalls.Cue], scene.Layout.Y[PoolBalls.Cue]);
        _isSame = x == _ballX && y == _ballY;
        (_ballX, _ballY) = (x, y);
        if (isBack)
        {
            _path.Restart();
            _isArmed = _isLost = false;
            _follow.LetGo();
        }
        CueState state = _isPlanted ? _isRest ? CueState.OnRest : CueState.Planted
            : LiesInBoth(input, scene.Table.LengthOf(_cue), hasHand, step) ? CueState.InBothHands : CueState.InOneHand;
        CueMoment target;
        _ahead = _isPlanted ? _ahead : 0;
        if (_isPlanted)
        {
            target = OnBridge(input, scene, isBack || state != _state, step);
        }
        else
        {
            target = InHands(input, scene, state, isBack || state != _state, step);
        }
        double fist = _fist - _ahead;
        if (state != _state || isBack || !_isSame)
        {
            // It turns about the fist and slides through it, so the hand that is drawn never leaves the real one. No slide over
            // a whole room: then you were put somewhere else, in a blink.
            bool isNear = _hasSeen && (_now.Tip - target.Tip).Len < 1.5;
            _slide = isNear ? 1 : 0;
            _slideOver = state == _state ? _settles : _isPlanted ? _numbers.Plant : _numbers.Slide;
            _slideGrip = V3.Add(_now.Tip, _now.Way, -_drawn) - V3.Add(target.Tip, target.Way, -fist);
            _slideWay = _now.Way - target.Way;
            _slideFist = _drawn - fist;
        }
        _inBoth = state != CueState.InBothHands ? 0 : state == _state ? _inBoth + step : step;
        _state = state;
        _hasSeen = true;
        _slide = Math.Max(0, _slide - step / _slideOver);
        _share = _slide * _slide * (3 - 2 * _slide);
        _drawn = fist;
        if (_slide > 0)
        {
            V3 grip = V3.Add(V3.Add(target.Tip, target.Way, -fist), _slideGrip, _share), way = V3.Add(target.Way, _slideWay, _share);
            _drawn = fist + _slideFist * _share;
            target.Way = way.Len > 0.1 ? way * (1 / way.Len) : target.Way;
            target.Tip = V3.Add(grip, target.Way, _drawn);
        }
        else if (_isPlacing)
        {
            _isPlacing = false;
            _slidAt = _fist + _path.Place;
        }
        _falls = _isPlacing ? Math.Min(_falls, _share) : 0;
        _now = target;
    }

    /// <summary>
    /// Whether the cue lies on the bridge hand before the bridge stands. A calm cue only does when that hand is right under
    /// it and stays there: a hand that passes by, or points at something, leaves it alone.
    /// </summary>
    private bool LiesInBoth(in CueInput input, double length, bool hasHand, double step)
    {
        bool isNow = _state == CueState.InBothHands;
        if (!hasHand || !_numbers.LiesInBoth)
        {
            _changes = 0;
            return false;
        }
        // From a bridge that was let go it falls back into the same hand, as far off as one may be that has the cue already.
        bool isNear = IsNear(input, length, isNow || (_numbers.IsCalm && _state == CueState.Planted));
        _changes = isNear == isNow ? 0 : _state == CueState.Planted ? _numbers.ComesAfter : _changes + step;
        return isNow ? isNear || _changes < _numbers.LeavesAfter : isNear && _changes >= _numbers.ComesAfter;
    }

    private bool IsNear(in CueInput input, double length, bool isSticky)
    {
        V3 between = (_numbers.IsCalm ? LiesAt(input, false) : input.Bridge) - input.Grip;
        double apart = between.Len, more = isSticky ? _sticky : 0, along = V3.Dot(between, input.Alone);
        double aside = Math.Sqrt(Math.Max(0, apart * apart - along * along)), most = Math.Min(_numbers.Furthest, length - _fromEnd - _shows - _sticky);
        return apart < most + more && apart > _nearest - 0.5 * more && along > 0 && aside < (isSticky ? _numbers.BesideOff : _numbers.Beside);
    }

    private CueMoment InHands(in CueInput input, CueScene scene, CueState state, bool isFirst, double step)
    {
        _path.Restart();
        _stillTime = 0;
        _taken = default;
        double length = scene.Table.LengthOf(_cue), most = length - _fromEnd;
        V3 over = _lies = LiesAt(input, false), way = input.Alone;
        double apart = 0;
        if (state == CueState.InBothHands)
        {
            way = over - input.Grip;
            apart = way.Len;
        }
        way *= 1 / Math.Max(1e-6, way.Len);
        Calm(way, isFirst, step);
        double slides = _back * step;
        bool isSliding = state == CueState.InBothHands && input.IsGripHeld && !_numbers.IsCalm;
        if (isSliding)
        {
            _gripAlong = _isGripSliding ? _gripAlong : _fist - apart; // The hand slides, the cue stays on the other one.
            _fist = _hold = Math.Max(_shortest, Math.Min(most, _gripAlong + apart));
        }
        _isGripSliding = isSliding;
        double wished = Math.Max(_hold, Math.Min(most, apart > 0 ? apart + _shows : 0)); // A short cue slides through the fist, or it ends before the other hand.
        _fist += Math.Max(-slides, Math.Min(slides, wished - _fist));
        way = _way;
        if (state == CueState.InBothHands && !_numbers.IsCalm) // Calm, it goes through a cushion rather than take the fist off your hand.
        {
            bool isOver = Math.Abs(over.x) < 0.5 * scene.Table.OuterLength && Math.Abs(over.y) < 0.5 * scene.Table.OuterWidth && over.z > 0;
            V3 lift = isOver ? CueClearance.Lift(scene, over, way, _fist - apart, length - _fist + apart, true) - way : default;
            _lift = isFirst ? lift : V3.Add(_lift, lift - _lift, 1 - Math.Exp(-step / _lifts)); // It climbs onto a rail, it doesn't jump there.
            way += _lift;
            way *= 1 / way.Len;
            return new CueMoment { Tip = V3.Add(over, way, _fist - apart), Way = way };
        }
        return new CueMoment { Tip = V3.Add(input.Grip, way, _fist), Way = way };
    }

    private void Calm(V3 way, bool isFirst, double step)
    {
        if (isFirst || V3.Dot(way, _way) < 0)
        {
            _way = way;
            return;
        }
        V3 next = V3.Add(_way, way - _way, 1 - Math.Exp(-step / _calm));
        _way = next * (1 / next.Len);
    }

    /// <summary>The cue on the bridge that stands: through it and the fist, and along itself as the smoothed hand moves.</summary>
    private CueMoment OnBridge(in CueInput input, CueScene scene, bool isFirst, double step)
    {
        Raise(input, scene, isFirst, step);
        V3 stand = V3.Add(_bridge, new V3(0, 0, 1), _raised), between = stand - input.Grip;
        double apart = between.Len;
        if (apart < 0.15 || new V3(between.x, between.y, 0).Len < 0.3 * apart || (!isFirst && V3.Dot(between, _way) < 0.5 * apart))
        {
            // The fist has gone past the bridge or right over it. That is no line to strike along, so the cue stays.
            _path.Restart();
            _isArmed = false;
            _isStuck = true;
            return new CueMoment { Tip = _now.Tip, Way = _now.Way };
        }
        _isStuck = false;
        _ahead = 0;
        V3 wayBefore = _way;
        Calm(between * (1 / apart), isFirst, step);
        bool isMeasured = input.Lead > 0 && IsNumber(input.GripNow);
        _path.Add(input.Shown, -apart, isMeasured ? input.Lead : 0, isMeasured ? -(stand - input.GripNow).Len : 0);
        V3 way = Steady(input, scene, wayBefore, isFirst, step), over = stand;
        bool hasBall = TryResting(scene, out V3 ball); // While it rolls as well, or the cue would drop onto the table after a steep strike.
        double toBall = hasBall ? (ball.x - over.x) * way.x + (ball.y - over.y) * way.y : 0;
        double level = Math.Sqrt(Math.Max(1e-6, way.x * way.x + way.y * way.y)), length = scene.Table.LengthOf(_cue);
        toBall = toBall / level - scene.Table.Radius;
        double rise = hasBall && toBall > 0 ? CueClearance.Rise(scene, over, ref way, toBall) : 0;
        rise += CueClearance.Raise(scene, V3.Add(over, new V3(0, 0, 1), rise), ref way, toBall, length - Math.Max(0, toBall));
        _rise = isFirst ? rise : _rise + (rise - _rise) * (1 - Math.Exp(-step / _lifts));
        over.z += _rise;
        _contact = 10;
        if (hasBall)
        {
            double tipRadius = CueKinds.Of(scene.Table.Kind, scene.Cue).TipRadius;
            _contact = CueMoment.Behind(over, way, ball, scene.Table.Radius, tipRadius, out _, out _);
        }
        double most = length - _fromEnd;
        if (_numbers.IsCalm && _isPlacing)
        {
            // Only in the first moment, until it is known where a trembling fist is. From then on it moves with the hand, so a
            // stroke that begins early isn't swallowed.
            bool isFinding = (isFirst || _standsFor < _findsFist) && hasBall && scene.Rolls == null;
            _fist = isFinding ? Math.Max(_shortest, Math.Min(most, ToBall(over, way, ball, scene) - _path.Place)) : _fist;
        }
        else if (_isPlacing && hasBall && scene.Rolls == null)
        {
            // It slides in the hand by itself, until the tip is a little behind the ball.
            _fist = Math.Max(_shortest, Math.Min(most, _contact - _tipAt - _path.Place));
        }
        else if (_gives > 0 && hasBall && scene.Rolls == null)
        {
            // Lifting the butt brings the tip nearer to the ball, or into it. That much the cue slides back.
            _fist = Math.Max(_shortest, _fist - Math.Max(0, Math.Min(_gives, _fist + _path.Place + _tipAt - _contact)));
        }
        bool isSliding = input.IsGripHeld && !_isPlacing && !_numbers.IsCalm; // Everybody closes his hand round a cue. That must not hold it.
        if (isSliding)
        {
            _gripAlong = _isGripSliding ? _gripAlong : _fist + _path.Place;
            _fist = Math.Max(_shortest, Math.Min(most, _gripAlong - _path.Place)); // The hand slides, the cue stays.
            _isArmed = false;
        }
        _isGripSliding = isSliding;
        double along = _fist + _path.Place, sinks = CueClearance.OnCloth - over.z - along * way.z;
        if (sinks > 0 && way.z < 0)
        {
            // Far behind the ball the tip comes down on the cloth. It glides on it for a while, and then the cue stays there,
            // and the fist slides along it.
            double glides = Math.Min(sinks, _glides);
            over.z += glides;
            _ahead = (sinks - glides) / -way.z;
            along -= _ahead;
        }
        _over = over;
        return new CueMoment { Tip = V3.Add(over, way, along), Way = way };
    }

    /// <summary>Where the cue ball lies, or lay before the shot that runs.</summary>
    private static bool TryResting(CueScene scene, out V3 ball)
    {
        ball = new V3(scene.Layout.XOf(PoolBalls.Cue), scene.Layout.YOf(PoolBalls.Cue), scene.Table.Radius);
        return PoolBalls.Has(scene.Layout.On, PoolBalls.Cue);
    }

    /// <summary>
    /// The help for a hand that shakes. Half: while the cue moves, half of every change of the line is taken away, and
    /// while it stands the line comes back to the hand. Lock: the line of the last moments, as long as the trigger is held.
    /// </summary>
    private V3 Steady(in CueInput input, CueScene scene, V3 wayBefore, bool isFirst, double step)
    {
        _stillTime = Math.Abs(_path.Speed) < _still ? _stillTime + step : 0;
        if (scene.Steady != SteadyHelp.Half || isFirst || _isPlacing)
        {
            _taken = default;
        }
        else if (_stillTime >= _stillFor)
        {
            _taken *= Math.Exp(-step / _return);
        }
        else
        {
            _taken = V3.Add(_taken, _way - wayBefore, 0.5);
        }
        V3 way = _way - _taken;
        way *= 1 / way.Len;
        if (isFirst)
        {
            _wayCount = 0;
        }
        bool isLocked = scene.Steady == SteadyHelp.Lock && input.IsTriggerHeld && !scene.IsOneHanded && !_isPlacing;
        if (isLocked && !_isLocked)
        {
            _locked = MeanWay(input.Shown, way);
        }
        else if (!isLocked && _isLocked)
        {
            _taken = _way - _locked; // It comes back softly.
        }
        if (!isLocked && scene.Steady == SteadyHelp.Lock)
        {
            _taken *= Math.Exp(-step / _settles);
            way = _way - _taken;
            way *= 1 / way.Len;
        }
        _isLocked = isLocked;
        _wayLast = (_wayLast + 1) % Ways;
        _ways[_wayLast] = _way;
        _wayTimes[_wayLast] = input.Shown;
        _wayCount = Math.Min(Ways, _wayCount + 1);
        return isLocked ? _locked : way;
    }

    private V3 MeanWay(double now, V3 way)
    {
        V3 sum = way;
        for (int i = 0; i < _wayCount; i++)
        {
            int at = (_wayLast - i + Ways) % Ways;
            if (now - _wayTimes[at] > _lockOver)
            {
                break;
            }
            sum += _ways[at];
        }
        return sum * (1 / sum.Len);
    }

    /// <summary>
    /// The cue hand isn't seen. For a moment the cue goes on as it went, but not into the ball: whether the hand really
    /// got there is known when it is seen again. After that moment the cue stands still.
    /// </summary>
    private void Guess(in CueInput input, CueScene scene, bool isNew, ref CueFeel feel)
    {
        if (_isLost || !_hasSeen)
        {
            return;
        }
        if (isNew || input.Shown - _seenAt > LongestLost)
        {
            _isLost = true;
            _isArmed = false;
            _path.Restart();
            _follow.LetGo();
            if (_isPlanted && ++_losses == 2)
            {
                feel |= CueFeel.LostTwice;
            }
            return;
        }
        if (_isPlanted && !_isPlacing && !_isGripSliding && _path.Count > 3)
        {
            double along = _fist + _path.After(input.Shown - _seenAt), last = V3.Dot(_now.Tip - _over, _now.Way);
            if (_isArmed && along > _contact - 0.001)
            {
                along = Math.Max(last, _contact - 0.001);
            }
            _now.Tip = V3.Add(_now.Tip, _now.Way, along - last);
        }
    }

    // ---------- The strike ----------

    private void Judge(in CueInput input, CueScene scene, bool isNew, bool isSeen, double before, ref CueFeel feel)
    {
        bool hasBall = TryResting(scene, out V3 ball) && scene.Rolls == null;
        double radius = scene.Table.Radius, tipRadius = CueKinds.Of(scene.Table.Kind, scene.Cue).TipRadius;
        _radius = radius;
        _behind = 0;
        _view.Side = _view.High = _view.FromMiddle = _offset = 0;
        if (hasBall && _isPlanted)
        {
            _behind = CueMoment.Behind(_now.Tip, _now.Way, ball, radius, tipRadius, out _view.Side, out _view.High);
            _offset = Math.Sqrt(_view.Side * _view.Side + _view.High * _view.High);
            // The tip is round: it meets the ball nearer to its middle than the axis passes.
            _view.FromMiddle = _offset / (radius + tipRadius) * _slips / CueChalk.Slips(Math.Max(0.1, scene.Friction));
        }
        bool isOnBridge = _isPlanted && !_isPlacing && _slide <= 0 && !_isLost && !isNew;
        // While the fist is right at the bridge there is no speed along the cue, and the drawn one only waits for it.
        if (isOnBridge && isSeen && _follow.Step(_before, _now, _path.Count > 3 ? _path.Speed : double.NaN, scene, tipRadius, out _touch))
        {
            _hasTouch = true;
            feel |= CueFeel.Touched;
        }
        // While the cue still comes onto the bridge his stroke may have begun: standing still or going back counts, but only
        // for the first picture in which it lies there.
        bool wasStill = _wasStill;
        _wasStill = _numbers.IsCalm && _isPlanted && !isOnBridge && isSeen && !isNew && (wasStill || (_path.IsSmooth && _path.Speed <= _slowest));
        bool isLow = scene.MayJump || -_now.Way.z <= _steep;
        if (!scene.MayStrike || !input.IsReady || !hasBall || !_isSame || !isOnBridge || !isLow || _isGripSliding)
        {
            _isArmed = _isDoubtful = false;
            return;
        }
        if (!isSeen)
        {
            return;
        }
        if (_path.HasJumped)
        {
            _isArmed = _isDoubtful = false; // The cue is somewhere else now. He has to take it back or stand still first.
        }
        Try(_path.Speed);
        if (_isDoubtful)
        {
            _isDoubtful = false;
            if (_path.IsSmooth && _path.Speed > _goesOn * _strike.Speed)
            {
                Strike(scene, ref feel);
            }
        }
        if (!_isArmed)
        {
            _isArmed = _behind >= (_hasStruck ? _nextBack : _firstBack) && (_path.Speed <= _slowest || wasStill) && _path.IsSmooth;
        }
        else if (before > 0 && _behind <= 0)
        {
            _isArmed = false; // Whether it strikes or not: once through, and it has to come back first.
            if (Reaches(scene, ball, radius, tipRadius, before))
            {
                if (_unseen > _blind)
                {
                    // It got there while nobody saw it. The next picture tells whether the hand really goes on like that.
                    _isDoubtful = true;
                }
                else
                {
                    Strike(scene, ref feel);
                }
            }
        }
    }

    private void Strike(CueScene scene, ref CueFeel feel)
    {
        _hasStrike = _hasStruck = true;
        _follow.Begin(_strike, scene);
        feel |= CueFeel.Struck;
    }

    /// <summary>m/s that the drawn tip goes to the side, over a few pictures. One alone trembles too much for a soft stroke.</summary>
    private double Sideways()
    {
        int at = _wayLast;
        for (int i = 1; i < _wayCount && _now.Time - _wayTimes[at] < _slantOver; i++)
        {
            at = (at - 1 + Ways) % Ways;
        }
        double over = _now.Time - _wayTimes[at];
        return over > 0 ? (_ways[_wayLast] - _ways[at]).Len * (_now.Tip - _over).Len / over : 0;
    }

    private bool Reaches(CueScene scene, V3 ball, double radius, double tipRadius, double before)
    {
        if (!_path.IsSmooth || V3.Dot(_now.Tip - _before.Tip, _now.Way) <= 0 || Sideways() > _slant * _path.Speed)
        {
            return false;
        }
        // Between the two pictures, where the tip met the ball. Both ends turn a little, so it is looked for.
        double low = 0, high = 1, share = before / (before - _behind);
        CueMoment touch = _now;
        double side = 0, up = 0;
        for (int turn = 0; turn < 12; turn++)
        {
            touch = CueMoment.Between(_before, _now, share);
            if (CueMoment.Behind(touch.Tip, touch.Way, ball, radius, tipRadius, out side, out up) > 0)
            {
                low = share;
            }
            else
            {
                high = share;
            }
            share = 0.5 * (low + high);
        }
        double speed = _path.SpeedOver(V3.Dot(_now.Tip - _before.Tip, _now.Way) * (share - 1) + _path.Place);
        if (Math.Sqrt(side * side + up * up) >= radius || speed < _slowest)
        {
            return false; // It passes beside the ball, or only leans against it.
        }
        _strike = new CueStrike
        {
            At = touch.Time, Way = touch.Way, Speed = Math.Min(speed, PoolStrike.Fastest), Side = side, High = up, Cue = scene.Cue,
            Friction = scene.Friction, HasSecondTouch = scene.HasSecondTouch,
        };
        return true;
    }

    /// <summary>A trial stroke: forward and back again without touching the ball.</summary>
    private void Try(double speed)
    {
        if (_behind <= 0)
        {
            _fastest = 0;
        }
        else if (speed > _fastest)
        {
            _fastest = speed;
        }
        else if (speed < -0.05)
        {
            if (_fastest > 0.15 && _path.IsSmooth)
            {
                _trials[_trial = _trialCount == 0 ? 0 : (_trial + 1) % 3] = _fastest;
                _trialCount = Math.Min(3, _trialCount + 1);
            }
            _fastest = 0;
        }
    }

    // ---------- What is shown ----------

    private void Show(in CueInput input, CueScene scene, double step, ref CueFeel feel)
    {
        double along = V3.Dot(_now.Tip - _over, _now.Way);
        if (_isPlanted && !_isPlacing && !_isLost && Math.Abs(along - _slidAt) >= 0.02)
        {
            _slidAt = along;
            feel |= CueFeel.Slid;
        }
        bool isHard = !_isLost && ((scene.MayStrike && input.IsReady && (scene.MayJump || -_now.Way.z <= _steep)) || _follow.IsSolid);
        double fade = step / _settles * 0.5;
        _solid = isHard ? Math.Min(1, _solid + fade) : Math.Max(0.5, _solid - fade);
        _view.State = _isLost || !_hasSeen ? CueState.Lost : _state;
        _view.Cue = _cue;
        _view.Tip = _now.Tip;
        _view.Way = _now.Way;
        _view.Grip = V3.Add(_now.Tip, _now.Way, -_drawn);
        _view.Bridge = !_isPlanted ? _lies : _numbers.IsCalm && _falls > 0 ? V3.Add(_over, _from - _over, _falls) // Down from where the hand is.
            : V3.Add(_now.Tip, _now.Way, -along);
        _view.HasArrived = _isPlanted || (_state == CueState.InBothHands && (!_numbers.IsCalm || _inBoth >= _numbers.Slide));
        _view.IsDown = _isPlanted && (!_numbers.IsCalm || _falls <= 0);
        _view.Behind = _behind;
        _view.Speed = _isPlanted ? _path.Speed : 0;
        _view.Solid = _solid;
    }

    /// <summary>
    /// The other hand came from above and is far below the cloth now: somebody wants to lean on a table that isn't there.
    /// A hand that has lain in the lap all the time isn't one of those.
    /// </summary>
    private CueFeel Lean(in CueInput input, CueScene scene, bool hasHand)
    {
        if (!hasHand || Math.Abs(input.Bridge.x) > 0.5 * scene.Table.OuterLength || Math.Abs(input.Bridge.y) > 0.5 * scene.Table.OuterWidth)
        {
            return CueFeel.None;
        }
        if (input.Bridge.z > 0)
        {
            _overAt = input.Shown;
        }
        if (input.Bridge.z > -_leanUnder || !(input.Shown - _overAt <= _leanFrom) || !(input.Shown - _leanAt > _leanAgain))
        {
            return CueFeel.None;
        }
        _leanAt = input.Shown;
        return CueFeel.Leans;
    }

    private static bool IsNumber(V3 v)
    {
        double sum = v.x + v.y + v.z;
        return !double.IsNaN(sum) && Math.Abs(sum) < 1e6;
    }
}
