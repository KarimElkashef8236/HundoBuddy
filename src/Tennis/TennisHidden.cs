using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// Things of the game that aren't drawn for a while, for this player only. The renderers keep their own switch, which the
/// game and Nitrox use themselves. Canvases have no other one than that.
///
/// It only takes what is visible at that moment, and gives back exactly that. So whatever somebody else has hidden stays
/// hidden, and two of these can never disagree about the same thing.
/// </summary>
internal sealed class TennisHidden
{
    private static readonly List<Renderer> Found = new();
    private static readonly List<Canvas> FoundCanvases = new();

    private readonly List<Renderer> _renderers = new();
    private readonly List<Canvas> _canvases = new();

    public int Count => _renderers.Count + _canvases.Count;

    /// <summary>Hides what is drawn below this object, except the clip proxy, which keeps the sea out of the ship.</summary>
    /// <param name="kept">Whatever is below one of these stays.</param>
    /// <param name="alsoSleeping">Also what is switched off right now, so that it can't appear later.</param>
    public void Take(GameObject whole, List<Transform> kept, bool alsoCanvases, bool alsoSleeping = false)
    {
        whole.GetComponentsInChildren(alsoSleeping, Found);
        foreach (Renderer one in Found)
        {
            if (!one.forceRenderingOff && !IsBelow(one.transform, kept) && !one.TryGetComponent(out WaterClipProxy _))
            {
                one.forceRenderingOff = true;
                _renderers.Add(one);
            }
        }
        Found.Clear();
        if (!alsoCanvases)
        {
            return;
        }
        whole.GetComponentsInChildren(alsoSleeping, FoundCanvases);
        foreach (Canvas one in FoundCanvases)
        {
            if (one.enabled && !IsBelow(one.transform, kept))
            {
                one.enabled = false;
                if (!_canvases.Contains(one)) // The game may have switched it on again.
                {
                    _canvases.Add(one);
                }
            }
        }
        FoundCanvases.Clear();
    }

    /// <summary>Canvases that somebody has switched on again meanwhile. Called every frame, by whoever can't have that.</summary>
    public void Hold()
    {
        foreach (Canvas one in _canvases)
        {
            if (one && one.enabled)
            {
                one.enabled = false;
            }
        }
    }

    /// <summary>Everything visible again. What was destroyed meanwhile is left out.</summary>
    public void Give()
    {
        foreach (Renderer one in _renderers)
        {
            if (one)
            {
                one.forceRenderingOff = false;
            }
        }
        _renderers.Clear();
        foreach (Canvas one in _canvases)
        {
            if (one)
            {
                one.enabled = true;
            }
        }
        _canvases.Clear();
    }

    internal static bool IsBelow(Transform thing, List<Transform> roots)
    {
        foreach (Transform root in roots)
        {
            if (root && thing.IsChildOf(root))
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>
/// What stands or lies where the hall is: things that were built there, dropped items, the pet. They are found by their
/// colliders, because looking through the whole ship every second would be felt.
/// </summary>
internal sealed class TennisRoom
{
    private sealed class Thing
    {
        public GameObject Whole;
        public readonly TennisHidden Hidden = new();
        public bool IsHere;
    }

    private const float Every = 1f;

    /// <summary>The hall's own box, in the axes of the ship.</summary>
    internal static readonly Bounds Hall = Between(TennisShapes.HallLeft, TennisShapes.HallRight, TennisShapes.HallBack, TennisShapes.HallFront);

    private static readonly Collider[] Touched = new Collider[512]; // Most of them are the ship's own.

    private readonly List<Thing> _things = new();
    private Bounds _box = Hall;
    private float _next;

    public int Count => _things.Count;

    /// <summary>It is hidden right now, with all that is below it.</summary>
    public bool Has(GameObject whole) => Find(whole) != null;

    /// <summary>Where to look, in the axes of the ship. Another box is looked at in the next <see cref="Hide"/>.</summary>
    public Bounds Box
    {
        get => _box;
        set
        {
            if (_box != value)
            {
                _box = value;
                _next = 0f;
            }
        }
    }

    /// <summary>Also pets and fish that swim through. Not where you see all the rest of the ship: they would come and go.</summary>
    public bool AlsoCreatures { get; set; } = true;

    /// <summary>A box from the floor to the top of the hall.</summary>
    internal static Bounds Between(float left, float right, float back, float front) => new(
        new Vector3((left + right) / 2f, (TennisShapes.HallFloor + TennisShapes.HallTop) / 2f, (back + front) / 2f),
        new Vector3(right - left, TennisShapes.HallTop - TennisShapes.HallFloor, front - back));

    /// <summary>Called every frame while the hall is there. Looks once a second.</summary>
    /// <param name="kept">Players, and everything of the tennis.</param>
    public void Hide(Transform ship, List<Transform> kept, float now)
    {
        if (now < _next)
        {
            return;
        }
        _next = now + Every;
        foreach (Thing thing in _things)
        {
            thing.IsHere = false;
        }
        int count = Physics.OverlapBoxNonAlloc(ship.TransformPoint(_box.center), _box.extents, Touched, ship.rotation, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            GameObject whole = WholeOf(Touched[i]);
            Touched[i] = null;
            if (whole && !TennisHidden.IsBelow(whole.transform, kept) && (AlsoCreatures || !whole.GetComponent<Creature>()))
            {
                Add(whole, kept);
            }
        }
        for (int i = _things.Count - 1; i >= 0; i--)
        {
            if (!_things[i].IsHere)
            {
                _things[i].Hidden.Give(); // Taken along, taken down, or swum away.
                _things.RemoveAt(i);
            }
        }
    }

    // The ship itself has colliders here, too. It is none of these.
    private static GameObject WholeOf(Collider collider)
    {
        Component whole = collider.GetComponentInParent<Constructable>();
        whole = whole ? whole : collider.GetComponentInParent<Pickupable>();
        whole = whole ? whole : collider.GetComponentInParent<Creature>();
        return whole ? whole.gameObject : null;
    }

    private void Add(GameObject whole, List<Transform> kept)
    {
        Thing thing = Find(whole);
        if (thing == null)
        {
            thing = new Thing { Whole = whole };
            _things.Add(thing); // First, so that one that fails halfway is given back like any other.
        }
        thing.IsHere = true;
        thing.Hidden.Take(whole, kept, alsoCanvases: true); // Each time: a fabricator gets a new model for whatever a friend makes there.
    }

    private Thing Find(GameObject whole)
    {
        foreach (Thing known in _things)
        {
            if (ReferenceEquals(known.Whole, whole))
            {
                return known;
            }
        }
        return null;
    }

    public void Give()
    {
        foreach (Thing thing in _things)
        {
            thing.Hidden.Give();
        }
        _things.Clear();
        _next = 0f;
    }
}
