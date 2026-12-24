using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The outside of a Cyclops, seen from behind, from below and from above. In the ship's axes: the bow is at negative z.
///
/// The numbers are those of the boxes the ship bumps into things with. They matter: the keel hangs seven metres under the
/// ship's middle but the tail only three, and the tail ends 28 metres behind it but the wings only seven. Measured from
/// one flat face, a slope would seem metres closer or further away than it is.
/// </summary>
internal sealed class HullSide
{
    /// <summary>One block of the hull that would hit something: the middle of its outer face, and half its size.</summary>
    internal readonly struct Block
    {
        public readonly Vector3 Face, Half;

        public Block(Vector3 face, Vector3 half)
        {
            Face = face;
            Half = half;
        }
    }

    /// <summary>The end of the tail, the lowest part of the keel, and half the width over the wings.</summary>
    public const float Stern = 27.7f, Keel = -7.25f, Wide = 6.45f;

    public readonly Vector3 Way;
    /// <summary>Points on the hull, spread over this side of it.</summary>
    public readonly Vector3[] Points;
    /// <summary>The same side as a few blocks, for things that are smaller than the gaps between the points.</summary>
    public readonly Block[] Blocks;

    private HullSide(Vector3 way, Vector3[] points, Block[] blocks)
    {
        Way = way;
        Points = points;
        Blocks = blocks;
    }

    public static HullSide Of(OutsideWay way) => way switch
    {
        OutsideWay.Astern => Behind,
        OutsideWay.Below => Under,
        OutsideWay.Above => Over,
        _ => throw new ArgumentOutOfRangeException(nameof(way)),
    };

    private static readonly HullSide Behind = new(Vector3.forward,
        new Vector3[]
        {
            // The tail, down to the keel, the engine room, the landing legs, the wings and the tower.
            new(0f, 1f, Stern), new(0f, 3.5f, 26.4f), new(0f, -1.2f, 26f), new(2f, 3f, 26f), new(-2f, 3f, 26f), new(2f, -1f, 26f), new(-2f, -1f, 26f),
            new(0f, -2.5f, 25.9f), new(1.5f, -2.8f, 14.1f), new(-1.5f, -2.8f, 14.3f), new(0f, -4f, 12.7f), new(0f, -5.5f, 7.1f), new(0f, -7f, 2.3f),
            new(3f, 3.5f, 14.4f), new(-3f, 3.5f, 14.4f), new(3f, 0.5f, 13.3f), new(-3f, 0.5f, 15f), new(3.5f, -5f, 2.7f), new(-3.5f, -5f, 3.2f),
            new(5f, 1f, 7.5f), new(-5f, 1f, 6.9f), new(6.2f, 1f, -15.8f), new(-6.2f, 1f, -16.4f), new(1.8f, 6.8f, 0.5f), new(-1.8f, 6.8f, 0.5f), new(0f, 7.4f, -2.4f),
        },
        new Block[]
        {
            new(new(0f, 0.9f, Stern), new(2.2f, 2.4f, 0f)), new(new(0f, 0.35f, 15f), new(3.1f, 3.75f, 0f)), new(new(0f, -5.6f, 8.8f), new(1.3f, 1.6f, 0f)),
            new(new(0f, -4.8f, 3.2f), new(4.7f, 1.9f, 0f)), new(new(0f, 0.9f, 7.5f), new(5.2f, 0.9f, 0f)), new(new(0f, 5.7f, 0.5f), new(2.1f, 1.95f, 0f)),
            new(new(0f, 0.95f, -3f), new(6.4f, 0.9f, 0f)),
        });

    private static readonly HullSide Under = new(Vector3.down,
        new Vector3[]
        {
            // Along the keel from the bow to the tail, then the wings, the hull beside the keel, the legs and the fins.
            new(0f, -0.9f, -25.5f), new(0f, -6.8f, -22f), new(0f, -6.9f, -17f), new(0f, -6.9f, -12f), new(0f, -7.1f, -7f), new(0f, -7.2f, -1f),
            new(0f, -6.7f, 3f), new(0f, -5.2f, 8f), new(0f, -3.4f, 13f), new(0f, -2.8f, 19f), new(0f, -0.1f, 27f),
            new(5f, 0.1f, -15f), new(-5f, 0.1f, -15f), new(5f, 0f, 4f), new(-5f, 0.1f, 4f), new(3f, -1.6f, -18f), new(-3f, -1.6f, -18f),
            new(3f, -2.2f, -8f), new(-3f, -2.2f, -8f), new(3f, -1.6f, 10f), new(-3f, -1.6f, 10f), new(3.5f, -6.7f, 0f), new(-3.5f, -6.7f, 0f),
            new(2f, -1.5f, 24f), new(-2f, -1.5f, 24f),
        },
        new Block[]
        {
            new(new(0f, Keel, -9.8f), new(1.4f, 0f, 13f)), new(new(0f, -6.4f, 6f), new(1.3f, 0f, 2.8f)), new(new(0f, -4.9f, 11.8f), new(1.3f, 0f, 3f)),
            new(new(0f, -2.8f, 21f), new(2.2f, 0f, 6.7f)), new(new(0f, -6.7f, 0.4f), new(4.7f, 0f, 2.8f)), new(new(0f, -2.6f, -5f), new(3.1f, 0f, 20f)),
            new(new(0f, 0f, -6f), new(6f, 0f, 13.5f)),
        });

    private static readonly HullSide Over = new(Vector3.up,
        new Vector3[]
        {
            // Along the back from the bow over the tower to the tail, then the wings, the hull beside it and the fins.
            new(0f, 2.3f, -25.5f), new(0f, 4.6f, -21f), new(0f, 5.4f, -16f), new(0f, 6.2f, -11f), new(0f, 7f, -6.5f), new(0f, 7.6f, -3f),
            new(0f, 7.3f, 0f), new(0f, 4.1f, 5f), new(0f, 4f, 11f), new(0f, 3.9f, 17f), new(0f, 3.9f, 25f),
            new(5f, 1.8f, -15f), new(-5f, 1.8f, -15f), new(5f, 1.8f, 4f), new(-5f, 1.8f, 4f), new(3f, 4.2f, -18f), new(-3f, 4.2f, -18f),
            new(3f, 4.1f, -8f), new(-3f, 4.1f, -8f), new(3f, 4.1f, 1f), new(-3f, 4.1f, 1f), new(3f, 4f, 12f), new(-3f, 4f, 12f),
            new(2f, 3.3f, 24f), new(-2f, 3.3f, 24f),
        },
        new Block[]
        {
            new(new(0f, 7.68f, -2.9f), new(2.1f, 0f, 3.4f)), new(new(0f, 7f, -11.3f), new(2.1f, 0f, 5f)), new(new(0f, 5.4f, -20.8f), new(2.1f, 0f, 4.5f)),
            new(new(0f, 4.2f, -4f), new(3.1f, 0f, 19f)), new(new(0f, 1.83f, -6f), new(6f, 0f, 13.5f)), new(new(0f, 3.9f, 20.5f), new(2.2f, 0f, 6f)),
        });
}

/// <summary>
/// Finds the nearest ground on one side of the hull, a slice of water at a time, from near to far. Pure code, for testing.
///
/// Every point on the hull looks straight out from where it is. The first of them to meet ground gives the distance, so
/// it is counted from the part of the ship that would hit it.
/// </summary>
internal sealed class SeaGauge
{
    private const float Step = 1f;
    private const int Slices = OutsideView.Reach + 1;

    private readonly HullSide _side;
    private readonly float[] _before; // What each point met in the slice before.
    private int _slice;
    private float _groundAt = float.PositiveInfinity;

    public SeaGauge(HullSide side)
    {
        _side = side;
        _before = new float[side.Points.Length];
    }

    /// <summary>Whether it has looked all the way once.</summary>
    public bool Looked { get; private set; }

    /// <summary>Whether that part of the world isn't loaded, so what is there isn't known.</summary>
    public bool Unknown { get; private set; }

    /// <summary>Metres from the hull to the ground, once the ship has gone this far that way. Infinite when there is none in reach.</summary>
    public float Clear(float gone) => Mathf.Max(0f, _groundAt - gone);

    /// <summary>
    /// How deep in the ground a place is, from the game's map: from -1 in open water to 1 inside, 0 at the surface. Within
    /// a metre of the surface the map says it more finely.
    /// </summary>
    public static float Depth(byte type, byte density) => density != 0 ? (density - 126) / 126f : type != 0 ? 1f : -1f;

    /// <summary>
    /// How much further along the way a place is than the middle of its block. The map only knows the middle of each cubic
    /// metre, so without this the distance would be up to half a metre off, and change as the ship drifts.
    /// </summary>
    /// <param name="place">In the map's own metres.</param>
    public static float FromMiddle(Vector3 place, Vector3 way) =>
        (place.x - Mathf.Floor(place.x) - 0.5f) * way.x + (place.y - Mathf.Floor(place.y) - 0.5f) * way.y
        + (place.z - Mathf.Floor(place.z) - 0.5f) * way.z;

    /// <summary>Looks at the next slice. False when that was the last one, or there was something in it.</summary>
    /// <param name="depthAt">Depth at a place in the ship's axes, or NaN when it isn't known.</param>
    /// <param name="gone">How far the ship has gone that way, in metres from wherever counting began.</param>
    public bool Look(Func<Vector3, float> depthAt, float gone)
    {
        float away = _slice * Step, nearest = float.PositiveInfinity;
        bool unknown = false;
        for (int i = 0; i < _before.Length; i++)
        {
            float depth = depthAt(_side.Points[i] + _side.Way * away), before = _before[i];
            _before[i] = depth;
            if (float.IsNaN(depth))
            {
                unknown = true;
            }
            else if (depth >= 0f)
            {
                // The surface is somewhere between this slice and the last one, where the depth is 0.
                float at = _slice == 0 ? 0f : away - Step * depth / (depth - before);
                nearest = Mathf.Min(nearest, at);
            }
        }
        if (nearest <= OutsideView.Reach)
        {
            return Done(gone + nearest, false);
        }
        if (unknown)
        {
            return Done(gone + away, true);
        }
        return ++_slice < Slices || Done(float.PositiveInfinity, false);
    }

    private bool Done(float groundAt, bool unknown)
    {
        _groundAt = groundAt;
        Unknown = unknown;
        Looked = true;
        _slice = 0;
        return false;
    }
}
