using System;

namespace HundoBuddy;

internal enum Trouble { None, LowAir, Hurt }

/// <summary>
/// Decides when one friend needs help, from the oxygen and health Nitrox sends every 3 seconds. Says each thing once,
/// and not again until they have clearly recovered. Pure code, for testing.
/// </summary>
internal sealed class TroubleWatch
{
    public const float NotAgainFor = 60f; // Early in the game a small tank runs low on every dive.
    private const float HurtBelow = 25f, FineAbove = 50f;

    private bool _heard, _lowAir, _hurt;
    private float _lastOxygen;
    private float _lowAirSaidAt = float.NegativeInfinity, _hurtSaidAt = float.NegativeInfinity;

    /// <summary>From the moment something is wrong until they have recovered.</summary>
    public bool InTrouble => _lowAir || _hurt;

    /// <summary>
    /// A quarter of the tank. A little more for the smallest ones, since the number can be 3 seconds old, and less for
    /// big ones, which would warn while there is plenty of time.
    /// </summary>
    public static float LowAirBelow(float capacity) => Math.Min(30f, Math.Max(12f, capacity * 0.25f));

    /// <summary>New numbers arrived. Returns what to tell the player, if anything.</summary>
    public Trouble Update(float now, float oxygen, float capacity, float health)
    {
        bool falling = _heard && oxygen < _lastOxygen;
        _heard = true;
        _lastOxygen = oxygen;
        if (health <= 0f)
        {
            _lowAir = _hurt = false; // Nitrox itself says when someone died.
            return Trouble.None;
        }

        bool newlyHurt = false, newlyLow = false;
        if (_hurt)
        {
            _hurt = !(health > FineAbove);
        }
        else if (health < HurtBelow)
        {
            _hurt = newlyHurt = true;
        }
        if (_lowAir)
        {
            _lowAir = capacity > 0f && !(oxygen > capacity * 0.5f);
        }
        else if (falling && capacity > 0f && oxygen < LowAirBelow(capacity)) // Falling: not someone who just came up for air.
        {
            _lowAir = newlyLow = true;
        }

        // Air first: it leaves less time.
        if (newlyLow && now - _lowAirSaidAt > NotAgainFor)
        {
            _lowAirSaidAt = now;
            return Trouble.LowAir;
        }
        if (newlyHurt && now - _hurtSaidAt > NotAgainFor)
        {
            _hurtSaidAt = now;
            return Trouble.Hurt;
        }
        return Trouble.None;
    }
}

/// <summary>The words about a friend. Pure code, for testing.</summary>
internal static class FriendTexts
{
    private const int DepthStep = 5;

    /// <summary>
    /// The depth to show, in steps of 5 metres, or 0 near the surface. Stays what it was until the friend has moved
    /// most of a step, so it doesn't flicker between two numbers.
    /// </summary>
    public static int Depth(int shown, float depth) =>
        !(Math.Abs(depth - shown) >= DepthStep - 1) ? shown : (int)Math.Round(depth / DepthStep) * DepthStep;

    public static string Label(string label, int depth) => depth > 0 ? $"{label}, {depth} m deep" : label;

    /// <param name="distance">In metres, or negative when it isn't known.</param>
    public static string Warning(string name, Trouble trouble, float distance)
    {
        string what = trouble == Trouble.LowAir ? "is running out of air" : "is badly hurt";
        return distance >= 0f ? $"{name} {what}, {Math.Round(distance)} m away." : $"{name} {what}.";
    }
}
