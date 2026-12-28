using System;
using System.Collections.Generic;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// Two hands that play pool, with the trembling, the uneven pictures and the gaps of real tracking. What the hands really
/// do is known here to the last digit, so what the stroke makes of it can be measured.
/// </summary>
internal sealed class MadeUpHands
{
    public const double Rough = 0.001, Calm = Rough / 3;

    /// <summary>The setting that all of them have from now on: the one of a new player, or the one of <see cref="With"/>.</summary>
    public static HandMagnet Magnet { get; private set; } = HandMagnet.Calm;

    /// <summary>These tests with another setting. What was measured for 0.9.0 has to stay true with "Strong".</summary>
    public static void With(HandMagnet magnet, Action tests)
    {
        HandMagnet before = Magnet;
        Magnet = magnet;
        try
        {
            tests();
        }
        finally
        {
            Magnet = before;
        }
    }

    public readonly PoolStroke Stroke = new();
    public readonly CueScene Scene = new() { Table = TablePlan.Of(TableSize.Pool8), MayStrike = true, Magnet = Magnet };
    public readonly List<CueStrike> Strikes = new();
    public readonly List<PoolTouch> Touches = new();

    /// <summary>Pictures a second, how uneven they come, and how many of them are lost altogether.</summary>
    public double Rate = 90, Uneven = 0.15, Missing = 0.04;
    /// <summary>Metres that a place is off, and the seconds that SteamVR guesses ahead.</summary>
    public double Tremble = Calm, Lead;

    public V3 Ball = new(-0.5, 0, 0), Way = new(1, 0, 0);
    /// <summary>Where on the ball the line points: metres to the right of its middle and above it.</summary>
    public double Side, High;
    /// <summary>The bridge hand behind the ball, and the fist behind that.</summary>
    public double BridgeBehind = 0.25, FistBehind = 0.72;
    /// <summary>How high over the bridge hand's place his line goes. Null: as high as a hand on the cloth is.</summary>
    public double? LineHigh;

    /// <summary>
    /// He holds the grip of the bridge hand, so that the bridge is as high as his line goes. A calm hand has put it down
    /// first, presses then, and lifts it until it looks right.
    /// </summary>
    public bool IsGripped;
    private double _lifts;

    private bool IsCalm => Scene.Magnet != HandMagnet.Strong;

    /// <summary>The bridge hand goes where there is wood or cloth under it: near a cushion that is close to the ball.</summary>
    public void Reach(double behind)
    {
        TablePlan table = Scene.Table;
        for (BridgeBehind = behind; BridgeBehind > 0.09; BridgeBehind -= 0.01)
        {
            if (Math.Abs(Ball.x - Way.x * BridgeBehind) < table.OuterLength / 2 && Math.Abs(Ball.y - Way.y * BridgeBehind) < table.OuterWidth / 2)
            {
                break;
            }
        }
    }

    /// <summary>From now on the bridge stands and the cue lies on it.</summary>
    public double Stands => PlantAt + (IsCalm ? 0.42 : 0.15);

    /// <summary>Metres that the fist is in front of where it stood in the beginning, by the time.</summary>
    public Func<double, double> Forward = _ => 0;
    /// <summary>Metres that it is beside its line.</summary>
    public Func<double, V3> Beside;
    /// <summary>The bridge hand beside its place.</summary>
    public Func<double, V3> BridgeBeside;

    /// <summary>What else happens to a picture before it is shown.</summary>
    public delegate void Change(double time, ref CueInput input);
    public Change Disturb;

    /// <summary>After each picture.</summary>
    public Action<CueInput, CueView, CueFeel> Seen;
    public Action<CueStrike> Struck;
    public Action<PoolTouch> Touched;

    public double PlantAt = 0.2, Now;
    public CueView View;
    public CueFeel Felt;
    public int Pictures;
    /// <summary>What the cue ball does after a strike. Null: it stays, and the table waits for the next one.</summary>
    public MadeUpBall Rolling;
    private readonly Random _random;
    private double _last = -1;

    public MadeUpHands(int seed)
    {
        _random = new Random(seed);
        PutBall();
    }

    public double Radius => Scene.Table.Radius;

    public void PutBall(double? x = null, double? y = null)
    {
        Ball = new V3(x ?? Ball.x, y ?? Ball.y, 0);
        Scene.Layout.Put(PoolBalls.Cue, Ball.x, Ball.y);
    }

    public double Gauss() => Math.Sqrt(-2 * Math.Log(1 - _random.NextDouble())) * Math.Cos(2 * Math.PI * _random.NextDouble());

    public double Between(double from, double to) => from + (to - from) * _random.NextDouble();

    private V3 Shake(double size) => new(size * Gauss(), size * Gauss(), size * Gauss());

    /// <summary>Along the real cue: through the bridge and the point on the ball.</summary>
    public V3 Line(out V3 bridge)
    {
        V3 right = new(Way.y, -Way.x, 0);
        V3 aim = V3.Add(V3.Add(new V3(Ball.x, Ball.y, Radius), right, Side), new V3(0, 0, 1), High);
        bridge = V3.Add(V3.Add(new V3(Ball.x, Ball.y, 0), right, Side), Way, -BridgeBehind);
        bridge.z = LineHigh ?? CueClearance.BridgeHeight(Scene, bridge.x, bridge.y);
        V3 line = aim - bridge;
        return line * (1 / line.Len);
    }

    /// <summary>The real fist.</summary>
    public V3 Fist(double time)
    {
        V3 line = Line(out V3 bridge), fist = V3.Add(bridge, line, Forward(time) - FistBehind);
        return Beside == null ? fist : fist + Beside(time);
    }

    /// <summary>m/s along the cue.</summary>
    public double RealSpeed(double time) => (Forward(time + 1e-5) - Forward(time - 1e-5)) / 2e-5;

    /// <summary>The next picture, or a lost one.</summary>
    public void Picture()
    {
        double wait = 1 / Rate;
        Now += wait * (1 + Uneven * (2 * _random.NextDouble() - 1));
        while (_random.NextDouble() < Missing)
        {
            Now += wait;
        }
        V3 line = Line(out V3 bridge), real = Fist(Now - Lead), shake = Shake(Tremble), shown = real + shake;
        if (Lead > 0)
        {
            V3 speed = (Fist(Now - Lead + 1e-5) - Fist(Now - Lead - 1e-5)) * (1 / 2e-5);
            shown = V3.Add(shown, speed + Shake(8 * Tremble), Lead); // Its speed trembles as well.
        }
        bool isGripping = Grips(ref bridge);
        V3 alone = line + Shake(0.3 * Math.PI / 180 * Tremble / Rough), palm = V3.Add(bridge, new V3(0, 0, 1), -0.02) + Shake(Tremble);
        CueInput input = new()
        {
            Shown = Now, Seconds = _last < 0 ? 0 : Now - _last, IsReady = true, IsCueSeen = true, IsBridgeSeen = true,
            Grip = shown, GripNow = real + shake, Lead = Lead, Alone = alone * (1 / alone.Len),
            Bridge = BridgeBeside == null ? palm : palm + BridgeBeside(Now), IsPlantHeld = Now >= PlantAt, IsHighHeld = isGripping,
            Eyes = new V3(Ball.x - Way.x, Ball.y - Way.y, 0.6), Look = Way,
        };
        _last = Now;
        Disturb?.Invoke(Now, ref input);
        Felt = Stroke.Step(input, Scene, out View);
        Pictures++;
        if (Stroke.TryStrike(out CueStrike strike))
        {
            Strikes.Add(strike);
            Struck?.Invoke(strike);
            if (Rolling != null)
            {
                Rolling.Start(strike, Ball, Radius);
                Scene.MayStrike = false;
                Scene.Rolls = Rolling.At;
            }
        }
        if (Stroke.TryTouch(out PoolTouch touch))
        {
            Touches.Add(touch);
            Rolling?.Touch(touch);
            Touched?.Invoke(touch);
        }
        Seen?.Invoke(input, View, Felt);
    }

    /// <summary>How high his bridge hand is, and whether it holds its grip.</summary>
    private bool Grips(ref V3 bridge)
    {
        if (!IsCalm)
        {
            bridge.z += IsGripped ? 0.02 : 0; // The bridge is as high as the palm.
            return IsGripped;
        }
        bridge.z = CueClearance.BridgeHeight(Scene, bridge.x, bridge.y); // On the cloth, however steep his cue is.
        double since = Now - PlantAt - 0.5;
        if (!IsGripped || since < 0)
        {
            _lifts = double.NaN;
            return false;
        }
        double wanted = LineHigh ?? bridge.z;
        _lifts = double.IsNaN(_lifts) ? wanted - View.Bridge.z + 0.02 * Math.Sign(wanted - View.Bridge.z) : _lifts;
        bridge.z += _lifts * Math.Max(0, Math.Min(1, (since - 0.05) / 0.25)); // He squeezes, and then he lifts.
        return since < 0.4; // Letting go of it changes nothing.
    }

    public void Until(double time)
    {
        while (Now < time)
        {
            Picture();
        }
    }

    /// <summary>How an arm moves at the touch.</summary>
    public enum Kind { Faster, Even, Slower }

    /// <summary>
    /// A whole stroke: he stands, draws back, turns and goes through the ball with this speed, 3 cm in front of where he
    /// stood. The swing is a sine, as an arm's.
    /// </summary>
    /// <returns>When the real tip gets there.</returns>
    public double Swing(double speed, Kind kind, double from = 0.7, double gap = 0.03)
    {
        from = IsGripped && IsCalm ? Math.Max(from, PlantAt + 1.0) : from;
        double size = speed <= 0.3 ? 0.10 : speed <= 1 ? 0.15 : speed <= 2 ? 0.20 : speed <= 4 ? 0.28 : 0.50;
        const double part = 0.85;
        double peak = kind == Kind.Even ? speed : speed / part, turning = peak / size;
        double angle = kind == Kind.Even ? 0.5 * Math.PI : kind == Kind.Faster ? Math.Asin(part) : Math.PI - Math.Asin(part);
        double even = kind == Kind.Even ? Math.Max(0.05, 0.05 / speed) : 0; // Seconds before and after the touch.
        double back = size * (1 - Math.Cos(angle)) + speed * even - gap;
        double turn = from + Math.Max(0.4, 4 * Math.Abs(back)), touch = turn + angle / turning + even;
        Forward = time =>
        {
            if (time < from)
            {
                return 0;
            }
            if (time < turn)
            {
                return -back * 0.5 * (1 - Math.Cos(Math.PI * (time - from) / (turn - from)));
            }
            double t = time - turn, half = 0.5 * Math.PI / turning;
            if (kind == Kind.Even && t > half)
            {
                double plain = Math.Min(t - half, 2 * even);
                return -back + size + speed * plain + size * Math.Sin(Math.Min(0.5 * Math.PI, turning * (t - half - plain)));
            }
            return -back + size * (1 - Math.Cos(Math.Min(Math.PI, turning * t)));
        };
        return touch;
    }
}

/// <summary>
/// A cue ball after a strike, on one line: it slides, then rolls, and may meet another ball. The numbers are those of the
/// real physics (a level strike in the middle makes 1.33 times the speed of the tip), but it can be seen at a glance what
/// has to come out.
/// </summary>
internal sealed class MadeUpBall
{
    private const double Tick = 0.0005, Slides = 1.96, Rolls = 0.098, Gain = 1.329;
    private readonly double[] _places = new double[24000];
    private int _known;
    private double _start, _speed, _spin, _radius;
    private V3 _from, _way;

    /// <summary>Metres to a ball in front of it, and a cushion behind that. The other ball takes this part of its speed.</summary>
    public double Other = 100, Takes = 0.96, Cushion = 100;

    public double Speed => _speed;

    public double Place => _places[Math.Max(0, _known - 1)];

    public void Start(in CueStrike strike, V3 from, double radius)
    {
        _from = new V3(from.x, from.y, radius);
        double level = Math.Sqrt(strike.Way.x * strike.Way.x + strike.Way.y * strike.Way.y);
        _way = new V3(strike.Way.x / level, strike.Way.y / level, 0);
        _start = strike.At;
        _radius = radius;
        _known = 1;
        _places[0] = 0;
        _speed = Gain * strike.Speed;
        _spin = 2.5 * _speed * strike.High / radius;
    }

    private void Work(double time)
    {
        for (; _known < _places.Length && _known * Tick <= time + Tick; _known++)
        {
            double slip = _speed - _spin;
            if (Math.Abs(slip) > 3.5 * Slides * Tick)
            {
                _speed -= Math.Sign(slip) * Slides * Tick;
                _spin += Math.Sign(slip) * 2.5 * Slides * Tick;
            }
            else
            {
                _speed = _spin = Math.Sign(_speed) * Math.Max(0, Math.Abs(_speed) - Rolls * Tick);
            }
            double place = _places[_known - 1] + _speed * Tick;
            if (place >= Other && _speed > 0)
            {
                _speed *= 1 - Takes;
                Other = 100;
            }
            else if (place >= Cushion && _speed > 0)
            {
                _speed = _spin = -0.8 * _speed;
            }
            _places[_known] = place;
        }
    }

    public bool At(double shown, out V3 place)
    {
        place = _from;
        if (_known == 0)
        {
            return false; // Nobody has struck it.
        }
        double time = Math.Max(0, shown - _start);
        Work(time + 2 * Tick);
        int before = Math.Max(0, Math.Min(_known - 2, (int)(time / Tick)));
        double share = time / Tick - before;
        place = V3.Add(_from, _way, _places[before] + (_places[before + 1] - _places[before]) * share);
        return true;
    }

    public void Touch(in PoolTouch touch)
    {
        double time = touch.Seconds - PoolStrike.TouchAt;
        // Back to that moment. What it rolled since then at an even speed is near enough.
        int tick = Math.Max(1, (int)(time / Tick));
        double gain = touch.Speed == 0 ? -1.329 * _speed : Gain * (touch.MetresPerSecond - _speed);
        if (touch.Speed > 0 && gain <= 0)
        {
            return;
        }
        _known = Math.Min(_known, tick + 1);
        _speed += gain;
        _spin += 2.5 * gain * touch.HighMetres / _radius;
    }
}
