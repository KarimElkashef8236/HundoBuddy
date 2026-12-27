using System;
using System.Globalization;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// One line for each stroke in HundoBuddy's own log on this PC: how far the hand drifted, how fast, and whether pictures
/// were missing. No names, and nothing is sent. The numbers for "Steady" were guessed; after one evening they are known.
/// </summary>
internal sealed class StrokeDiary
{
    private const double Still = 0.05; // m/s.

    private struct Numbers
    {
        public double Planted, First, Last, Longest, Trembles;
        public int Pictures, Lost, Looks;
        public V3 Aimed;
    }

    // Of the bridge that stands now, and of the last stroke that reached the ball. Whether a ball was potted is known
    // seconds later, and until then the hands have long let go.
    private Numbers _now, _done;
    private int _stood;
    private double _behind;
    private V3 _grip, _before;

    /// <summary>One picture while the bridge stands.</summary>
    public void See(in CueInput input, in CueView view)
    {
        if (view.State is not (CueState.Planted or CueState.OnRest or CueState.Lost))
        {
            _now = default;
            _stood = 0;
            _behind = 0;
            return;
        }
        _now.Planted = _now.Pictures == 0 ? input.Shown : _now.Planted;
        _now.Longest = _now.Pictures == 0 ? 0 : Math.Max(_now.Longest, input.Shown - _now.Last);
        _now.Last = input.Shown;
        _now.Pictures++;
        _now.Lost += input.IsCueSeen ? 0 : 1;
        if (Math.Abs(view.Speed) < Still && input.IsCueSeen)
        {
            _now.Aimed = view.Way; // The last one in which he stood still is the one that he aimed with.
            _now.First = input.Shown;
            if (++_stood > 2)
            {
                // Three places of a hand that stands: what they are off a line is only trembling, 18 times its square.
                V3 bend = input.Grip - _grip * 2 + _before;
                _now.Trembles += V3.Dot(bend, bend) / 18;
                _now.Looks++;
            }
        }
        else
        {
            _stood = 0;
        }
        _before = _grip;
        _grip = input.Grip;
        if (_behind > 0 && view.Behind <= 0)
        {
            _done = _now;
        }
        _behind = view.Behind;
    }

    /// <summary>The line for the log, when the balls lie still again.</summary>
    public string Line(in CueStrike strike, SteadyHelp steady, bool isPotted)
    {
        double turned = _done.Aimed.Len > 0 ? Math.Acos(Math.Max(-1, Math.Min(1, V3.Dot(_done.Aimed, strike.Way)))) * 180 / Math.PI : double.NaN;
        double rate = _done.Last > _done.Planted ? (_done.Pictures - 1) / (_done.Last - _done.Planted) : 0;
        double trembles = _done.Looks > 0 ? Math.Sqrt(_done.Trembles / _done.Looks) : double.NaN;
        return string.Format(CultureInfo.InvariantCulture,
            "Pool stroke: {0:0.00} m/s, side {1:0.0} mm, high {2:0.0} mm, the line turned {3:0.00} degrees since standing still {4:0.00} s before, "
            + "the hand trembles {5:0.00} mm, steady {6}, {7:0} pictures a second, longest gap {8:0} ms, hand unseen in {9} of {10}, {11}.",
            strike.Speed, strike.Side * 1000, strike.High * 1000, turned, strike.At - _done.First, trembles * 1000, steady, rate,
            _done.Longest * 1000, _done.Lost, _done.Pictures, isPotted ? "potted" : "not potted");
    }

    public void Restart()
    {
        _now = _done = default;
        _stood = 0;
        _behind = 0;
    }
}
