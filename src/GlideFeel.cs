using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The Seaglide's motor, felt in every hand that holds it: a kick when it starts, then a soft purr that rises with the
/// propeller. The purr fades out after a few seconds, because a steady one gets annoying and empties the controllers.
/// </summary>
internal static class GlideFeel
{
    private const float LowBattery = 0.1f; // Of a full one.

    // How it feels. Not constants, so they can be tried out while the game runs.
    private static float _kick = 0.5f, _purr = 0.18f, _tick = 0.6f, _slowest = 45f, _fastest = 110f;

    private static readonly MotorFeel Feel = new();

    /// <summary>Called every frame with the Seaglide in your own hand, if any.</summary>
    public static void Tick(Seaglide mine, bool runs, float now)
    {
        if (!Hooks.SubmersedVr || !GlideTogether.FeelMotor.Value)
        {
            return;
        }
        float spin = runs ? mine.GetActiveScalar() : 0f;
        Haptics.Hand hand = GlideTwoHands.Holds ? Haptics.Hand.Both : Haptics.Hand.Right;
        switch (Feel.Step(now, runs, runs && mine.toggleLights.energyMixin.GetEnergyScalar() < LowBattery))
        {
            case MotorFeel.Pulse.Kick:
                Haptics.Buzz(hand, 0.08f, 60f, _kick);
                break;
            case MotorFeel.Pulse.Purr:
                // A little longer than the time to the next one, so they run into each other.
                Haptics.Buzz(hand, MotorFeel.Every * 1.2f, Mathf.Lerp(_slowest, _fastest, spin), _purr * spin * Feel.Share);
                break;
            case MotorFeel.Pulse.BatteryLow:
                Haptics.Buzz(hand, 0.04f, 160f, _tick);
                Haptics.Buzz(hand, 0.04f, 160f, _tick, 0.15f);
                break;
        }
    }

    public static void Reset() => Feel.Reset();
}

/// <summary>When the hand feels what. Pure code with no Unity calls, so it can be tested on its own.</summary>
internal sealed class MotorFeel
{
    public enum Pulse { None, Kick, Purr, BatteryLow }

    public const float Every = 0.12f;       // Seconds from one pulse of the purr to the next.
    internal const float Full = 3f;         // The propeller needs two seconds to full speed.
    internal const float Gone = 5.5f;
    internal const float Rest = 1f;         // Letting go of the stick for less than this doesn't start it over.
    internal const float WarnEvery = 10f;

    private bool _ran;
    private float _startedAt, _stoppedAt = float.NegativeInfinity, _next, _nextWarning = float.NegativeInfinity;

    /// <summary>How much of the purr is left, from 1 down to 0.</summary>
    public float Share { get; private set; }

    /// <summary>Called every frame.</summary>
    public Pulse Step(float now, bool runs, bool batteryLow)
    {
        bool starts = runs && !_ran, stops = _ran && !runs;
        _ran = runs;
        if (stops)
        {
            _stoppedAt = now;
        }
        if (!runs)
        {
            return Pulse.None;
        }
        if (starts && now - _stoppedAt > Rest)
        {
            _startedAt = now;
            _next = now + Every;
            Share = 1f;
            return Pulse.Kick;
        }
        if (batteryLow && now >= _nextWarning)
        {
            _nextWarning = now + WarnEvery;
            _next = now + 0.3f; // Leaves the two ticks alone.
            return Pulse.BatteryLow;
        }
        Share = Left(now - _startedAt);
        if (Share <= 0f || now < _next)
        {
            return Pulse.None;
        }
        _next = now + Every;
        return Pulse.Purr;
    }

    internal static float Left(float age) => age <= Full ? 1f : age >= Gone ? 0f : (Gone - age) / (Gone - Full);

    public void Reset()
    {
        _ran = false;
        _stoppedAt = _nextWarning = float.NegativeInfinity;
    }
}
