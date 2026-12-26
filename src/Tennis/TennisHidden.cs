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
    public void Take(GameObject whole, List<Transform> kept, bool alsoCanvases)
    {
        whole.GetComponentsInChildren(false, Found);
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
        whole.GetComponentsInChildren(false, FoundCanvases);
        foreach (Canvas one in FoundCanvases)
        {
            if (one.enabled && !IsBelow(one.transform, kept))
            {
                one.enabled = false;
                _canvases.Add(one);
            }
        }
        FoundCanvases.Clear();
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

    private static readonly Collider[] Touched = new Collider[256];

    private readonly List<Thing> _things = new();
    private float _next;

    public int Count => _things.Count;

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
        var middle = new Vector3((TennisShapes.HallLeft + TennisShapes.HallRight) / 2f, (TennisShapes.HallFloor + TennisShapes.HallTop) / 2f,
            (TennisShapes.HallBack + TennisShapes.HallFront) / 2f);
        var size = new Vector3(TennisShapes.HallRight - TennisShapes.HallLeft, TennisShapes.HallTop - TennisShapes.HallFloor,
            TennisShapes.HallFront - TennisShapes.HallBack);
        int count = Physics.OverlapBoxNonAlloc(ship.TransformPoint(middle), size * 0.5f, Touched, ship.rotation, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            GameObject whole = WholeOf(Touched[i]);
            Touched[i] = null;
            if (whole && !TennisHidden.IsBelow(whole.transform, kept))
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
        foreach (Thing known in _things)
        {
            if (ReferenceEquals(known.Whole, whole))
            {
                known.IsHere = true;
                return;
            }
        }
        var thing = new Thing { Whole = whole, IsHere = true };
        _things.Add(thing); // First, so that one that fails halfway is given back like any other.
        thing.Hidden.Take(whole, kept, alsoCanvases: true);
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
