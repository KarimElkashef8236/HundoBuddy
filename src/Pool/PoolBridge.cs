using System;
using System.Collections.Generic;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// The hand under a cue. The cue decides where the hand is, and the table how it stands there: flat on the cloth, flat on
/// the frame, with the fingers on the cloth and the wrist over the frame, or on the ends of its fingers when the cue is high
/// or steep. In every one of them the cue lies in the groove between the first finger and the thumb.
///
/// Plain sums, in the axes of PoolRoot as Unity has them. Made for the right hand, the left one is its mirror image.
/// </summary>
internal sealed class PoolBridge
{
    // Metres that the ground is under the cue in each of the poses, as they were made (art/kit/grips.py).
    internal const float RailHigh = 0.025f, ClothHigh = 0.045f, EdgeHigh = 0.056f, TopHigh = 0.095f;

    // How far from the cue's middle the hand is looked at, and how far the cue may roll to a side in its groove.
    private const float Near = 0.024f, Aside = 0.002f, Widest = 0.018f;

    // The cue as it is when a stroke is halfway back: then the fingers don't move with every stroke.
    private const float Usual = 0.0068f;

    private static float _steepest = 1.6f, _flattest = -0.05f;      // Of the cue in the groove, as a tangent. The rest is done by the whole hand.
    private static float _furthest = 0.085f;                         // Metres that the hand goes back along a steep cue.
    private static float _tallest = 0.100f;                          // Metres over the ground that it can still stand on its fingers.
    private static float _beforeBall = 0.063f;                       // From there to the middle of the ball: the fingers don't touch it.
    private static float _beforeTip = 0.03f, _returns = 0.02f;       // From there to the tip, and how fast it comes back after the tip has pushed it.
    private static float _standsFrom = 0.028f, _standsAt = 0.038f;   // Over the frame: from there on it stands before a cushion, not on it.
    private static float _slides = 0.4f;                             // Metres a second that it goes along the cue.
    private static float _changes = 6f;                              // Of the way from the cloth onto the frame, each second.
    private static float _freeFrom = 0.05f, _freeAt = 0.11f;         // Over the ground: from there on a hand that doesn't stand is in the air.

    /// <summary>Which corners of the glove can touch a cue. That only depends on the glove, so all hands share it.</summary>
    private sealed class Touching
    {
        private static readonly GlovePose[] Looked = { GlovePose.Bridge, GlovePose.Rail, GlovePose.Edge, GlovePose.High };
        private static Touching _last;

        public readonly int[] Corners;                               // Near the cue in one of the poses.
        public readonly int[] First, Second, Third;                  // Three of those for each place that is looked at: a corner, the middle of an edge, or of a triangle.
        private readonly GloveSkins _skins;

        /// <summary>There is only one kind of glove, so it is worked out once.</summary>
        public static Touching Of(GloveSkins skins)
        {
            Touching last = _last;
            return ReferenceEquals(last?._skins, skins) ? last : _last = new Touching(skins);
        }

        private Touching(GloveSkins skins)
        {
            _skins = skins;
            var number = new Dictionary<int, int>();
            var corners = new List<int>();
            List<int> first = new(), second = new(), third = new();
            for (int i = 0; i < skins.Triangles.Length; i += 3)
            {
                int a = skins.Triangles[i], b = skins.Triangles[i + 1], c = skins.Triangles[i + 2];
                if (IsNear(a) || IsNear(b) || IsNear(c))
                {
                    int one = Number(a), two = Number(b), three = Number(c);
                    Look(one, two, three);
                    Look(one, one, two);
                    Look(two, two, three);
                    Look(three, three, one);
                }
            }
            for (int i = 0; i < corners.Count; i++)
            {
                Look(i, i, i);
            }
            Corners = corners.ToArray();
            First = first.ToArray();
            Second = second.ToArray();
            Third = third.ToArray();

            bool IsNear(int corner)
            {
                foreach (GlovePose pose in Looked)
                {
                    Vector3 at = skins.Places[(int)pose][corner];
                    if (Math.Abs(at.x) < Near && at.y > -2.2f * Near && at.y < Near)
                    {
                        return true;
                    }
                }
                return false;
            }

            int Number(int corner)
            {
                if (!number.TryGetValue(corner, out int at))
                {
                    number.Add(corner, at = corners.Count);
                    corners.Add(corner);
                }
                return at;
            }

            void Look(int one, int two, int three)
            {
                first.Add(one);
                second.Add(two);
                third.Add(three);
            }
        }
    }

    private readonly GloveSkins _skins;
    private readonly int[] _corners, _first, _second, _third;        // See Touching. Never changed.
    private readonly Vector3[] _near;
    private readonly float[] _x, _y, _grows;
    private readonly GloveMix _have = new();
    private Vector3 _level = Vector3.right;
    private float _back, _room; // Along the cue: how far behind the place where the cue is held up, and how far before it the hand may be.
    private Ground _under;
    private bool _isNew = true, _isLaid;
    private Lie _lie;
    private float _aside, _lies; // How the cue lies in this hand, see Settle.
    private int _count;          // Of the places that are near enough to touch it.

    public readonly GloveMix Mix = new();

    /// <summary>The zero of the poses, and how they are turned.</summary>
    public Vector3 At { get; private set; }
    public Quaternion Way { get; private set; } = Quaternion.identity;

    public PoolBridge(GloveSkins skins)
    {
        _skins = skins;
        Touching touching = Touching.Of(skins);
        _corners = touching.Corners;
        _first = touching.First;
        _second = touching.Second;
        _third = touching.Third;
        _near = new Vector3[_corners.Length];
        _x = new float[_first.Length];
        _y = new float[_first.Length];
        _grows = new float[_first.Length];
    }

    /// <summary>In every picture.</summary>
    /// <param name="held">Which cue it is.</param>
    /// <param name="bridge">Where the cue goes over the hand, on the middle of the cue.</param>
    /// <param name="way">Along the cue towards its tip, with a length of one.</param>
    /// <param name="toTip">Metres from there to the tip.</param>
    /// <param name="stands">It is a planted bridge. Or else the hand only holds the cue up, somewhere.</param>
    /// <param name="seconds">Since the last picture.</param>
    public void Step(TablePlan table, CueKind held, V3 bridge, V3 way, float toTip, bool isLeft, bool stands, float seconds)
    {
        Vector3 cue = PoolAxes.ToUnity(way), place = PoolAxes.ToUnity(bridge), level = new(cue.x, 0f, cue.z);
        float flat = level.magnitude, side = isLeft ? -1f : 1f;
        if (flat > 0.1f)
        {
            _level = level * (1f / flat);
        }
        level = _level;
        Vector3 right = new(level.z, 0f, -level.x);
        float slope = Mathf.Clamp(-cue.y / Math.Max(flat, 0.1f), -5f, 5f), sine = slope / (float)Math.Sqrt(1f + slope * slope);

        // Under a steep cue there must be room for the fingers in front of the hand. So it goes back along the cue until it is
        // high enough, or forward until it can stand. That may be at quite another place, on the other side of the cushion: then
        // it slides there.
        float ahead = stands ? Ahead(table, place, cue, level, right * side, slope, flat) : 0f;
        float wished = ahead > 0f ? -ahead : Back(table, place, cue, level, right * side, stands, slope, sine);
        seconds = _isNew ? 1f : Mathf.Clamp(seconds, 0f, 0.1f);
        // A cue that is drawn back never leaves the hand: its tip takes it along.
        _room = Math.Max(0f, Math.Min(toTip - _beforeTip, _isNew ? 1f : _room + _returns * seconds));
        _back = Math.Max(-_room, _isNew ? wished : Mathf.MoveTowards(_back, wished, _slides * seconds));
        place -= cue * _back;
        float radius = PoolLookSums.CueHalf(table, held, toTip + _back);
        // Over the edge of the frame a hand that stands is quite another one only a centimetre further. One that is carried
        // there takes a moment for that.
        _under = Under(table, place, level, right * side, stands).After(_isNew ? null : _under, _changes * seconds, place.y, (float)table.RailTop);
        _isNew = false;
        Ground under = _under;
        float high = Math.Max(under.High, 0f), air = under.Air, cuff = under.Cuff, onFrame = under.OnFrame;
        float lying = Mathf.Clamp(slope, _flattest, _steepest) * (1f - air), tilt = Rise(slope) - Rise(lying);

        // The hand's own axes: turned with the cue as far as it can't lie in the groove otherwise, and rolled about it onto a frame beside it.
        float cos = (float)Math.Cos(tilt), sin = (float)Math.Sin(tilt);
        Vector3 fingers = level * cos - Vector3.up * sin, up = Vector3.up * cos + level * sin;
        float lift = Math.Max(0f, under.Little - onFrame) * (float)table.RailTop / 0.08f + onFrame * Math.Max(0f, RailHigh - high) / 0.05f;
        float roll = (1f - air) * Math.Min(lift, 0.55f) * side;
        if (Math.Abs(roll) > 1e-3f)
        {
            float rest = (float)Math.Sqrt(1f - roll * roll);
            Vector3 axis = cue.sqrMagnitude > 0.5f ? cue : fingers;
            fingers = Rolled(fingers, axis, roll, rest);
            up = Rolled(up, axis, roll, rest);
        }
        Way = BatGrip.Facing(up, fingers);

        // The cue is thicker or thinner than the one for which the poses were made, and steeper. It lies where it finds a hold.
        Lay(new Lie(high, cuff, onFrame, air, lying, radius));
        float length = (float)Math.Sqrt(1f + lying * lying);
        At = place - Way * new Vector3(_aside * side, _lies / length, _lies * lying / length);
    }

    // What a hand depends on, in steps that nobody sees: a quarter of a millimetre, a fortieth of the whole. While the hand
    // stands and the cue goes to and fro in it, hardly anything has to be reckoned anew.
    private readonly struct Lie : IEquatable<Lie>
    {
        public readonly float High, Cuff, OnFrame, Air, Slope, Radius;

        public Lie(float high, float cuff, float onFrame, float air, float slope, float radius)
        {
            High = Round(high, 4000f);
            Cuff = Round(cuff, 40f);
            OnFrame = Round(onFrame, 40f);
            Air = Round(air, 40f);
            Slope = Round(slope, 200f);
            Radius = Round(radius, 10000f);
        }

        private static float Round(float value, float steps) => (float)Math.Round(value * steps) / steps;

        public bool Equals(Lie other) => High == other.High && Cuff == other.Cuff && OnFrame == other.OnFrame && Air == other.Air
            && Slope == other.Slope && Radius == other.Radius;
    }

    private void Lay(in Lie lie)
    {
        if (_isLaid && lie.Equals(_lie))
        {
            return;
        }
        _lie = lie;
        _isLaid = true;
        float lies = 0f;
        for (int turn = 0; turn < 3; turn++)
        {
            Shares(lie.High - Mathf.Clamp(lies, -0.006f, 0.004f) * (1f - lie.Air), lie.Cuff, lie.OnFrame, lie.Air);
            Settle(lie.Slope, Usual, out _, out lies);
        }
        Settle(lie.Slope, lie.Radius, out _aside, out _lies);
    }

    /// <summary>The next one is another bridge: it doesn't slide there from where the last one was.</summary>
    public void Forget() => _isNew = true;

    // Metres that the hand has to go forward along the cue, because where the cue goes over it nobody could reach that high.
    // With a cue that is steeper still it stops before the ball, a little over the cloth.
    private static float Ahead(TablePlan table, Vector3 place, Vector3 cue, Vector3 level, Vector3 aside, float slope, float flat)
    {
        float over = Under(table, place, level, aside, true).High - _tallest;
        if (slope < 0.05f || over <= 0f)
        {
            return 0f;
        }
        const float step = 0.005f;
        float room = ((place.y - (float)table.Radius) / slope - _beforeBall) / Math.Max(flat, 0.1f);
        for (float ahead = step; ahead < room; ahead += step)
        {
            float last = over;
            over = Under(table, place + cue * ahead, level, aside, true).High - _tallest;
            if (over <= 0f)
            {
                return ahead + step * over / Math.Max(last - over, 1e-6f);
            }
        }
        return Math.Max(0f, room);
    }

    // Metres that the hand has to go back along the cue: to the first place where it is high enough, or else to the best one.
    private static float Back(TablePlan table, Vector3 place, Vector3 cue, Vector3 level, Vector3 aside, bool stands, float slope, float sine)
    {
        if (slope < 0.05f)
        {
            return 0f;
        }
        const float step = 0.005f;
        float best = 0f, least = float.MaxValue, last = 0f;
        for (float back = 0f; back <= _furthest + 1e-4f; back += step)
        {
            Ground under = Under(table, place - cue * back, level, aside, stands);
            float onCloth = Mathf.Lerp(ClothHigh + 0.045f * Math.Max(0f, slope - 0.35f), 0.054f + 0.085f * Math.Max(0f, slope - 0.5f), under.Cuff);
            float needed = Math.Min(TopHigh, Mathf.Lerp(onCloth, RailHigh + 0.045f * Math.Max(0f, slope - 0.2f), under.OnFrame));
            float lacks = (needed - under.High) * (1f - under.Air);
            if (lacks <= 0f)
            {
                return back == 0f ? 0f : back - step * lacks / Math.Min(lacks - last, -1e-6f);
            }
            // A little that is missing isn't worth a long way.
            if (lacks + 0.1f * back < least)
            {
                least = lacks + 0.1f * back;
                best = back;
            }
            last = lacks;
        }
        return best;
    }

    private struct Ground
    {
        // How much of the frame is under the fingers, under the little one alone, and under the cuff. 1 is all.
        public float OnFrame, Little, Cuff;
        // Metres from there to the cue, and whether the hand is only somewhere in the air: 1 is yes.
        public float High, Air;

        /// <summary>No further than this from the one of the last picture.</summary>
        /// <param name="last">Null: there was none.</param>
        public readonly Ground After(Ground? last, float most, float high, float top)
        {
            if (last is not Ground before)
            {
                return this;
            }
            float onFrame = Mathf.MoveTowards(before.OnFrame, OnFrame, most);
            return new Ground
            {
                OnFrame = onFrame, Little = Mathf.MoveTowards(before.Little, Little, most), Cuff = Mathf.MoveTowards(before.Cuff, Cuff, most),
                High = high - onFrame * top, Air = Mathf.MoveTowards(before.Air, Air, most),
            };
        }
    }

    private static Ground Under(TablePlan table, Vector3 place, Vector3 level, Vector3 aside, bool stands)
    {
        float top = (float)table.RailTop;
        float fingers = 1f - Smooth(Inside(table, place + level * 0.075f + aside * 0.015f), 0f, 0.03f);
        var under = new Ground
        {
            Little = 1f - Smooth(Inside(table, place + level * 0.05f + aside * 0.075f), 0f, 0.03f),
            Cuff = 1f - Smooth(Inside(table, place - level * 0.095f + aside * 0.045f), 0.03f, 0.08f),
        };
        float palm = 1f - Smooth(Inside(table, place), -0.01f, 0.02f);
        // Under a cue that is held higher the hand stands on the ends of its fingers. When they reach the cloth, it stands there.
        palm *= 1f - Smooth(place.y - top, _standsFrom, _standsAt) * Smooth(Inside(table, place + level * 0.04f + aside * 0.015f), 0.005f, 0.02f);
        under.OnFrame = Math.Max(palm, Math.Max(fingers, under.Little * Smooth(place.y - top, 0.008f, 0.020f)));
        under.High = place.y - under.OnFrame * top;
        float outside = Math.Max(Math.Abs(place.x) - 0.5f * (float)table.OuterLength, Math.Abs(place.z) - 0.5f * (float)table.OuterWidth);
        under.Air = stands ? 0f : Math.Max(Smooth(under.High, _freeFrom, _freeAt), Math.Max(Smooth(outside, 0f, 0.08f), Smooth(-under.High, 0f, 0.05f)));
        return under;
    }

    private void Shares(float high, float cuff, float onFrame, float air)
    {
        cuff *= 1f - onFrame;
        Mix.Clear();
        Chain((1f - onFrame - cuff) * (1f - air), GlovePose.Bridge, ClothHigh);
        Chain(cuff * (1f - air), GlovePose.Edge, EdgeHigh);
        Chain(onFrame * (1f - air), GlovePose.Rail, RailHigh);
        Mix.Add(GlovePose.Bridge, air);

        // Below its own height a pose becomes the flat one, above it the high one.
        void Chain(float share, GlovePose pose, float own)
        {
            if (share <= 0f)
            {
                return;
            }
            bool isHigher = high >= own;
            // The flattest hand can be a little flatter still.
            bool isFlattest = pose == GlovePose.Rail;
            float other = isHigher || isFlattest ? Mathf.Clamp((high - own) / (TopHigh - own), -0.12f, 1.1f) : Math.Min(1f, (own - high) / (own - RailHigh));
            Mix.Add(pose, share * (1f - other)).Add(isHigher || isFlattest ? GlovePose.High : GlovePose.Rail, share * other);
        }
    }

    /// <summary>
    /// Where a cue comes to lie in the hand as it is mixed now: it sinks until it touches both sides of the groove, or the
    /// fingers in front of it.
    /// </summary>
    /// <param name="slope">Of the cue in the axes of the hand.</param>
    /// <param name="aside">Metres of its middle beside the zero of the hand, and over it, square to the cue.</param>
    internal void Settle(float slope, float radius, out float aside, out float over)
    {
        Gather(slope);
        aside = 0f;
        over = float.MaxValue;
        for (int i = -2; i <= 2; i++)
        {
            Try(0.5f * i * Aside, radius, ref aside, ref over);
        }
        for (float step = 0.25f * Aside; step > 0.1f * Aside; step *= 0.5f)
        {
            float from = aside;
            Try(from - step, radius, ref aside, ref over);
            Try(from + step, radius, ref aside, ref over);
        }
    }

    private void Try(float at, float radius, ref float aside, ref float over)
    {
        if (Math.Abs(at) > Aside)
        {
            return;
        }
        float high = -Near;
        for (int i = 0; i < _count; i++)
        {
            float off = _x[i] - at, thick = radius + _grows[i];
            if (off < thick && off > -thick)
            {
                high = Math.Max(high, _y[i] + (float)Math.Sqrt(thick * thick - off * off));
            }
        }
        if (high < over)
        {
            over = high;
            aside = at;
        }
    }

    // The places near the cue: beside it, over it, and how much thicker the cue is there than at the zero.
    private void Gather(float slope)
    {
        if (!_have.IsLike(Mix))
        {
            _have.Take(Mix);
            for (int i = 0; i < _corners.Length; i++)
            {
                _near[i] = _skins.Place(Mix, _corners[i]);
            }
        }
        float length = (float)Math.Sqrt(1f + slope * slope);
        _count = 0;
        for (int i = 0; i < _first.Length; i++)
        {
            Vector3 at = (_near[_first[i]] + _near[_second[i]] + _near[_third[i]]) * (1f / 3f);
            if (_first[i] == _second[i] && _second[i] != _third[i])
            {
                at = (_near[_first[i]] + _near[_third[i]]) * 0.5f;
            }
            float over = (at.y + at.z * slope) / length;
            if (over < -1.5f * Near || Math.Abs(at.x) > Widest)
            {
                continue;
            }
            _x[_count] = at.x;
            _y[_count] = Math.Min(over, Near);
            _grows[_count++] = PoolLookSums.CueGrows * Math.Max(0f, (at.y * slope - at.z) / length);
        }
    }

    /// <summary>How far inside of the cushions a place is. Less than 0 over the frame.</summary>
    private static float Inside(TablePlan table, Vector3 at) => Math.Min(0.5f * (float)table.Length - Math.Abs(at.x), 0.5f * (float)table.Width - Math.Abs(at.z));

    private static float Rise(float slope) => (float)Math.Atan(slope);

    private static Vector3 Rolled(Vector3 way, Vector3 axis, float sin, float cos) =>
        way * cos + Vector3.Cross(axis, way) * sin + axis * (Vector3.Dot(axis, way) * (1f - cos));

    /// <summary>0 at one end, 1 at the other one, slowly at both.</summary>
    private static float Smooth(float at, float from, float to)
    {
        float share = Mathf.Clamp01((at - from) / (to - from));
        return share * share * (3f - 2f * share);
    }

    // ---------- The fist ----------

    // Half as thick as the cues for which both fists were made.
    private const float ThickCue = 0.0136f, ThinCue = 0.0075f;

    /// <summary>The fist closes as far as the cue lets it: near the tip that is more.</summary>
    public static void Fist(GloveMix mix, float radius)
    {
        float thin = Mathf.Clamp((ThickCue - radius) / (ThickCue - ThinCue), -0.35f, 1.15f);
        thin = (float)Math.Round(thin * 40f) / 40f; // Steps of a seventh of a millimetre.
        mix.Clear().Add(GlovePose.Fist, 1f - thin).Add(GlovePose.Thin, thin);
    }
}
