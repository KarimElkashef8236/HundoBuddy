using System;
using UnityEngine;
using WorldStreaming;

namespace HundoBuddy;

/// <summary>
/// How much water is left behind, below or above a Cyclops, for the outside screen.
///
/// The ground is looked up in the game's map of the terrain, like the cruise control does (see SeaAhead), because the
/// ground you can bump into only exists near you, and the stern is fifty metres from the helm. A little of it is read
/// each frame. Wrecks, bases and other ships aren't in that map, so a few blocks as big as the hull feel for those.
/// </summary>
internal sealed class SeaAround
{
    private const int SlicesPerFrame = 2, SlicesAtFirst = 4;
    private const float FeelEvery = 0.06f;
    private const float Thick = 0.25f; // Half of what a block measures the way it goes.

    private readonly Transform _ship;
    private readonly HullSide _side;
    private readonly SeaGauge _ground;
    private readonly Func<Vector3, float> _depthAt;
    private readonly float[] _thingAt;
    private readonly int _solid;
    private Vector3 _place;
    private float _gone, _nextFeel;
    private int _block, _felt;

    private LargeWorldStreamer _world;
    private BatchOctreesStreamer _map;
    private Matrix4x4 _toWorld;
    private Vector3 _wayInWorld, _mapStart;

    public SeaAround(SubRoot ship, OutsideWay way)
    {
        Way = way;
        _ship = ship.transform;
        _side = HullSide.Of(way);
        _ground = new SeaGauge(_side);
        _depthAt = DepthAt;
        _thingAt = new float[_side.Blocks.Length];
        for (int i = 0; i < _thingAt.Length; i++)
        {
            _thingAt[i] = float.PositiveInfinity;
        }
        // Whatever the ship itself would bump into, but the ground, which the map knows.
        _solid = LayerID.DefaultCollisionMask & ~(1 << LayerID.TerrainCollider);
        _place = _ship.position;
    }

    public OutsideWay Way { get; }

    /// <summary>Whether it has looked all the way once.</summary>
    public bool Looked => _ground.Looked && _felt >= _thingAt.Length;

    /// <summary>Metres from the hull to the first thing in the way. Infinite when there is nothing in reach.</summary>
    public float Clear => Mathf.Min(_ground.Clear(_gone), Nearest());

    /// <summary>Whether it only ends there because that part of the world hasn't loaded.</summary>
    public bool Unknown => _ground.Unknown && _ground.Clear(_gone) <= Nearest();

    /// <summary>Called every frame while the ship goes that way.</summary>
    public void Tick(float now)
    {
        Vector3 place = _ship.position;
        _wayInWorld = _ship.TransformDirection(_side.Way);
        _gone += Vector3.Dot(place - _place, _wayInWorld);
        _place = place;

        _world = LargeWorldStreamer.main;
        _map = _world && _world.streamerV2 ? _world.streamerV2.octreesStreamer : null;
        _mapStart = _map != null ? _world.land.transform.InverseTransformPoint(Vector3.zero) : Vector3.zero;
        _toWorld = _ship.localToWorldMatrix;
        int slices = Looked ? SlicesPerFrame : SlicesAtFirst;
        for (int i = 0; i < slices && _ground.Look(_depthAt, _gone); i++)
        {
        }
        if (now >= _nextFeel)
        {
            _felt++;
            _nextFeel = _felt < _thingAt.Length ? 0f : now + FeelEvery; // The first round without a pause.
            Feel(_block);
            _block = (_block + 1) % _thingAt.Length;
        }
    }

    private float DepthAt(Vector3 place)
    {
        Vector3 at = _toWorld.MultiplyPoint3x4(place);
        return _map != null && SeaAhead.TryRead(_world, _map, at, out byte type, out byte density)
            ? SeaGauge.Depth(type, density) + SeaGauge.FromMiddle(at + _mapStart, _wayInWorld)
            : float.NaN;
    }

    private float Nearest()
    {
        float nearest = float.PositiveInfinity;
        foreach (float at in _thingAt)
        {
            nearest = Mathf.Min(nearest, at);
        }
        return Mathf.Max(0f, nearest - _gone);
    }

    /// <summary>Moves one block of the hull that way, to where it would touch something.</summary>
    private void Feel(int block)
    {
        HullSide.Block hull = _side.Blocks[block];
        Vector3 from = _ship.TransformPoint(hull.Face - _side.Way * Thick);
        Vector3 half = hull.Half + new Vector3(Mathf.Abs(_side.Way.x), Mathf.Abs(_side.Way.y), Mathf.Abs(_side.Way.z)) * Thick;
        _thingAt[block] = _gone + SeaAhead.FirstThing(from, half, _wayInWorld, _ship.rotation, OutsideView.Reach, _solid, _ship);
    }
}
