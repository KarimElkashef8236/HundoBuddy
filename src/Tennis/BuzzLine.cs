using System;

namespace HundoBuddy.Tennis;

/// <summary>One short vibration, still to come.</summary>
internal struct Buzz
{
    public double At;           // On the clock of the hub, not of the pictures.
    public bool IsInFreeHand;
    public float Seconds, Strength;
    public float Hertz;
    public AfterBuzz After;
}

/// <summary>What is still felt when the blow is over. Drag: the rubber pulls at the ball. Shake: the edge rattles.</summary>
internal enum AfterBuzz : byte { None, Drag, Shake }

/// <summary>
/// What strokes feel like, and when. How strong it is says how hard the ball was, in the middle of the bat as in 0.7.0. How
/// long it is says where on the blade it was: weaker pulses get lost on their way to a headset with a streamed picture, but
/// short and long can be told apart. Near the edge a second, rougher one follows. A brushed ball is followed by a soft tail.
///
/// A vibration reaches the hand sooner than a streamed picture reaches the eyes, so it waits a little for the bat that is
/// seen to touch the ball.
/// </summary>
internal sealed class BuzzLine
{
    internal const float Usual = 160f, Rough = 80f; // Hertz.
    private const double TooLate = 0.1; // Seconds. Better none than one that belongs to nothing any more.

    // Not constants, so they can be tried out while the game runs.
    private static double _shortest = 0.012, _perSpeed = 0.0006, _longest = 0.025;
    private static double _softest = 0.25, _harder = 0.05;
    private static double _byRing = 0.25, _longerByRing = 0.020; // What the shaking adds, from the middle to one unit of Ring.
    private static double _brushFrom = 0.5;                      // From here on the ball slides faster than it hits.
    private static double _edgeFrom = 0.85;                      // Ring. From here on it rattles.
    private static float _least = 0.2f;                          // Strength. Less isn't felt over a stream.
    private static float _tailSeconds = 0.020f, _tailStrength = 0.2f, _shakeSeconds = 0.014f, _shakeStrength = 0.7f; // The last: times the blow.
    private static float _rimSeconds = 0.030f, _rimStrength = 0.5f, _ballSeconds = 0.010f, _ballStrength = 0.2f;
    private static double _knockSeconds = 0.010, _knockSoftest = 0.2, _knockHarder = 0.06, _knockMost = 0.5; // The blade on the table.

    private readonly Buzz[] _waiting = new Buzz[4]; // Nobody strikes more often than that in a tenth of a second.
    private int _count;

    public void Clear() => _count = 0;

    /// <summary>What this feels like, or false when it isn't felt: table, net and the friend's strokes.</summary>
    /// <param name="rubber">On the side that struck. One that hardly grips doesn't drag at the ball either.</param>
    /// <param name="lead">How far the pictures are ahead of the clock.</param>
    internal static bool TryFeel(in News news, BatKind rubber, double lead, out Buzz buzz)
    {
        buzz = new Buzz { At = news.At - lead + TennisNumbers.BuzzDelay, Hertz = Usual };
        if (news.Kind == NewsKind.MyStroke)
        {
            double speed = Math.Max(0, news.Strength);
            double ring = news.Ring > 0 ? Math.Min(1, news.Ring) : TennisNotes.Middle; // 0: nobody knows.
            double beside = ring - TennisNotes.Middle, middle = Math.Min(_longest, _shortest + _perSpeed * speed);
            buzz.Seconds = news.IsRim ? _rimSeconds : (float)Math.Max(_shortest, middle + _longerByRing * beside);
            buzz.Strength = news.IsRim ? _rimStrength : Felt(Math.Min(1, _softest + _harder * speed) * (1 + _byRing * beside));
            bool isBrushed = news.Brush >= _brushFrom && !TennisNotes.IsSmooth(rubber);
            buzz.After = news.IsRim || ring >= _edgeFrom ? AfterBuzz.Shake : isBrushed ? AfterBuzz.Drag : AfterBuzz.None;
            return true;
        }
        if (news.Kind == NewsKind.BladeOnTable)
        {
            buzz.Seconds = (float)_knockSeconds;
            buzz.Strength = Felt(Math.Min(_knockMost, _knockSoftest + _knockHarder * news.Strength));
            return true;
        }
        buzz.IsInFreeHand = true;
        buzz.Seconds = _ballSeconds;
        buzz.Strength = _ballStrength;
        return news.Kind == NewsKind.BallTaken || news.Kind == NewsKind.BallThrown;
    }

    private static float Felt(double strength) => Math.Max(_least, (float)Math.Min(1.0, strength));

    // In the first frame after the blow. A controller does one thing at a time: what comes sooner would cut the blow off.
    private static Buzz Follows(in Buzz blow, double now, double frame)
    {
        bool isDrag = blow.After == AfterBuzz.Drag;
        return new Buzz
        {
            At = now + blow.Seconds + frame / 2, IsInFreeHand = blow.IsInFreeHand, Hertz = isDrag ? Usual : Rough,
            Seconds = isDrag ? _tailSeconds : _shakeSeconds, Strength = isDrag ? _tailStrength : Felt(_shakeStrength * blow.Strength),
        };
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
                if (buzz.After != AfterBuzz.None)
                {
                    Add(Follows(in buzz, now, frame));
                }
                return true;
            }
        }
        buzz = default;
        return false;
    }
}
