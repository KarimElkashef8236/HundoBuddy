using System;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

/// <summary>
/// A bat in a real hand, seen through a headset: the hand sways and trembles, each picture has an error of its own and one
/// that wanders, and the driver guesses where the bat will be two pictures later. "Calm" as in real.md of 0.8.0: 0.3 mm and
/// 0.1 degrees new in each picture. What a real headset does was never measured.
/// </summary>
internal sealed class ShakyBat
{
    private const double Degree = Math.PI / 180.0, WandersFor = 0.15;
    private const int Waves = 14, Slow = 8;

    private readonly Random _random;
    private readonly double _ahead;
    private readonly double[] _rates = new double[6 * Waves], _sizes = new double[6 * Waves], _starts = new double[6 * Waves];
    private V3 _place, _way;
    private double _last = double.NaN;

    public ShakyBat(Random random, double rate)
    {
        _random = random;
        _ahead = 2.0 / rate;
        for (int i = 0; i < _rates.Length; i++)
        {
            bool isSlow = i % Waves < Slow, isPlace = i < 3 * Waves;
            _rates[i] = 2.0 * Math.PI * (isSlow ? 0.15 + 1.6 * random.NextDouble() : 7.5 + 3.5 * random.NextDouble());
            _sizes[i] = (isPlace ? (isSlow ? 0.003 : 0.00015) : (isSlow ? 0.8 : 0.1) * Degree) * Math.Sqrt(2.0 / (isSlow ? Slow : Waves - Slow));
            _starts[i] = 2.0 * Math.PI * random.NextDouble();
        }
    }

    private V3 Any(double size) => new V3(Arm.Normal(_random), Arm.Normal(_random), Arm.Normal(_random)) * size;

    private V3 Wave(int first, double t)
    {
        double One(int axis)
        {
            double sum = 0.0;
            for (int i = axis * Waves; i < (axis + 1) * Waves; i++)
            {
                sum += _sizes[i] * Math.Sin(_rates[i] * t + _starts[i]);
            }
            return sum;
        }
        return new V3(One(first), One(first + 1), One(first + 2));
    }

    /// <summary>Where the hand really is when it wants to be there.</summary>
    public BatPose Real(Func<double, BatPose> wanted, double t)
    {
        BatPose pose = wanted(t);
        pose.Place += Wave(0, t);
        pose.Way = Rot.FromVector(Wave(3, t)).After(pose.Way);
        return pose;
    }

    /// <summary>What the game is told.</summary>
    public RawBat Seen(Func<double, BatPose> wanted, double t)
    {
        const double H = 5e-4;
        BatPose now = Real(wanted, t - _ahead), before = Real(wanted, t - _ahead - H), after = Real(wanted, t - _ahead + H);
        V3 speed = (after.Place - before.Place) * (0.5 / H) + Any(0.02), turning = after.Way.After(before.Way.Back()).ToVector() * (0.5 / H) + Any(0.05);
        double keeps = double.IsNaN(_last) ? 0.0 : Math.Exp(-Math.Max(0.0, t - _last) / WandersFor), adds = Math.Sqrt(1.0 - keeps * keeps);
        _last = t;
        _place = _place * keeps + Any(0.0005 * adds);
        _way = _way * keeps + Any(0.2 * Degree * adds);
        return new RawBat
        {
            Place = V3.Add(now.Place, speed, _ahead) + _place + Any(0.0003),
            Way = Rot.FromVector(_way + Any(0.1 * Degree)).After(Rot.FromVector(turning * _ahead).After(now.Way)).Even(), IsValid = true,
        };
    }
}
