using UnityEngine;
using WorldStreaming;

namespace HundoBuddy;

/// <summary>
/// How much open water lies ahead of a Cyclops, for its cruise control.
///
/// The ground you can bump into only exists within about 50 metres of you, and the bow alone is 45 metres from the
/// engine room. So the sea floor is looked up in the game's map of the terrain, which reaches 300 metres. Wrecks, bases
/// and other ships are there from much further away, so a wide cast finds those. Both look at the ship's own outline.
///
/// The map is read a little each frame, a few slices of water at a time, so it never costs a noticeable moment.
/// </summary>
internal sealed class SeaAhead
{
    private const float View = 60f;      // Metres. At full speed the ship needs 34 to stop.
    private const float Bow = 26.5f;     // From the middle of the ship to just before its nose.
    private const float Step = 3f;
    private const int Slices = (int)(View / Step) + 1, SlicesPerFrame = 2;
    private const float CastEvery = 0.1f;

    // The ship from the front, with a metre to spare: a wide hull with the wings, and a narrow part from keel to tower.
    private static readonly Vector2[] Halves = { new(7.4f, 3.6f), new(4.2f, 8.8f) };
    private static readonly float[] Heights = { 0.7f, 0.2f };
    private static readonly float[] NarrowRows = { -8.5f, -5.7f, -2.9f, -0.1f, 2.7f, 5.5f, 8.5f };
    private static readonly float[] WideRows = { -2.9f, -0.1f, 2.7f };

    private const int MostHits = 4096;
    private static RaycastHit[] _hits = new RaycastHit[256];

    private readonly Transform _ship, _axis;
    private readonly int _solid;
    private readonly float[] _thingAt = { float.PositiveInfinity, float.PositiveInfinity };
    private float _sailed, _floorAt = float.PositiveInfinity, _nextCast;
    private bool _unknown;
    private int _slice, _part;

    public SeaAhead(SubRoot ship)
    {
        _ship = ship.transform;
        _axis = ship.subAxis;
        // Whatever the ship itself would bump into.
        for (int layer = 0; layer < 32; layer++)
        {
            _solid |= Physics.GetIgnoreLayerCollision(LayerID.Default, layer) ? 0 : 1 << layer;
        }
        // Everything at once this first time, so it is never set towards a wall.
        for (int i = 0; i < Slices && LookAtSlice(); i++)
        {
        }
        Cast(0);
        Cast(1);
    }

    /// <summary>Metres to the first thing in the way. Infinite when there is nothing in sight.</summary>
    public float Clear => Mathf.Max(0f, Mathf.Min(_floorAt, Mathf.Min(_thingAt[0], _thingAt[1])) - _sailed);

    /// <summary>Whether it is only in the way because that part of the world hasn't loaded.</summary>
    public bool Unknown => _unknown && _floorAt <= Mathf.Min(_thingAt[0], _thingAt[1]);

    /// <summary>Called every frame while under way.</summary>
    public void Tick(float speed, float frame, float now)
    {
        _sailed += speed * frame;
        for (int i = 0; i < SlicesPerFrame && LookAtSlice(); i++)
        {
        }
        if (now >= _nextCast)
        {
            _nextCast = now + CastEvery;
            Cast(_part);
            _part = 1 - _part;
        }
    }

    // ---------- The sea floor ----------

    /// <summary>Looks at the next slice, from near to far. False when it was the last, or there was something in it.</summary>
    private bool LookAtSlice()
    {
        float ahead = _slice * Step;
        LargeWorldStreamer world = LargeWorldStreamer.main;
        BatchOctreesStreamer map = world && world.streamerV2 ? world.streamerV2.octreesStreamer : null;
        Vector3 middle = _ship.position + _axis.forward * (Bow + ahead), right = _axis.right, up = _axis.up;
        bool unknown = map == null, blocked = unknown;
        for (int row = 0; row < NarrowRows.Length && !blocked; row++)
        {
            for (int side = -1; side <= 1 && !blocked; side++)
            {
                blocked = IsGround(world, map, middle + right * (side * 3.7f) + up * NarrowRows[row], out unknown);
            }
        }
        for (int row = 0; row < WideRows.Length && !blocked; row++)
        {
            for (int side = -1; side <= 1 && !blocked; side += 2)
            {
                blocked = IsGround(world, map, middle + right * (side * 7f) + up * WideRows[row], out unknown);
            }
        }
        if (blocked)
        {
            _floorAt = _sailed + ahead;
            _unknown = unknown;
            _slice = 0;
            return false;
        }
        if (++_slice < Slices)
        {
            return true;
        }
        _floorAt = float.PositiveInfinity;
        _unknown = false;
        _slice = 0;
        return false;
    }

    private static bool IsGround(LargeWorldStreamer world, BatchOctreesStreamer map, Vector3 at, out bool unknown)
    {
        unknown = !TryRead(world, map, at, out byte type, out _);
        return unknown || type != 0;
    }

    /// <summary>
    /// What the game's map of the terrain says about a place: the kind of ground, 0 for water, and near the surface how
    /// deep in it. False when that part of the map isn't loaded.
    /// </summary>
    internal static bool TryRead(LargeWorldStreamer world, BatchOctreesStreamer map, Vector3 at, out byte type, out byte density)
    {
        type = density = 0;
        Int3 block = world.GetBlock(at);
        int size = world.blocksPerTree;
        Int3 id = Int3.FloorDiv(block, size);
        Octree tree = map.GetOctree(id);
        if (tree == null)
        {
            return false;
        }
        if (!tree.IsEmpty())
        {
            int node = tree.GetNodeId(block - id * size, size);
            type = tree.GetType(node);
            density = tree.GetDensity(node);
        }
        return true;
    }

    // ---------- Wrecks, bases, other ships ----------

    private void Cast(int part)
    {
        Vector3 from = _ship.position + _axis.forward * Bow + _axis.up * Heights[part];
        var half = new Vector3(Halves[part].x, Halves[part].y, 0.25f);
        _thingAt[part] = _sailed + FirstThing(from, half, _axis.forward, _axis.rotation, View, _solid, _ship);
    }

    /// <summary>Moves a block through the water. Gives the metres to the first thing it would touch, or infinite.</summary>
    /// <param name="half">Half its size.</param>
    internal static float FirstThing(Vector3 from, Vector3 half, Vector3 way, Quaternion turned, float reach, int solid, Transform ship)
    {
        int found;
        do
        {
            found = Physics.BoxCastNonAlloc(from, half, way, _hits, turned, reach, solid, QueryTriggerInteraction.Ignore);
        }
        while (MadeRoom(ref _hits, found));
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < found; i++)
        {
            if (_hits[i].distance < nearest && IsInTheWay(_hits[i].collider, ship))
            {
                nearest = _hits[i].distance;
            }
            _hits[i] = default;
        }
        return nearest;
    }

    /// <summary>
    /// The hits come in no order, and the ship's own walls and furniture can be among them. So when they fill all the
    /// room, the nearest thing outside may be missing. Then this makes twice the room, and it has to be cast again.
    /// </summary>
    internal static bool MadeRoom<T>(ref T[] hits, int found)
    {
        if (found < hits.Length || hits.Length >= MostHits)
        {
            return false;
        }
        hits = new T[hits.Length * 2];
        return true;
    }

    /// <summary>
    /// Not the ship's own parts, nor what is parked on it, nor animals and loose things, which it pushes aside. A reefback
    /// is too big for that.
    /// </summary>
    private static bool IsInTheWay(Collider thing, Transform ship)
    {
        if (!thing || thing.transform.IsChildOf(ship))
        {
            return false;
        }
        foreach (HullBerth berth in HullParking.All) // It goes where the ship goes.
        {
            if (berth.Body && berth.Ship && berth.Ship.transform == ship && thing.transform.IsChildOf(berth.Body.transform))
            {
                return false;
            }
        }
        Rigidbody body = thing.attachedRigidbody;
        if (!body)
        {
            return true;
        }
        if (body.TryGetComponent(out Creature creature))
        {
            return creature is Reefback;
        }
        return !body.TryGetComponent(out Pickupable _) && (body.isKinematic || body.mass > 200f);
    }
}
