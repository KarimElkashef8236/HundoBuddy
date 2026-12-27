using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The vehicles on the hull in the hologram of the ship next to the helm, as small amber figures at their places, as large
/// against the ship as they are. While the figures aren't there yet, balls take their place.
/// They hang where the hologram has its own icons for fires and leaks, as the dots of the crew do.
/// </summary>
internal static class HullDots
{
    // The balls, in metres: wide, high and long.
    private static Vector3 _moth = new(0.045f, 0.028f, 0.055f), _suit = new(0.036f, 0.06f, 0.036f);
    private static Color _color = new(1f, 0.62f, 0.12f);

    private const float LookEvery = 0.5f;

    private static readonly Dictionary<HullBerth, Transform> Shown = new();
    private static bool _areFigures;
    private static readonly List<HullBerth> Gone = new();
    private static SubRoot _ship;
    private static CyclopsHolographicHUD _hologram;
    private static Material _look;
    private static float _nextLook;

    public static void Tick()
    {
        if (Time.unscaledTime < _nextLook)
        {
            return;
        }
        _nextLook = Time.unscaledTime + LookEvery;
        SubRoot ship = HullDock.OnHologram.Value && Player.main ? Player.main.currentSub : null;
        if (ship && (!ship.isCyclops || ship.subDestroyed))
        {
            ship = null;
        }
        if (ship != _ship)
        {
            Reset();
            _ship = ship;
            _hologram = ship ? ship.GetComponentInChildren<CyclopsHolographicHUD>(true) : null;
        }
        if (!_ship || !_hologram || !_hologram.iconHolder)
        {
            return;
        }
        Figures.Want();
        if (Figures.AreReady && !_areFigures)
        {
            RemoveAll(); // The balls. They are made again below.
            _areFigures = true;
        }
        foreach (KeyValuePair<HullBerth, Transform> shown in Shown)
        {
            if (!shown.Value || !Shows(shown.Key))
            {
                Gone.Add(shown.Key);
            }
        }
        foreach (HullBerth gone in Gone)
        {
            Remove(Shown[gone]);
            Shown.Remove(gone);
        }
        Gone.Clear();
        foreach (HullBerth berth in HullParking.All)
        {
            if (Shows(berth) && !Shown.ContainsKey(berth))
            {
                Shown[berth] = Make(berth);
            }
        }
    }

    private static bool Shows(HullBerth berth) => berth.Ride != null && berth.Stays && berth.Ship == _ship && HullParking.All.Contains(berth);

    private static Transform Make(HullBerth berth)
    {
        Transform holder = _hologram.iconHolder;
        if (!_look)
        {
            _look = Figures.Look(_color);
        }
        Transform figure = Figures.Make(Figures.Of(berth.Suit), holder, _look), dot = figure ? figure : Markers.MakeDot(holder, _look);
        dot.gameObject.layer = holder.gameObject.layer;
        dot.localScale = figure ? Vector3.one * Figures.Size(berth.Suit, _hologram.uiScale) : (berth.Suit ? _suit : _moth) / Mathf.Max(0.01f, holder.lossyScale.x);
        dot.localRotation = HullPlaces.Facing;
        dot.localPosition = HullPlaces.At(berth.News.Place, berth.Suit) * _hologram.uiScale;
        return dot;
    }

    private static void Remove(Transform dot)
    {
        if (dot) Object.Destroy(dot.gameObject);
    }

    private static void RemoveAll()
    {
        foreach (Transform dot in Shown.Values)
        {
            Remove(dot);
        }
        Shown.Clear();
    }

    public static void Reset()
    {
        RemoveAll();
        _areFigures = false;
        if (_look) Object.Destroy(_look);
        _look = null;
        _ship = null;
        _hologram = null;
        _nextLook = 0f;
    }
}
