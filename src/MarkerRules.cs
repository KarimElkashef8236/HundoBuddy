using System;

namespace HundoBuddy;

/// <summary>
/// Turns a button into "hold to aim, let go to place". A short press does nothing, and so does letting go after a menu
/// opened or a tool was drawn in the meantime. Pure code, for testing.
/// </summary>
internal sealed class HoldToPlace
{
    public enum Step { Idle, Aiming, Place }

    public const float HoldFor = 0.25f;

    private bool _down, _cancelled;
    private float _since;

    /// <param name="allowed">Whether the player is free to point at things now.</param>
    public Step Update(float now, bool down, bool allowed)
    {
        if (!down)
        {
            bool place = _down && !_cancelled && allowed && now - _since >= HoldFor;
            _down = false;
            return place ? Step.Place : Step.Idle;
        }
        if (!_down)
        {
            _down = true;
            _cancelled = false;
            _since = now;
        }
        _cancelled |= !allowed; // Stays so until the button is let go.
        return !_cancelled && now - _since >= HoldFor ? Step.Aiming : Step.Idle;
    }
}

/// <summary>How "look here" markers look and when they go away. Pure code, for testing.</summary>
internal static class MarkerRules
{
    public const float Reach = 80f;          // How far you can point, in metres.
    public const float NothingHit = 30f;     // Where it goes in open water.
    public const float MaxFromSender = 150f; // Further than anyone can point, with room for a player on the move.
    public const byte OnShip = 1;            // Sent with a marker that sails along with a Cyclops.
    public const float ShipWithin = 40f;     // How far that ship may have come since, or be off in the other game.
    private const float Arrived = 3f;
    private const float FarAway = 6f;

    /// <summary>Someone has to swim there, so it goes away when they arrive. One placed right next to you just times out sooner.</summary>
    public static bool EndsOnArrival(float nearestPlayer) => nearestPlayer > FarAway;

    public static float Lifetime(bool endsOnArrival) => endsOnArrival ? 60f : 15f;

    public static bool IsThere(float nearestPlayer) => nearestPlayer < Arrived;

    /// <summary>
    /// Whether the pointer goes on past this part of the ship you are in. The Cyclops's window panes are called
    /// glass_front, glass_left and so on. Behind one of those you are outside, and no other part is in the way.
    /// </summary>
    public static bool SeesPast(string part, ref bool outside) => outside |= part.StartsWith("glass_", StringComparison.Ordinal);

    /// <summary>The dot's width at some distance: about one degree of what you see, but never tiny.</summary>
    public static float DotSize(float distance) => Math.Max(0.05f, distance * 0.0175f);

    /// <summary>How high the pin is that takes the place of the dot. Its head is a little wider than the dot was.</summary>
    public static float PinHeight(float distance) => 2f * DotSize(distance);
}
