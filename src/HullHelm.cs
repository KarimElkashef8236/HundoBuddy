using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>
/// When a friend's hand on the wheel is a danger to the ship, because of what is parked on its hull.
///
/// Every game that can do this holds the vehicles itself. A game without it, or with an older HundoBuddy, only hears
/// where they are. To it they are heavy things floating beside the ship, a moment behind. While somebody else steers,
/// that doesn't matter, because only the pilot's game counts what hits the ship. But when he steers himself and hears
/// nothing for three seconds, because the internet or the other PC hangs, his ship sails on into vehicles that stand
/// still, and then they are thrown after it. In a test that sank the ship.
///
/// So they are let go when he takes the helm, and nothing can be parked while he plays. Pure code, for testing.
/// </summary>
internal sealed class HullHelm
{
    /// <summary>The first version that holds vehicles on the hull.</summary>
    public static readonly ModVersion First = new(0, 7, 0);

    /// <summary>Seconds at the helm until a friend who hasn't answered yet counts as one without HundoBuddy.</summary>
    private const float NoAnswer = 12f;

    private readonly Dictionary<ushort, float> _since = new();

    /// <summary>Called about once a second for every friend.</summary>
    /// <param name="steers">Whether he sits at the helm.</param>
    /// <param name="can">His game is new enough.</param>
    /// <param name="lacks">His game surely isn't.</param>
    public bool IsDanger(ushort friend, bool steers, bool can, bool lacks, float seconds)
    {
        if (!steers || can)
        {
            _since.Remove(friend);
            return false;
        }
        _since.TryGetValue(friend, out float since);
        _since[friend] = since += seconds;
        return lacks || since >= NoAnswer;
    }

    public void Clear() => _since.Clear();

    public static string Text(string name, string what) =>
        $"{name}'s game can't hold {what} on the hull, so the clamps let go before the ship sails. For that, every player needs HundoBuddy {First}.";
}
