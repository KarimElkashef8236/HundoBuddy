using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Whether the ship or base you are in burns or leaks. Then nobody should be playing: foam comes off your view, and the
/// ship's radio turns itself down. A hole in the Cyclops only counts while it is news: many sail on with one for hours.
/// Looked up twice a second for as long as somebody asks.
/// </summary>
internal static class ShipTrouble
{
    private const float LookEvery = 0.5f;

    private static SubRoot _place;
    private static float _nextLook;
    private static bool _trouble;
    private static readonly HoleNews Holes = new();

    public static bool In(SubRoot place)
    {
        if (!place)
        {
            return false;
        }
        float now = Time.unscaledTime;
        if (place != _place || now >= _nextLook)
        {
            if (place != _place)
            {
                Holes.Forget();
            }
            _place = place;
            _nextLook = now + LookEvery;
            _trouble = Look(place, now);
        }
        return _trouble;
    }

    private static bool Look(SubRoot place, float now)
    {
        CyclopsExternalDamageManager hull = place.isCyclops ? place.damageManager : null;
        if (!hull)
        {
            return place.IsLeaking();
        }
        if (hull.subFire && hull.subFire.GetFireCount() > 0)
        {
            return true;
        }
        int open = 0;
        foreach (CyclopsDamagePoint hole in hull.damagePoints)
        {
            open += hole && hole.gameObject.activeSelf ? 1 : 0;
        }
        return Holes.IsNews(open, now);
    }
}

/// <summary>Whether a hole was torn into the hull just now, or whether everybody knows about it and sails on anyway.</summary>
internal sealed class HoleNews
{
    private const float NewsFor = 60f; // Seconds.

    private int _open = -1;
    private float _tornAt = -1000f;

    public void Forget()
    {
        _open = -1;
        _tornAt = -1000f;
    }

    /// <param name="open">How many holes there are now.</param>
    public bool IsNews(int open, float now)
    {
        if (_open >= 0 && open > _open)
        {
            _tornAt = now;
        }
        _open = open;
        return open > 0 && now - _tornAt < NewsFor;
    }
}
