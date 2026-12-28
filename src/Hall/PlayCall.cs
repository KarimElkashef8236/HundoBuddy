using System;
using System.Collections.Generic;

namespace HundoBuddy.Halls;

/// <summary>
/// One line when a friend begins to play, and not one more while he does. He says that he is at the table again and again, and
/// whoever hangs up his bat for a moment hasn't begun anything new either.
/// </summary>
internal sealed class PlayCall
{
    private static double _rests = 45; // Seconds after a line until the same friend is worth another one.

    private readonly Dictionary<ushort, double> _toldAt = new();
    private readonly HashSet<ushort> _playing = new();

    /// <summary>He is at the table. True when that is worth a line now.</summary>
    public bool Begins(ushort player, double now)
    {
        if (!_playing.Add(player) || (_toldAt.TryGetValue(player, out double at) && now - at < _rests))
        {
            return false;
        }
        _toldAt[player] = now;
        return true;
    }

    /// <summary>A few times a second: whoever has left the table can begin anew.</summary>
    public void Keep(Predicate<ushort> isAtTable) => _playing.RemoveWhere(player => !isAtTable(player));

    public void Clear()
    {
        _toldAt.Clear();
        _playing.Clear();
    }
}
