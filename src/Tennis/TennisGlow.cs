using System;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// What shines around the ball: a soft halo that makes it easy to find at the far end, and the trail of its last tenth of
/// a second. Both are one mesh, so they are drawn at once. It is turned towards your eyes in every picture.
/// Plain numbers in arrays that are used again and again. Everything is in the axes of the table.
/// </summary>
internal sealed class TennisGlow
{
    internal const int Around = 20, Along = 12;
    internal const int Corners = 2 * Around + 2 * Along;

    private const int Kept = 32;           // Pictures. At 120 a second the trail needs 13.
    private const double Longest = 0.100;  // Seconds.
    private const float Fastest = 45f;     // Metres a second. Faster is no ball, but one that was put somewhere else.

    // Not constants, so they can be tried out while the game runs.
    private static float _halo = 0.030f, _haloShare = 0.15f, _trailShare = 0.35f, _hint = 0.30f;

    private static readonly Color Over = new(1f, 0.45f, 0.05f), Under = new(0.15f, 0.45f, 1f);

    public readonly Vector3[] Places = new Vector3[Corners];
    public readonly Color[] Colors = new Color[Corners];

    private readonly Vector3[] _was = new Vector3[Kept];
    private readonly double[] _when = new double[Kept];
    private int _count, _newest;
    private Vector3 _side = Vector3.right;
    private float _spin;

    /// <summary>Corners of the triangles. They never change.</summary>
    public static int[] Order()
    {
        var order = new int[6 * Around + 6 * (Along - 1)];
        int at = 0;
        for (int i = 0; i < Around; i++)
        {
            int next = (i + 1) % Around;
            at = Square(order, at, 2 * i, 2 * i + 1, 2 * next + 1, 2 * next);
        }
        for (int i = 0; i < Along - 1; i++)
        {
            int a = 2 * Around + 2 * i;
            at = Square(order, at, a, a + 1, a + 3, a + 2);
        }
        return order;
    }

    private static int Square(int[] order, int at, int a, int b, int c, int d)
    {
        order[at] = order[at + 3] = a;
        order[at + 1] = b;
        order[at + 2] = order[at + 4] = c;
        order[at + 5] = d;
        return at + 6;
    }

    /// <summary>The ball was put somewhere else, or it is in a hand: no trail.</summary>
    public void Restart() => _count = 0;

    /// <param name="over">Turns a second, above 0 for topspin and below for backspin.</param>
    public void Step(Vector3 ball, double shown, Vector3 eyes, float over)
    {
        if (_count > 0)
        {
            double since = shown - _when[_newest];
            if (since < 0 || since > Longest || (ball - _was[_newest]).magnitude > Fastest * since + 0.02)
            {
                Restart();
            }
        }
        _spin = _count == 0 ? over : _spin + (over - _spin) * 0.3f;
        _newest = (_newest + 1) % Kept;
        _was[_newest] = ball;
        _when[_newest] = shown;
        _count = Math.Min(_count + 1, Kept);
        Halo(ball, eyes);
        Trail(ball, shown, eyes);
    }

    private void Halo(Vector3 ball, Vector3 eyes)
    {
        Vector3 to = (eyes - ball).normalized;
        Vector3 across = Vector3.Cross(Math.Abs(to.y) < 0.95f ? Vector3.up : Vector3.right, to).normalized;
        Vector3 up = Vector3.Cross(to, across);
        for (int i = 0; i < Around; i++)
        {
            double around = 2.0 * Math.PI * i / Around;
            Vector3 way = across * (float)Math.Cos(around) + up * (float)Math.Sin(around);
            Places[2 * i] = ball + way * (0.9f * TennisShapes.BallRadius);
            Places[2 * i + 1] = ball + way * _halo;
            Colors[2 * i] = new Color(1f, 1f, 1f, _haloShare);
            Colors[2 * i + 1] = new Color(1f, 1f, 1f, 0f);
        }
    }

    private void Trail(Vector3 ball, double shown, Vector3 eyes)
    {
        float hint = _hint * Mathf.Clamp01((Math.Abs(_spin) - 15f) / 10f);
        Color color = Color.Lerp(Color.white, _spin > 0f ? Over : Under, hint);
        double oldest = _when[(_newest - _count + 1 + Kept) % Kept];
        int newer = _newest, older = _newest;
        Vector3 last = ball;
        for (int i = 0; i < Along; i++)
        {
            double time = Math.Max(shown - Longest * i / (Along - 1), oldest);
            while (_when[older] > time)
            {
                newer = older;
                older = (older - 1 + Kept) % Kept;
            }
            double span = _when[newer] - _when[older];
            Vector3 at = span > 0 ? Vector3.Lerp(_was[older], _was[newer], (float)((time - _when[older]) / span)) : _was[older];
            if (i > 0)
            {
                // Flat towards the eyes. A ball that comes straight at you has no side of its own: it keeps the last one.
                Vector3 side = Vector3.Cross(last - at, eyes - at);
                if (side.sqrMagnitude > 1e-9f)
                {
                    side = side.normalized;
                    _side = Vector3.Dot(side, _side) < 0f ? -side : side;
                }
            }
            last = at;
            float share = (float)i / (Along - 1);
            Vector3 half = _side * (0.5f * TennisShapes.BallRadius * (1f - 0.6f * share));
            int corner = 2 * Around + 2 * i;
            Places[corner] = at - half;
            Places[corner + 1] = at + half;
            color.a = _trailShare * (1f - share);
            Colors[corner] = Colors[corner + 1] = color;
        }
        // The first one had no neighbour yet.
        Vector3 first = _side * (0.5f * TennisShapes.BallRadius);
        Places[2 * Around] = ball - first;
        Places[2 * Around + 1] = ball + first;
    }
}
