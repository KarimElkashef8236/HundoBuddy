using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>Why no bridge stands although the trigger is pulled.</summary>
internal enum BridgeRefusal : byte
{
    None,
    /// <summary>The hand isn't over the table, or it is too far over the cloth, or under it.</summary>
    NotOver, TooHigh, TooLow,
    /// <summary>It is in the cue ball, or on the other side of it than the fist.</summary>
    AtBall, BeforeBall,
    /// <summary>The fist is at the bridge hand: between them there is no line.</summary>
    FistNear,
}

/// <summary>The bridge: when it stands and where, how high it is, and when it is gone again.</summary>
internal sealed partial class PoolStroke
{
    // From the wrist to where the cue lies in the hand under it, as the glove is made (art/kit/grips.py), for a right hand:
    // along the cue, up, and to the left.
    private static double _wristAhead = 0.077, _wristUnder = 0.017, _wristAside = 0.040;
    private static double _airFrom = 0.05, _airAt = 0.11;              // The height of the cue in a hand that is drawn in the air, as in PoolBridge.

    // A calm bridge. Metres and seconds.
    private static double _inBall = 0.04, _atBall = 0.08;              // Nearer to the middle of the ball it is refused, and moved back to here.
    private static double _apartLeast = 0.15;                          // Over the ground, from the fist to the bridge.
    private static double _low = 0.15;                                 // Under the cloth. There is none to feel, and nobody knows how high his is.
    private static double _overEdge = 0.05, _alongRail = 0.12;         // Beyond the wood it still counts as over it, and so far it may slide back.
    private static double _reach = 0.70;                               // From the bridge to the ball: so far the cue comes forward to it.
    private static double _handStill = 0.30, _waitsStill = 0.35;       // m/s, and so long he may go on moving with the trigger held.
    private static double _handFast = 0.03, _handSlow = 0.08;          // Two smoothed places of the hand. What is between them is its speed.
    private static double _saysAfter = 0.5;                            // Seconds with the trigger held before it is said what is wrong.
    private static double _swinging = 0.30;                            // m/s along the cue: then the bridge isn't taken away.
    private static double _findsFist = 0.10;                            // Seconds in which the tip is put 3 cm behind the ball.
    private static double _newPress = 0.30;                            // The bridge has to stand for so long before its grip lifts it.

    private MagnetNumbers _numbers = MagnetNumbers.Calm;
    private V3 _from;                                                  // Where the cue lay in the hand that was put down,
    private double _falls;                                             // and the part of the way from there that it still has to go.
    private V3 _handNear, _handFar;                                    // The two smoothed places.
    private bool _hasHandWay, _isPulled, _isStuck, _wasHighHeld, _isLifting;
    private double _pulledFor, _openFor, _validFor, _unseenFor, _standsFor;
    private double _liftFrom, _liftBase, _lifted, _liftAway;           // The bridge hand's grip: heights at the press, and what came of it.
    private BridgeRefusal _wrong;                                      // With the trigger held now. Said once for each pull.
    private bool _isSaid;

    /// <summary>Why the last pull of the trigger brought no bridge.</summary>
    public BridgeRefusal Refused { get; private set; }

    private void ForgetBridge()
    {
        _hasHandWay = _isPulled = _isStuck = _wasHighHeld = _isLifting = _isSaid = false;
        _pulledFor = _validFor = _unseenFor = _standsFor = _lifted = 0;
        _openFor = double.PositiveInfinity; // Whoever doesn't hold the trigger when he comes may pull it at once.
        _wrong = Refused = BridgeRefusal.None;
    }

    /// <summary>
    /// Where the cue lies in the bridge hand. The glove is made round that place, and its wrist is somewhere else. So a calm
    /// cue lies where the drawn wrist is the real one, and not just over the palm: that alone moved the hand by 5 cm.
    /// </summary>
    /// <param name="isFlat">For a hand that will lie on the table. One in the air is drawn tilted, as steep as the cue is.</param>
    private V3 LiesAt(in CueInput input, bool isFlat)
    {
        if (!_numbers.IsCalm || input.Side == 0 || !IsNumber(input.Wrist))
        {
            return V3.Add(input.Bridge, new V3(0, 0, 1), _overPalm);
        }
        V3 at = input.Wrist;
        for (int turn = 0; turn < 3; turn++) // Which way the cue goes depends on the place itself, but hardly.
        {
            double x = at.x - input.Grip.x, y = at.y - input.Grip.y, far = Math.Sqrt(x * x + y * y);
            if (far < 0.05)
            {
                return V3.Add(input.Bridge, new V3(0, 0, 1), _overPalm);
            }
            x /= far;
            y /= far;
            double sinks = isFlat ? 0 : (input.Grip.z - at.z) / (at - input.Grip).Len;
            sinks *= Math.Max(0, Math.Min(1, (input.Wrist.z + _wristUnder - _airFrom) / (_airAt - _airFrom + _wristAhead * Math.Max(0, sinks))));
            double level = Math.Sqrt(1 - sinks * sinks);
            double ahead = _wristAhead * level + _wristUnder * sinks, aside = _wristAside * input.Side;
            at = new V3(input.Wrist.x + ahead * x - aside * y, input.Wrist.y + ahead * y + aside * x, input.Wrist.z + _wristUnder * level - _wristAhead * sinks);
        }
        return at;
    }

    private void Plant(in CueInput input, CueScene scene, bool isSeen, bool hasHand, double step, ref CueFeel feel)
    {
        if (_numbers.IsCalm)
        {
            PlantCalm(input, scene, isSeen, hasHand, step, ref feel);
            return;
        }
        bool isByHand = input.IsPlantHeld, isHeld = isByHand || (scene.IsOneHanded && input.IsTriggerHeld);
        if (!isHeld || !input.IsReady)
        {
            if (_isPlanted)
            {
                LetGo(ref feel);
            }
            _mayPlant = !isHeld;
            return;
        }
        if (_isPlanted)
        {
            if (!_isRest && hasHand && (input.Bridge - _plantedBy).Len > _numbers.Away)
            {
                LetGo(ref feel);
            }
            return;
        }
        if (_mayPlant && isSeen && TryPlace(input, scene, hasHand && isByHand, out V3 place, out bool isRest))
        {
            Stand(input, place, isRest, ref feel);
        }
    }

    private void Stand(in CueInput input, V3 place, bool isRest, ref CueFeel feel)
    {
        _mayPlant = false;
        _isPlanted = _isPlacing = true;
        _isRest = isRest;
        _bridge = place;
        _over = place;
        _plantedBy = input.Bridge;
        _from = isRest ? place : LiesAt(input, false);
        _falls = 1;
        _rise = _raised = 0;
        _isHigh = _isLifting = _isStuck = false;
        _unseenFor = _standsFor = 0;
        _isArmed = _isGripSliding = _hasStruck = _wasStill = false; // A new shot. The tip is put less far behind the ball than a second strike needs.
        _path.Restart();
        _follow.Replanted();
        feel |= isRest ? CueFeel.Planted | CueFeel.RestCame : CueFeel.Planted;
    }

    private void LetGo(ref CueFeel feel)
    {
        _isPlanted = _isRest = _isPlacing = _isArmed = _isLocked = _isGripSliding = false;
        _mayPlant = false;
        _follow.LetGo();
        feel |= CueFeel.LetGo;
    }

    // ---------- Calm: only what was asked for ----------

    /// <summary>
    /// The bridge stands where the hand is, when the hand is at the cloth and the trigger is really pulled. A trigger that
    /// is held while the hand comes down counts as soon as it is down. Whatever doesn't work is said, once for each pull.
    /// </summary>
    private void PlantCalm(in CueInput input, CueScene scene, bool isSeen, bool hasHand, double step, ref CueFeel feel)
    {
        double hurries = HandSpeed(input, hasHand, step);
        bool isByHand = input.IsPlantHeld || !scene.IsOneHanded, isHeld = isByHand ? input.IsPlantHeld : input.IsTriggerHeld;
        if (!input.IsReady)
        {
            if (_isPlanted)
            {
                LetGo(ref feel);
            }
            (_isPulled, _mayPlant, _isSaid, _pulledFor, _wrong) = (isHeld, !isHeld, true, 0, BridgeRefusal.None);
            return;
        }
        if (!(_isRest ? isSeen : hasHand || (scene.IsOneHanded && !_isPlanted)))
        {
            // Nobody knows what a controller out of sight does. The bridge waits for it a little, as a hand on a table would.
            _unseenFor += step;
            if (_isPlanted && _unseenFor > _numbers.Unseen)
            {
                LetGo(ref feel);
                feel |= CueFeel.WentAway;
            }
            return;
        }
        _unseenFor = 0;
        _pulledFor = isHeld ? _isPulled ? _pulledFor + step : 0 : _pulledFor;
        _openFor = isHeld ? 0 : _openFor + step;
        _isPulled = isHeld;
        if (_openFor >= _numbers.OpenFor)
        {
            if (_isPlanted)
            {
                LetGo(ref feel);
            }
            Refuse(_wrong, isByHand, ref feel); // Pulled for a moment only, but he did want one.
            (_mayPlant, _isSaid, _pulledFor, _validFor, _wrong) = (true, false, 0, 0, BridgeRefusal.None);
            return;
        }
        if (_isPlanted)
        {
            _standsFor += step;
            Leaves(input, ref feel);
            return;
        }
        bool hasLine = isByHand ? hasHand : PoolBalls.Has(scene.Layout.On, PoolBalls.Cue) && scene.Rolls == null; // A rest only stands for a ball.
        if (!isHeld || !_mayPlant || !isSeen || _pulledFor < _numbers.PulledFor || !hasLine)
        {
            return;
        }
        V3 place;
        _wrong = isByHand ? Look(input, scene, out place) : TryPlace(input, scene, false, out place, out _) ? BridgeRefusal.None : BridgeRefusal.FistNear;
        _validFor = _wrong == BridgeRefusal.None ? _validFor + step : 0;
        if (_wrong != BridgeRefusal.None)
        {
            Refuse(_pulledFor >= _saysAfter ? _wrong : BridgeRefusal.None, isByHand, ref feel);
        }
        else if (!isByHand || hurries < _handStill || _validFor > _waitsStill)
        {
            Stand(input, place, !isByHand, ref feel);
        }
    }

    private void Refuse(BridgeRefusal why, bool isByHand, ref CueFeel feel)
    {
        if (why != BridgeRefusal.None && !_isSaid)
        {
            _isSaid = true;
            Refused = why;
            feel |= isByHand ? CueFeel.Refused : CueFeel.Refused | CueFeel.RestCame;
        }
    }

    /// <summary>A bridge that stands goes when one of the real hands is somewhere else, but not in the middle of a stroke.</summary>
    private void Leaves(in CueInput input, ref CueFeel feel)
    {
        bool isAway = !_isRest && (input.Bridge - _plantedBy).Len > _numbers.Away && _path.Speed < _swinging;
        bool isPast = _isStuck && (input.Grip - _view.Grip).Len > _numbers.FistAway;
        if (isAway || isPast)
        {
            LetGo(ref feel);
            feel |= CueFeel.WentAway;
        }
    }

    /// <summary>m/s of the bridge hand. From one picture to the next a tremble of 5 mm is as fast as an arm, so it is smoothed twice.</summary>
    private double HandSpeed(in CueInput input, bool hasHand, double step)
    {
        if (!hasHand)
        {
            return 0;
        }
        if (!_hasHandWay || input.IsNewPath)
        {
            _hasHandWay = true;
            _handNear = _handFar = input.Bridge;
            return 0;
        }
        _handNear = V3.Add(_handNear, input.Bridge - _handNear, 1 - Math.Exp(-step / _handFast));
        _handFar = V3.Add(_handFar, input.Bridge - _handFar, 1 - Math.Exp(-step / _handSlow));
        return (_handNear - _handFar).Len / (_handSlow - _handFast);
    }

    /// <summary>Whether a bridge can stand under the hand, and where: right there, only not in the cue ball.</summary>
    private BridgeRefusal Look(in CueInput input, CueScene scene, out V3 place)
    {
        TablePlan table = scene.Table;
        V3 lies = LiesAt(input, true);
        double wide = 0.5 * table.OuterLength - 0.02, deep = 0.5 * table.OuterWidth - 0.02;
        double x = Math.Max(-wide, Math.Min(wide, lies.x)), y = Math.Max(-deep, Math.Min(deep, lies.y));
        place = default;
        if (Math.Abs(lies.x - x) > 0.02 + _overEdge || Math.Abs(lies.y - y) > 0.02 + _overEdge)
        {
            return BridgeRefusal.NotOver;
        }
        double falls = lies.z - CueClearance.BridgeHeight(scene, x, y);
        if (falls > _numbers.High || falls < -_low)
        {
            return falls > 0 ? BridgeRefusal.TooHigh : BridgeRefusal.TooLow;
        }
        if (PoolBalls.Has(scene.Layout.On, PoolBalls.Cue) && scene.Rolls == null)
        {
            double ballX = scene.Layout.XOf(PoolBalls.Cue), ballY = scene.Layout.YOf(PoolBalls.Cue), dx = x - ballX, dy = y - ballY;
            double away = Math.Sqrt(dx * dx + dy * dy);
            if (away < _inBall)
            {
                return BridgeRefusal.AtBall;
            }
            if (dx * (input.Grip.x - ballX) + dy * (input.Grip.y - ballY) <= 0)
            {
                return BridgeRefusal.BeforeBall;
            }
            if (away < _atBall)
            {
                x = Math.Max(-wide, Math.Min(wide, ballX + dx / away * _atBall));
                y = Math.Max(-deep, Math.Min(deep, ballY + dy / away * _atBall));
            }
            else if (x != lies.x || y != lies.y)
            {
                // Back onto the rail along the line to the ball, so that he still points where he pointed.
                double part = Math.Min(x != lies.x ? (x - ballX) / (lies.x - ballX) : 1, y != lies.y ? (y - ballY) / (lies.y - ballY) : 1);
                double lineX = ballX + (lies.x - ballX) * part, lineY = ballY + (lies.y - ballY) * part;
                bool isNear = Math.Abs(lies.x - lineX) + Math.Abs(lies.y - lineY) < _alongRail;
                (x, y) = isNear ? (lineX, lineY) : (x, y);
            }
        }
        place = new V3(x, y, CueClearance.BridgeHeight(scene, x, y));
        return new V3(place.x - input.Grip.x, place.y - input.Grip.y, 0).Len > _apartLeast ? BridgeRefusal.None : BridgeRefusal.FistNear;
    }

    /// <summary>
    /// Metres from the bridge to the tip when the bridge has just been put down: 3 cm before the ball, whichever way the cue
    /// points. So a fist that only then swings into line doesn't bring the tip into the ball.
    /// </summary>
    private double ToBall(V3 over, V3 way, V3 ball, CueScene scene)
    {
        V3 to = ball - over;
        double far = to.Len, usual = _hold + _path.Place;
        return far > _reach || V3.Dot(to, way) < 0.5 * far ? usual : far - scene.Table.Radius - _tipAt;
    }

    /// <summary>
    /// The grip of the bridge hand lifts the bridge with the hand, from where both are. Only a new press does: whoever pulls
    /// the trigger closes the whole hand, and that must not make a bridge in the air.
    /// </summary>
    private void Lift(in CueInput input)
    {
        bool isHeld = input.IsHighHeld && IsNumber(input.Bridge);
        if (isHeld && !_wasHighHeld && _standsFor >= _newPress)
        {
            _isLifting = true;
            _liftFrom = input.Bridge.z;
            _liftBase = _raised;
            _liftAway = input.Bridge.z - _plantedBy.z;
        }
        _isLifting &= isHeld;
        _wasHighHeld = isHeld || (_wasHighHeld && !input.IsBridgeSeen); // Out of sight, nothing is let go.
        if (!_isLifting)
        {
            return;
        }
        double by = input.Bridge.z - _liftFrom;
        by = Math.Sign(by) * Math.Max(0, Math.Abs(by) - _byGrip);
        _plantedBy.z = input.Bridge.z - _liftAway; // The bridge comes along, so the hand hasn't gone away from it.
        if (by != 0 || _isHigh)
        {
            _lifted = Math.Max(0, Math.Min(_highest - _bridge.z, _liftBase + by));
            _isHigh = _lifted > 0;
        }
    }

    // ---------- Strong: the table helps ----------

    /// <summary>
    /// The strong place of the bridge: on the cloth or rail below the hand, 10 to 40 cm behind the cue ball. When the hand isn't
    /// near there, the rest stands in line with the fist.
    /// </summary>
    private bool TryPlace(in CueInput input, CueScene scene, bool hasHand, out V3 place, out bool isRest)
    {
        TablePlan table = scene.Table;
        double wide = 0.5 * table.OuterLength - 0.02, deep = 0.5 * table.OuterWidth - 0.02;
        bool hasBall = PoolBalls.Has(scene.Layout.On, PoolBalls.Cue) && scene.Rolls == null;
        bool isOver = hasHand && Math.Abs(input.Bridge.x) <= wide + 0.05 && Math.Abs(input.Bridge.y) <= deep + 0.05;
        double x = hasHand ? input.Bridge.x : 0, y = hasHand ? input.Bridge.y : 0;
        isRest = false;
        if (hasBall)
        {
            double ballX = scene.Layout.XOf(PoolBalls.Cue), ballY = scene.Layout.YOf(PoolBalls.Cue);
            double toX = input.Grip.x - ballX, toY = input.Grip.y - ballY, far = Math.Sqrt(toX * toX + toY * toY);
            if (far < _tooNear)
            {
                place = default; // The fist is at the ball itself: there is no line.
                return false;
            }
            toX /= far;
            toY /= far;
            double dx = x - ballX, dy = y - ballY, along = Math.Max(_nearBall, Math.Min(_farBall, dx * toX + dy * toY));
            double offX = dx - along * toX, offY = dy - along * toY, away = Math.Sqrt(dx * dx + dy * dy);
            isRest = !isOver || offX * offX + offY * offY > _fromLine * _fromLine || dx * toX + dy * toY <= 0.3 * away || away < 0.01;
            if (isRest)
            {
                if (far < _rest + _restHand)
                {
                    place = default;
                    return false;
                }
                dx = toX * _rest;
                dy = toY * _rest;
                away = _rest;
            }
            double wanted = Math.Max(_nearBall, Math.Min(_farBall, away));
            x = ballX + dx / away * wanted;
            y = ballY + dy / away * wanted;
            // Along the same line back onto the rail.
            double part = Math.Min(Math.Abs(x) > wide ? ((x > 0 ? wide : -wide) - ballX) / (x - ballX) : 1,
                Math.Abs(y) > deep ? ((y > 0 ? deep : -deep) - ballY) / (y - ballY) : 1);
            x = ballX + (x - ballX) * part;
            y = ballY + (y - ballY) * part;
        }
        else if (!isOver)
        {
            place = default;
            return false;
        }
        else
        {
            x = Math.Max(-wide, Math.Min(wide, x));
            y = Math.Max(-deep, Math.Min(deep, y));
        }
        place = new V3(x, y, CueClearance.BridgeHeight(scene, x, y));
        return new V3(place.x - input.Grip.x, place.y - input.Grip.y, 0).Len > 0.15;
    }

    // ---------- How high ----------

    /// <summary>
    /// The bridge rises with the butt, as on television. Lifting the butt over a bridge that stays low points the cue under
    /// the middle of the ball, which is how to draw it, but soon so low that the tip slips, and then into the cloth. From
    /// there on the bridge goes up, until the cue points at the middle of the ball. With the grip of the bridge hand it is
    /// as high as that hand, and nothing else moves it: so a steep cue can point low, too.
    /// </summary>
    private void Raise(in CueInput input, CueScene scene, bool isFirst, double step)
    {
        _gives = 0;
        if (_isRest)
        {
            return;
        }
        double wished;
        if (_numbers.IsCalm)
        {
            Lift(input);
            wished = _isHigh ? _lifted : ByButt(input.Grip, scene);
        }
        else
        {
            double byHand = input.IsHighHeld && IsNumber(input.Bridge) ? Math.Min(_highest, input.Bridge.z) - _bridge.z : 0; // It may close a moment after the trigger.
            _isHigh = _isPlacing ? byHand > _byGrip : _isHigh;
            if (_isHigh && !_isPlacing)
            {
                return;
            }
            wished = _isHigh ? byHand : ByButt(input.Grip, scene);
        }
        double before = _raised, off = wished - _raised, follows = 1;
        if (!isFirst && !_isPlacing)
        {
            // It follows while he aims. In a stroke it stands still, so that he hits what he aimed at, and a cue that is taken
            // back is higher at the butt only because an arm swings like that.
            double swings = _behind > _takenBack ? _swings : 0;
            off = Math.Sign(off) * Math.Max(0, Math.Abs(off) - swings);
            follows = (1 - Math.Exp(-step / _liftOver)) * Math.Max(0, Math.Min(1, 2 - Math.Abs(_path.Speed) / _liftStill));
        }
        _raised += off * follows;
        if (_raised == before)
        {
            return;
        }
        // Only the bridge has moved, not the hand: that is no stroke.
        V3 low = V3.Add(_bridge, new V3(0, 0, 1), before), high = V3.Add(_bridge, new V3(0, 0, 1), _raised);
        double nearer = (low - input.Grip).Len - (high - input.Grip).Len;
        _path.Shift(nearer, IsNumber(input.GripNow) ? (low - input.GripNow).Len - (high - input.GripNow).Len : nearer);
        _gives = _isPlacing ? 0 : _givesBack * Math.Max(0, Math.Abs(_raised - before) - _creeps * step);
    }

    /// <summary>Metres that the bridge has to rise for a butt that is held so high.</summary>
    private double ByButt(V3 grip, CueScene scene)
    {
        if (!TryResting(scene, out V3 ball))
        {
            return 0;
        }
        double back = new V3(_bridge.x - grip.x, _bridge.y - grip.y, 0).Len, ahead = new V3(ball.x - _bridge.x, ball.y - _bridge.y, 0).Len;
        if (back < 0.05 || ahead > _farBall + 0.01)
        {
            return 0;
        }
        double slope = (grip.z - _bridge.z) / back, steep = Math.Atan(slope) * 180 / Math.PI;
        double points = _bridge.z - slope * ahead, low = (ball.z - points) / scene.Table.Radius; // So high it is when it gets to the ball.
        if (steep <= _steepFrom || low <= _lowFrom)
        {
            return 0;
        }
        points += Math.Min(1, (steep - _steepFrom) / (_steepFull - _steepFrom)) * Math.Min(1, (low - _lowFrom) / (_lowFull - _lowFrom)) * (ball.z - points);
        return Math.Max(0, Math.Min(_highest, points + (grip.z - points) * ahead / (ahead + back)) - _bridge.z);
    }
}
