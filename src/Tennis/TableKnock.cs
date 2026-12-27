using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// The blade knocks against the table. There is no real table to stop the hand, so without a sound and a touch nobody
/// knows that he is in it: low balls were missed by a bat that had gone through the table.
///
/// It is told once, when the blade comes in, and not again before it was clear of the table. A hand that lies at the edge
/// trembles, and would rattle otherwise. No game objects.
/// </summary>
internal sealed class TableKnock
{
    private const double Thick = 0.025;                    // Metres, of the table's top.
    private const double Half = Swing.Reach - Ball.R;      // Of the blade.
    private const double Clear = 0.010;                    // Metres from the table, or the next knock isn't one.
    private const double Again = 0.15;                     // Seconds between two knocks at least.
    private const double LongGap = 0.1;                    // Seconds between two pictures. Nobody knows what the bat did in between.
    private const int Around = 16;

    // On both faces, two rings: with the outer one alone the table's edge would slip through between two of them.
    private static readonly V3[] Points = Make();

    private BatPose _last;
    private double _lastAt = double.NaN, _knockedAt = double.NegativeInfinity;
    private bool _isArmed;

    private static V3[] Make()
    {
        var points = new V3[4 * Around];
        for (int i = 0; i < points.Length; i++)
        {
            double angle = 2.0 * Math.PI * (i % Around) / Around, size = i % (2 * Around) < Around ? 1.0 : 0.66;
            points[i] = new V3(i < 2 * Around ? Half : -Half, size * Swing.HalfAcross * Math.Cos(angle), size * Swing.HalfLong * Math.Sin(angle));
        }
        return points;
    }

    /// <summary>Once for each picture, with the bat as it is drawn.</summary>
    /// <param name="isSure">Its controller is seen, and the table stands still. Whatever comes after a gap is no knock.</param>
    public bool See(double shown, in BatPose bat, bool isSure, out News knock)
    {
        knock = default;
        double since = shown - _lastAt;
        BatPose last = _last;
        _last = bat;
        _lastAt = isSure ? shown : double.NaN;
        if (!isSure || !(since > 1e-4 && since < LongGap))
        {
            _isArmed = false;
            return false;
        }
        double nearest = double.MaxValue, soonest = 2.0, speed = 0.0;
        V3 where = default;
        // Most of the time the bat is far away, and that is quickly said.
        if (Beside(bat.Place) < Swing.HalfLong + Clear + (bat.Place - last.Place).Len)
        {
            foreach (V3 point in Points)
            {
                V3 from = last.Place + last.Way.Turn(point), to = bat.Place + bat.Way.Turn(point);
                nearest = Math.Min(nearest, Beside(to));
                if (Enters(from, to, out double part, out double deep) && part < soonest)
                {
                    soonest = part;
                    speed = deep / since;
                    where = V3.Add(from, to - from, part);
                }
            }
        }
        bool isKnock = _isArmed && soonest <= 1.0;
        _isArmed = nearest > Clear || (_isArmed && !isKnock);
        double at = shown - since * (1.0 - soonest);
        if (!isKnock || speed < TennisNumbers.KnocksFrom || at - _knockedAt < Again)
        {
            return false;
        }
        _knockedAt = at;
        knock = new News { Kind = NewsKind.BladeOnTable, At = at, Place = where, Strength = speed };
        return true;
    }

    /// <summary>How far a place is from the table's top, in metres, along the axis that says most. Below 0: in it.</summary>
    private static double Beside(V3 p) =>
        Math.Max(Math.Max(Math.Abs(p.x) - Ball.HalfLength, Math.Abs(p.y) - Ball.HalfWidth), Math.Max(p.z, -Thick - p.z));

    /// <summary>
    /// Whether a point that goes straight from one place to the next comes into the table's top on its way. A fast blade is
    /// above it in one picture and below it in the next one.
    /// </summary>
    /// <param name="part">Of the way, until then.</param>
    /// <param name="deep">How far the whole way goes into the side that it came through, in metres.</param>
    private static bool Enters(V3 from, V3 to, out double part, out double deep)
    {
        double enters = double.NegativeInfinity, leaves = double.PositiveInfinity;
        part = deep = 0.0;
        bool isWithin = Cross(from.x, to.x, -Ball.HalfLength, Ball.HalfLength, ref enters, ref leaves, ref deep)
            && Cross(from.y, to.y, -Ball.HalfWidth, Ball.HalfWidth, ref enters, ref leaves, ref deep)
            && Cross(from.z, to.z, -Thick, 0.0, ref enters, ref leaves, ref deep);
        part = enters;
        return isWithin && enters >= 0.0 && enters <= 1.0 && enters <= leaves;
    }

    // One of the three axes: when the point is between the two sides of the table.
    private static bool Cross(double from, double to, double low, double high, ref double enters, ref double leaves, ref double deep)
    {
        double way = to - from;
        if (Math.Abs(way) < 1e-12)
        {
            return from >= low && from <= high;
        }
        double first = ((way > 0.0 ? low : high) - from) / way, last = ((way > 0.0 ? high : low) - from) / way;
        deep = first > enters ? Math.Abs(way) : deep;
        enters = Math.Max(enters, first);
        leaves = Math.Min(leaves, last);
        return true;
    }
}
