using System;

namespace HundoBuddy.Tennis;

internal sealed partial class Serve
{
    /// <summary>How fast the hand was in the last moments, and how high.</summary>
    private sealed class HandMemory
    {
        private const int Room = 64; // 0.15 s at more than 400 pictures a second.
        private readonly double[] _times = new double[Room];
        private readonly V3[] _speeds = new V3[Room];
        private readonly double[] _heights = new double[Room];
        private int _count, _next;

        public void Clear() => _count = 0;

        public void Add(double shown, V3 speed, double height)
        {
            _times[_next] = shown;
            _speeds[_next] = speed;
            _heights[_next] = height;
            _next = (_next + 1) % Room;
            _count = Math.Min(_count + 1, Room);
        }

        /// <summary>The speed with the most upwards in it. Only after an Add in the same frame.</summary>
        public V3 Fastest(double shown, double within)
        {
            V3 best = _speeds[(_next + Room - 1) % Room];
            for (int i = 2; i <= _count; i++)
            {
                int at = (_next + Room - i) % Room;
                if (shown - _times[at] > within)
                {
                    break;
                }
                best = _speeds[at].z > best.z ? _speeds[at] : best;
            }
            return best;
        }

        /// <summary>
        /// Whether an open hand has tossed the ball: it went up fast and slows down now. A speed comes from three pictures
        /// only, so half a millimetre of error makes a single one much too low, the more so the higher the picture rate.
        /// In the middle of a lift that looked like a hand that slows down, and the ball left too early and too low. So
        /// the fastest moment has to be over for a while, and the hand has to have gone up some way.
        /// </summary>
        /// <param name="fastest">The hand's speed at that moment.</param>
        public bool HasTossed(out V3 fastest)
        {
            int newest = (_next + Room - 1) % Room;
            double now = _times[newest], since = now, lowest = _heights[newest];
            fastest = _speeds[newest];
            for (int i = 2; i <= _count; i++)
            {
                int at = (_next + Room - i) % Room;
                if (now - _times[at] > TennisNumbers.TossWithin)
                {
                    break;
                }
                lowest = Math.Min(lowest, _heights[at]);
                if (_speeds[at].z > fastest.z)
                {
                    fastest = _speeds[at];
                    since = _times[at];
                }
            }
            return fastest.z >= TennisNumbers.TossSpeed && _speeds[newest].z <= TennisNumbers.TossSlowed * fastest.z
                && now - since >= TennisNumbers.TossOver && _heights[newest] - lowest >= TennisNumbers.TossWay;
        }
    }
}
