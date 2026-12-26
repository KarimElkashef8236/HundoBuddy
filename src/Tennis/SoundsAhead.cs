using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// The sounds that have begun before their time, as long as they can still be taken back: my own stroke, and what the ball
/// will touch. When the ball goes another way, the knock on the table, the net, the floor or a wall doesn't happen.
///
/// Each is known by the time that it was told for. It was once guessed which one was meant, and only the last bounce on the
/// table was remembered: then one heard a wall that the ball never touched, and the bat was silent instead. No game objects.
/// </summary>
/// <typeparam name="T">What stops the sound.</typeparam>
internal sealed class SoundsAhead<T>
{
    private const int Room = 8;              // Nothing touches more things than that within the 120 ms that are told ahead.
    private const double SameSound = 0.001;  // Seconds. It is taken back for the very time that it was told for.
    private const double SameStroke = 0.08;  // Seconds. A stroke this soon after the one that was told ahead is that one.

    private readonly T[] _touches = new T[Room];
    private readonly double[] _touchAt = new double[Room];
    private int _next;
    private T _stroke;
    private double _strokeAt;

    public SoundsAhead() => Clear();

    public void Clear()
    {
        for (int i = 0; i < Room; i++)
        {
            _touchAt[i] = double.NaN;
        }
        _strokeAt = double.NaN;
    }

    public void TellTouch(double at, T sound)
    {
        _touches[_next] = sound;
        _touchAt[_next] = at;
        _next = (_next + 1) % Room;
    }

    public void TellStroke(double at, T sound)
    {
        _stroke = sound;
        _strokeAt = at;
    }

    /// <summary>I have struck the ball. False when that has to be heard still, because nobody knew it before.</summary>
    public bool IsHeardAlready(double stroke)
    {
        bool isTold = Math.Abs(stroke - _strokeAt) <= SameStroke; // No, when none was told.
        _strokeAt = double.NaN;
        return isTold;
    }

    /// <summary>What was told for this time doesn't happen. False when it has been taken back already.</summary>
    public bool TryTake(double at, out T sound)
    {
        double best = Math.Abs(at - _strokeAt);
        bool isStroke = best < SameSound;
        best = isStroke ? best : SameSound;
        int touch = -1;
        for (int i = 0; i < Room; i++)
        {
            if (Math.Abs(at - _touchAt[i]) < best)
            {
                best = Math.Abs(at - _touchAt[i]);
                touch = i;
            }
        }
        if (touch >= 0)
        {
            return Take(touch, out sound);
        }
        sound = _stroke;
        _strokeAt = isStroke ? double.NaN : _strokeAt;
        return isStroke;
    }

    /// <summary>Whatever the ball was to touch after a stroke, one by one. It flies somewhere else now.</summary>
    public bool TryTakeAfter(double stroke, out T sound)
    {
        for (int i = 0; i < Room; i++)
        {
            if (_touchAt[i] > stroke)
            {
                return Take(i, out sound);
            }
        }
        sound = default;
        return false;
    }

    private bool Take(int touch, out T sound)
    {
        sound = _touches[touch];
        _touchAt[touch] = double.NaN;
        return true;
    }
}
