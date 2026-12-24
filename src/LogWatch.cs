using System;
using System.Collections.Generic;

namespace HundoBuddy;

// What the ship's log keeps an eye on. Each waits until something is over before it says so. Pure code, for testing.

/// <summary>How deep something goes, told once when it comes up again, or stays there.</summary>
internal sealed class DepthWatch
{
    internal const float Up = 30f, Stays = 120f, Down = 10f;

    private bool _dives;
    private float _deepest, _highest, _since;
    private string _place = "";

    public DepthWatch() => Reset();

    /// <summary>A new dive begins at the next look.</summary>
    public void Reset()
    {
        _dives = false;
        _highest = float.NegativeInfinity;
    }

    /// <summary>True when a dive is over. Then metres and at say how deep it was, and where.</summary>
    public bool Next(float now, float depth, string place, out int metres, out string at)
    {
        if (!_dives)
        {
            // On the way up nothing begins, or one dive would be told in several pieces.
            _highest = Math.Min(_highest, depth);
            if (depth >= _highest + Down)
            {
                _dives = true;
                _deepest = float.NegativeInfinity;
            }
        }
        if (_dives && depth > _deepest)
        {
            if (depth > _deepest + 1f) // It is never quite still.
            {
                _since = now;
            }
            _deepest = depth;
            _place = place;
        }
        metres = (int)_deepest;
        at = _place;
        if (!_dives || (depth > _deepest - Up && now - _since < Stays))
        {
            return false;
        }
        _dives = false;
        _highest = depth;
        return true;
    }

    /// <summary>It is over now, for example because you left the ship. False when there was none.</summary>
    public bool End(out int metres, out string at)
    {
        metres = (int)_deepest;
        at = _place;
        bool wasOne = _dives;
        Reset();
        return wasOne;
    }
}

/// <summary>Where somebody is. Passing through a corner of a region doesn't count.</summary>
internal sealed class PlaceWatch
{
    internal const float Stays = 20f;

    private string _here, _next = "";
    private float _since;

    /// <summary>Wherever you are at the next look, you didn't just get there.</summary>
    public void Reset()
    {
        _here = null;
        _next = "";
    }

    /// <summary>The place that was reached, or null.</summary>
    public string Next(float now, string place)
    {
        if (place.Length > 0)
        {
            _here ??= place;
        }
        if (place.Length == 0 || place == _here)
        {
            _next = "";
            return null;
        }
        if (place != _next)
        {
            _next = place;
            _since = now;
        }
        if (now - _since < Stays)
        {
            return null;
        }
        _here = place;
        _next = "";
        return place;
    }
}

/// <summary>
/// The large creatures near the ship. It is told only once one is gone, so the log is never a warning: what you read
/// there, you got away from.
/// </summary>
internal sealed class CreatureWatch
{
    internal const float Near = 40f, Far = 80f, GoneFor = 20f;

    private sealed class Visit
    {
        public string Creature;
        public float Closest, SeenAt;
    }

    private readonly List<Visit> _visits = new();

    public void Reset() => _visits.Clear();

    /// <param name="metres">How far it is from the hull.</param>
    public void See(string creature, float metres, float now)
    {
        Visit visit = _visits.Find(one => one.Creature == creature);
        if (visit == null && metres < Near)
        {
            visit = new Visit { Creature = creature, Closest = metres };
            _visits.Add(visit);
        }
        if (visit != null && metres < Far)
        {
            visit.Closest = Math.Min(visit.Closest, metres);
            visit.SeenAt = now;
        }
    }

    /// <summary>True when one is gone. There can be more than one, so ask again.</summary>
    public bool Left(float now, out string creature, out int closest)
    {
        int i = _visits.FindIndex(visit => now - visit.SeenAt >= GoneFor);
        creature = i < 0 ? null : _visits[i].Creature;
        closest = i < 0 ? 0 : (int)_visits[i].Closest;
        if (i >= 0)
        {
            _visits.RemoveAt(i);
        }
        return i >= 0;
    }
}

/// <summary>A hull that was nearly gone, told once it is safe again.</summary>
internal sealed class HullWatch
{
    internal const float Nearly = 0.15f, Safe = 0.5f;

    private float _least = 1f;

    public void Reset() => _least = 1f;

    /// <param name="left">1 is a whole hull.</param>
    public bool Next(float left, out int percent)
    {
        _least = Math.Min(_least, left);
        percent = Math.Max(1, (int)Math.Round(_least * 100f));
        if (_least >= Nearly || left <= Safe)
        {
            return false;
        }
        _least = 1f;
        return true;
    }
}

/// <summary>Things that come in a row and are told together, once there was none for a while.</summary>
internal sealed class RowWatch
{
    internal const float Quiet = 60f;

    internal sealed class Row
    {
        public int Count;
        public string Place; // Of the last one. It is told later, and perhaps from somewhere else.
        public readonly List<string> Names = new(); // Of everyone who had a part in it.
    }

    private Row _row;
    private float _last;

    public void Reset() => _row = null;

    public void Another(float now, string place, params string[] names)
    {
        _row ??= new Row();
        _row.Count++;
        _row.Place = place;
        _row.Names.AddRange(Array.FindAll(names, name => !_row.Names.Contains(name)));
        _last = now;
    }

    public bool Next(float now, out Row row)
    {
        row = null;
        return now - _last >= Quiet && End(out row);
    }

    /// <summary>It is over now, for example because you left the ship. False when there was none.</summary>
    public bool End(out Row row)
    {
        row = _row;
        _row = null;
        return row != null;
    }
}

/// <summary>
/// What is also said at once: a record, and the loss of the ship. Everyone aboard writes it down and tells the others, so
/// you would hear it several times. Each kind counts for itself, because a ship can reach a new depth and be lost there.
/// </summary>
internal sealed class NewsWatch
{
    internal const float Pause = 60f;

    private readonly Dictionary<Deed, float> _said = new();

    public void Reset() => _said.Clear();

    /// <summary>Whether to say it now.</summary>
    public bool Next(Deed kind, float now)
    {
        if (!(kind is Deed.ShipDepth or Deed.DiveDepth or Deed.Lost)
            || (_said.TryGetValue(kind, out float at) && now - at < Pause))
        {
            return false;
        }
        _said[kind] = now;
        return true;
    }
}
