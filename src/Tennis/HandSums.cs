using System;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// How fast the palm moves, from the places that were shown. It throws the ball, and a ball that leaves a hand faster
/// than the hand moved looks wrong. SteamVR's own speed doesn't fit the shown places when a driver guesses ahead.
/// </summary>
internal sealed class PalmPath
{
    private const double LongestGap = 0.1; // Seconds without a place, and the path begins anew.

    private double _at, _step;
    private Vector3 _place;
    private Vector3 _speed; // Halfway between the last two places.
    private int _known;

    public void Restart() => _known = 0;

    /// <summary>The next place. The curve through the last three of them gives the speed at its end.</summary>
    public Vector3 Step(double shown, Vector3 place)
    {
        double step = shown - _at;
        if (_known > 0 && step > LongestGap)
        {
            _known = 0;
        }
        if (_known > 0 && step < 1e-4)
        {
            return _speed; // The same moment twice says nothing about speed.
        }
        Vector3 speed = _known > 0 ? (place - _place) * (float)(1 / step) : new Vector3(0f, 0f, 0f), now = speed;
        if (_known > 1)
        {
            now += (speed - _speed) * (float)(step / (step + _step));
        }
        _at = shown;
        _step = step;
        _place = place;
        _speed = speed;
        _known = Math.Min(_known + 1, 2);
        return now;
    }
}

/// <summary>
/// Whether there is a free hand at all. Some people play with one controller, and batteries run out. A hand that is out
/// of sight for a moment behind your back isn't gone, and the panel shouldn't jump to the other side for it.
/// </summary>
internal sealed class HandThere
{
    internal const double GoneAfter = 2.0, BackAfter = 0.5; // Seconds.

    private double _since;

    public bool IsThere { get; private set; }

    public void Restart(bool isTracked)
    {
        IsThere = isTracked;
        _since = 0;
    }

    public void Step(bool isTracked, double seconds)
    {
        _since = isTracked == IsThere ? 0 : _since + seconds;
        if (_since >= (IsThere ? GoneAfter : BackAfter))
        {
            Restart(!IsThere);
        }
    }
}

/// <summary>
/// The page "Bat sits wrong". While the free hand's grip is closed, the bat follows it at a third of its movement: a whole
/// hand's width is then a few centimetres, so it can be set exactly. Opening the hand ends one change.
/// </summary>
internal sealed class GripTuning
{
    internal const float Share = 1f / 3f;

    private readonly BatGrip[] _before = new BatGrip[8];
    private int _changes;
    private bool _isHeld, _wasClosed;
    private BatGrip _from;
    private Vector3 _place;
    private Quaternion _way;

    public void Restart()
    {
        _changes = 0;
        _isHeld = _wasClosed = false;
    }

    /// <summary>Once a frame.</summary>
    /// <param name="isClosed">The free hand's grip, and both controllers are seen.</param>
    /// <param name="place">The free controller in the axes of the one with the bat.</param>
    public BatGrip Step(BatGrip grip, in BatGrip start, bool isClosed, Vector3 place, Quaternion way)
    {
        if (isClosed && !_wasClosed)
        {
            Remember(grip);
            _isHeld = true;
            _from = grip;
            _place = place;
            _way = way;
        }
        _isHeld &= isClosed;
        _wasClosed = isClosed;
        return _isHeld
            ? _from.Moved((place - _place) * Share, BatGrip.Share(way * BatGrip.Back(_way), Share), start)
            : grip;
    }

    /// <summary>
    /// For a change that is made at once, like going back to the start. It ends a change that is still held: the closed
    /// hand has only reached for the button, so the grip from before it closed is the one to remember, and that is there
    /// already.
    /// </summary>
    public void Remember(in BatGrip grip)
    {
        if (_isHeld)
        {
            _isHeld = false;
            return;
        }
        if (_changes == _before.Length)
        {
            Array.Copy(_before, 1, _before, 0, --_changes); // The oldest one is forgotten.
        }
        _before[_changes++] = grip;
    }

    /// <returns>The grip before the last change, or the same one when nothing is left to take back.</returns>
    public BatGrip Undo(in BatGrip grip)
    {
        _isHeld = false;
        return _changes == 0 ? grip : _before[--_changes];
    }
}
