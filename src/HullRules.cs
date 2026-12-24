using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What the Cyclops should say when its health drops.</summary>
internal enum HullWarning { None, Low, Critical }

/// <summary>The sums and sentences of ShipHull, apart from the game so they can be tested.</summary>
internal static class HullRules
{
    /// <summary>What to say when health went from one fraction to another. Nothing for a ship that is lost: it says more than that.</summary>
    internal static HullWarning Warning(float before, float now)
    {
        if (!(now > 0f))
        {
            return HullWarning.None;
        }
        if (now < 0.25f && before >= 0.25f)
        {
            return HullWarning.Critical;
        }
        return now < 0.5f && before >= 0.5f ? HullWarning.Low : HullWarning.None;
    }

    /// <summary>
    /// The part of the ship behind a place on the hull, in the ship's axes: the bow is at -z, up is +y. Walls are where
    /// the game's own list of rooms has them.
    /// </summary>
    internal static string RoomAt(Vector3 place)
    {
        if (place.y < -1f)
        {
            return place.z < -10.25f ? "the locker room" : place.z < -3.95f ? "the vehicle bay" : "the lower engine room";
        }
        return place.z < -11f ? "the helm" : place.z < 1.9f ? "the vehicle bay" : "the engine room";
    }

    /// <summary>Which side to swim to. With the bow at -z, +x is on the left.</summary>
    internal static string SideOf(Vector3 place) => place.y > 5f ? "on top" : place.x > 0f ? "left side" : "right side";

    /// <summary>One note for all holes that are in the set of bits.</summary>
    internal static string LeakNote(int holes, IReadOnlyList<Vector3> places, bool explain)
    {
        var rooms = new List<string>();
        int count = 0;
        string side = "";
        for (int i = 0; i < places.Count; i++)
        {
            if ((holes & (1 << i)) == 0)
            {
                continue;
            }
            count++;
            side = SideOf(places[i]);
            string room = RoomAt(places[i]);
            if (!rooms.Contains(room))
            {
                rooms.Add(room);
            }
        }
        if (count == 0)
        {
            return null;
        }
        string how = !explain ? "" : count == 1 ? " Weld it from outside." : " Weld them from outside.";
        if (count == 1)
        {
            return $"Leak at {rooms[0]}, {side}.{how}";
        }
        if (rooms.Count == 1)
        {
            return $"{count} leaks at {rooms[0]}.{how}";
        }
        if (rooms.Count > 3)
        {
            return $"{count} leaks all over the ship.{how}";
        }
        string last = rooms[rooms.Count - 1];
        rooms.RemoveAt(rooms.Count - 1);
        return $"Leaks at {string.Join(", ", rooms)} and {last}.{how}";
    }

    internal static string AbandonNote(int seconds, bool aboard) => aboard
        ? $"Abandon ship! The Cyclops explodes in {seconds} seconds."
        : $"The Cyclops is breaking up. It explodes in {seconds} seconds.";

    internal static string LastCall(int seconds) =>
        seconds > 1 ? $"{seconds} seconds left! Get out of the Cyclops now." : "Get out of the Cyclops now!";

    /// <summary>Whole seconds left, as sent to the others: 1 to 18.</summary>
    internal static int SecondsLeft(float endsAt, float now) => Mathf.Clamp(Mathf.CeilToInt(endsAt - now), 1, ShipHull.SecondsToLeave);
}

/// <summary>
/// When to send the ship's health: soon after it changed, never more than once a second, and once more after the last
/// change. The slow refilling of the last tenth doesn't need a message for every step.
/// </summary>
internal sealed class HealthNews
{
    private const float Between = 1f, Quiet = 1.5f;
    private const float Worth = 0.01f; // Of the ship's full health.

    private float _shared, _seen, _seenAt, _sentAt;

    /// <summary>The others know this much already.</summary>
    public void Start(float health, float now)
    {
        _shared = _seen = health;
        _seenAt = now;
        _sentAt = now - Between;
    }

    public bool Due(float health, float full, float now)
    {
        if (health != _seen)
        {
            _seen = health;
            _seenAt = now;
        }
        if (health == _shared || now - _sentAt < Between)
        {
            return false;
        }
        return Math.Abs(health - _shared) >= full * Worth || now - _seenAt >= Quiet;
    }

    /// <summary>The others know the health from the last call of Due: it was sent, or it came from them.</summary>
    public void Done(float now)
    {
        _shared = _seen;
        _sentAt = now;
    }
}

/// <summary>
/// Which new holes to tell about, and when. Waits a moment so that several at once become one note, keeps some time
/// between notes, and leaves out holes that were welded in the meantime. Holes are bits.
/// </summary>
internal sealed class LeakNews
{
    private const float Gather = 0.5f, Between = 6f;

    private int _known, _fresh;
    private float _notBefore, _quietUntil;

    /// <summary>These holes are nothing new.</summary>
    public void Start(int holes)
    {
        _known = holes;
        _fresh = 0;
    }

    /// <summary>The holes to tell about now, or 0.</summary>
    public int Update(int holes, float now)
    {
        int sprung = holes & ~_known;
        _known = holes;
        if (_fresh == 0 && sprung != 0)
        {
            _notBefore = Mathf.Max(now + Gather, _quietUntil);
        }
        _fresh = (_fresh | sprung) & holes;
        if (_fresh == 0 || now < _notBefore)
        {
            return 0;
        }
        int tell = _fresh;
        _fresh = 0;
        _quietUntil = now + Between;
        return tell;
    }
}
