using System;

namespace HundoBuddy.Tennis;

/// <summary>One short vibration, still to come.</summary>
internal struct Buzz
{
    public double At;           // On the clock of the hub, not of the pictures.
    public bool IsInFreeHand;
    public float Seconds, Strength;
}

/// <summary>
/// What strokes feel like, and when. A vibration reaches the hand sooner than a streamed picture reaches the eyes, so it
/// waits a little for the bat that is seen to touch the ball.
/// </summary>
internal sealed class BuzzLine
{
    internal const float Hertz = 160f;
    private const double TooLate = 0.1; // Seconds. Better none than one that belongs to nothing any more.

    // Not constants, so they can be tried out while the game runs.
    private static double _shortest = 0.012, _perSpeed = 0.0006, _longest = 0.025;
    private static double _softest = 0.25, _harder = 0.05;
    private static float _rimSeconds = 0.030f, _rimStrength = 0.5f, _ballSeconds = 0.010f, _ballStrength = 0.2f;

    private readonly Buzz[] _waiting = new Buzz[4]; // Nobody strikes more often than that in a tenth of a second.
    private int _count;

    public void Clear() => _count = 0;

    /// <summary>What this feels like, or false when it isn't felt: table, net and the friend's strokes.</summary>
    /// <param name="lead">How far the pictures are ahead of the clock.</param>
    internal static bool TryFeel(in News news, double lead, out Buzz buzz)
    {
        buzz = new Buzz { At = news.At - lead + TennisNumbers.BuzzDelay };
        if (news.Kind == NewsKind.MyStroke)
        {
            double speed = Math.Max(0, news.Strength);
            buzz.Seconds = news.IsRim ? _rimSeconds : (float)Math.Min(_longest, _shortest + _perSpeed * speed);
            buzz.Strength = news.IsRim ? _rimStrength : (float)Math.Min(1, _softest + _harder * speed);
            return true;
        }
        buzz.IsInFreeHand = true;
        buzz.Seconds = _ballSeconds;
        buzz.Strength = _ballStrength;
        return news.Kind == NewsKind.BallTaken || news.Kind == NewsKind.BallThrown;
    }

    /// <summary>
    /// Which controller. With only one the bat's hand holds the ball as well, and the short touches of taking and throwing
    /// it went to a controller that lay on the desk.
    /// </summary>
    internal static bool IsLeft(in Buzz buzz, bool isBatLeft, bool hasFreeHand) => isBatLeft != (buzz.IsInFreeHand && hasFreeHand);

    public void Add(in Buzz buzz)
    {
        if (_count < _waiting.Length)
        {
            _waiting[_count++] = buzz;
        }
    }

    /// <summary>The next one whose time has come, or comes nearer to this frame than to the next one.</summary>
    public bool TryNext(double now, double frame, out Buzz buzz)
    {
        for (int i = _count - 1; i >= 0; i--)
        {
            if (_waiting[i].At > now + frame / 2)
            {
                continue;
            }
            buzz = _waiting[i];
            _waiting[i] = _waiting[--_count];
            if (now - buzz.At < TooLate)
            {
                return true;
            }
        }
        buzz = default;
        return false;
    }
}
