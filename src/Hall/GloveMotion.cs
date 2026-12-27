using System;
using HundoBuddy.Art;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>Between which poses a hand is, and how much it has of each. All shares together are 1. A little less than none is allowed.</summary>
internal sealed class GloveMix
{
    internal static readonly int Poses = Enum.GetValues(typeof(GlovePose)).Length;

    private readonly float[] _shares = new float[Poses];

    public float this[GlovePose pose] => _shares[(int)pose];

    public GloveMix Only(GlovePose pose)
    {
        Array.Clear(_shares, 0, _shares.Length);
        _shares[(int)pose] = 1f;
        return this;
    }

    public GloveMix Clear()
    {
        Array.Clear(_shares, 0, _shares.Length);
        return this;
    }

    public GloveMix Add(GlovePose pose, float share)
    {
        _shares[(int)pose] += share;
        return this;
    }

    public void Take(GloveMix other) => Array.Copy(other._shares, _shares, _shares.Length);

    public bool IsLike(GloveMix other)
    {
        for (int i = 0; i < _shares.Length; i++)
        {
            if (Math.Abs(_shares[i] - other._shares[i]) > 1e-4f)
            {
                return false;
            }
        }
        return true;
    }
}

/// <summary>
/// The skins of all poses of the glove. They have the same corners in the same order, so a hand can be anywhere between
/// them. For the right hand. Plain numbers.
/// </summary>
internal sealed class GloveSkins
{
    public readonly Vector3[][] Places = new Vector3[GloveMix.Poses][], Normals = new Vector3[GloveMix.Poses][];
    public readonly Vector4[][] Tangents = new Vector4[GloveMix.Poses][];
    public readonly Vector2[] Uvs;
    public readonly int[] Triangles;

    // The joint of the wrist in the axes of each pose, and how it is turned: y out of the palm, z along the fingers.
    private readonly Vector3[] _cuffs = new Vector3[GloveMix.Poses];
    private readonly Quaternion[] _cuffWays = new Quaternion[GloveMix.Poses];

    /// <summary>Throws when the poses of this model don't fit together.</summary>
    public GloveSkins(ModelFile file)
    {
        for (int i = 0; i < GloveMix.Poses; i++)
        {
            string name = ((GlovePose)i).ToString();
            ModelFile.Node skin = Array.Find(file.Nodes, node => node.Name == name), cuff = Array.Find(file.Nodes, node => node.Name == name + HallGlove.CuffPart);
            if (skin == null || cuff == null || skin.Shape < 0)
            {
                throw new InvalidOperationException($"There is no hand {name}.");
            }
            ModelFile.Shape shape = file.Shapes[skin.Shape];
            Uvs ??= shape.Uvs;
            Triangles ??= shape.Parts[0];
            if (!ReferenceEquals(shape.Uvs, Uvs) || !ReferenceEquals(shape.Parts[0], Triangles))
            {
                throw new InvalidOperationException($"The hand {name} is made of other triangles.");
            }
            Places[i] = shape.Places;
            Normals[i] = shape.Normals;
            Tangents[i] = shape.Tangents;
            _cuffs[i] = cuff.Place;
            _cuffWays[i] = cuff.Turn;
        }
    }

    public int Count => Uvs.Length;

    /// <summary>Where the joint of the wrist is, in the axes of the poses.</summary>
    public void Cuff(GloveMix mix, out Vector3 place, out Quaternion way)
    {
        place = Vector3.zero;
        float x = 0f, y = 0f, z = 0f, w = 0f;
        for (int i = 0; i < GloveMix.Poses; i++)
        {
            float share = mix[(GlovePose)i];
            if (share == 0f)
            {
                continue;
            }
            place += _cuffs[i] * share;
            Quaternion one = _cuffWays[i];
            share *= x * one.x + y * one.y + z * one.z + w * one.w < 0f ? -1f : 1f;
            x += one.x * share;
            y += one.y * share;
            z += one.z * share;
            w += one.w * share;
        }
        way = GloveMotion.Unit(x, y, z, w);
    }

    /// <summary>One corner of the hand, in the axes of the poses.</summary>
    public Vector3 Place(GloveMix mix, int corner)
    {
        Vector3 place = Vector3.zero;
        for (int i = 0; i < GloveMix.Poses; i++)
        {
            float share = mix[(GlovePose)i];
            if (share != 0f)
            {
                place += Places[i][corner] * share;
            }
        }
        return place;
    }

    /// <summary>All of a hand, in the axes of its wrist: then nothing jumps when it goes from one thing to another.</summary>
    public void Lay(GloveMix mix, Vector3[] places, Vector3[] normals, Vector4[] tangents)
    {
        Array.Clear(places, 0, places.Length);
        Array.Clear(normals, 0, normals.Length);
        Array.Clear(tangents, 0, tangents.Length);
        for (int i = 0; i < GloveMix.Poses; i++)
        {
            float share = mix[(GlovePose)i];
            if (share == 0f)
            {
                continue;
            }
            Vector3[] from = Places[i], ways = Normals[i];
            Vector4[] along = Tangents[i];
            for (int k = 0; k < places.Length; k++)
            {
                places[k] += from[k] * share;
                normals[k] += ways[k] * share;
                Vector4 one = along[k], sum = tangents[k];
                tangents[k] = new Vector4(sum.x + one.x * share, sum.y + one.y * share, sum.z + one.z * share, one.w);
            }
        }
        Cuff(mix, out Vector3 wrist, out Quaternion way);
        way = BatGrip.Back(way);
        for (int k = 0; k < places.Length; k++)
        {
            places[k] = way * (places[k] - wrist);
            normals[k] = GloveMotion.Unit(way * normals[k]);
            Vector4 one = tangents[k];
            Vector3 turned = GloveMotion.Unit(way * new Vector3(one.x, one.y, one.z));
            tangents[k] = new Vector4(turned.x, turned.y, turned.z, one.w);
        }
    }
}

/// <summary>
/// One hand that goes from pose to pose. When it begins to do something else it doesn't jump there: fingers and wrist glide
/// from where they are seen to where they have to be, in a moment. Plain numbers, for the right hand.
/// </summary>
internal sealed class GloveMotion
{
    // Seconds that a hand takes for it, and metres over which it is somebody who was put somewhere else.
    private static float _glides = 0.13f, _tooFar = 0.7f;

    private readonly GloveSkins _skins;
    private readonly GloveMix _mix = new();
    private readonly Vector3[] _places, _normals, _fromPlaces, _fromNormals;
    private readonly Vector4[] _tangents, _fromTangents;
    private Vector3 _fromWrist;
    private Quaternion _fromWay = Quaternion.identity;
    private float _left; // Of the way there, from 1 to 0.
    private int _doing;
    private bool _isSeen, _isLeft;

    public GloveMotion(GloveSkins skins)
    {
        _skins = skins;
        _places = new Vector3[skins.Count];
        _normals = new Vector3[skins.Count];
        _tangents = new Vector4[skins.Count];
        _fromPlaces = new Vector3[skins.Count];
        _fromNormals = new Vector3[skins.Count];
        _fromTangents = new Vector4[skins.Count];
        Places = new Vector3[skins.Count];
        Normals = new Vector3[skins.Count];
        Tangents = new Vector4[skins.Count];
    }

    /// <summary>As it is seen now, in the axes of the wrist.</summary>
    public Vector3[] Places { get; }
    public Vector3[] Normals { get; }
    public Vector4[] Tangents { get; }

    /// <summary>The joint of the wrist where it is seen now, in the axes in which it was told where it is.</summary>
    public Vector3 Wrist { get; private set; }
    public Quaternion WristWay { get; private set; } = Quaternion.identity;

    /// <summary>The fingers have another shape than after the last call.</summary>
    public bool IsNew { get; private set; }

    /// <summary>Nobody sees it any more. When it is back, it is there at once.</summary>
    public void Forget() => _isSeen = false;

    /// <summary>In every picture.</summary>
    /// <param name="doing">What the hand is doing, any number. When it is another one than before, the hand glides.</param>
    /// <param name="at">The zero of the poses, and how they are turned.</param>
    public void Put(GloveMix mix, int doing, bool isLeft, Vector3 at, Quaternion way, float seconds)
    {
        _skins.Cuff(mix, out Vector3 cuff, out Quaternion cuffWay);
        Vector3 wrist = at + way * HallGlove.Mirrored(cuff, isLeft);
        Quaternion wristWay = way * HallGlove.Mirrored(cuffWay, isLeft);
        bool wasGliding = _left > 0f, isFirst = !_isSeen || isLeft != _isLeft;
        if (isFirst)
        {
            _left = 0f;
        }
        else if (doing != _doing)
        {
            _left = 1f;
            _fromWrist = Wrist;
            _fromWay = WristWay;
            Array.Copy(Places, _fromPlaces, Places.Length);
            Array.Copy(Normals, _fromNormals, Normals.Length);
            Array.Copy(Tangents, _fromTangents, Tangents.Length);
        }
        _isSeen = true;
        _isLeft = isLeft;
        _doing = doing;
        _left = Math.Max(0f, _left - Math.Max(0f, seconds) / _glides);
        if (_left > 0f && (_fromWrist - wrist).sqrMagnitude > _tooFar * _tooFar)
        {
            _left = 0f;
        }
        bool isOther = isFirst || !_mix.IsLike(mix);
        if (isOther)
        {
            _mix.Take(mix);
            _skins.Lay(_mix, _places, _normals, _tangents);
        }
        float share = 1f - _left * _left * (3f - 2f * _left);
        if (_left <= 0f)
        {
            Wrist = wrist;
            WristWay = wristWay;
            IsNew = isOther || wasGliding;
            if (IsNew)
            {
                Array.Copy(_places, Places, Places.Length);
                Array.Copy(_normals, Normals, Normals.Length);
                Array.Copy(_tangents, Tangents, Tangents.Length);
            }
            return;
        }
        Wrist = _fromWrist + (wrist - _fromWrist) * share;
        WristWay = Between(_fromWay, wristWay, share);
        IsNew = true;
        for (int k = 0; k < Places.Length; k++)
        {
            Places[k] = _fromPlaces[k] + (_places[k] - _fromPlaces[k]) * share;
            Normals[k] = Unit(_fromNormals[k] + (_normals[k] - _fromNormals[k]) * share);
            Vector4 one = _fromTangents[k], other = _tangents[k];
            Vector3 along = Unit(new Vector3(one.x + (other.x - one.x) * share, one.y + (other.y - one.y) * share, one.z + (other.z - one.z) * share));
            Tangents[k] = new Vector4(along.x, along.y, along.z, other.w);
        }
    }

    /// <summary>Unity's own can't run in the tests.</summary>
    internal static Quaternion Between(Quaternion from, Quaternion to, float share)
    {
        float sign = from.x * to.x + from.y * to.y + from.z * to.z + from.w * to.w < 0f ? -share : share, rest = 1f - share;
        return Unit(from.x * rest + to.x * sign, from.y * rest + to.y * sign, from.z * rest + to.z * sign, from.w * rest + to.w * sign);
    }

    internal static Quaternion Unit(float x, float y, float z, float w)
    {
        float length = (float)Math.Sqrt(x * x + y * y + z * z + w * w);
        return length > 1e-6f ? new Quaternion(x / length, y / length, z / length, w / length) : Quaternion.identity;
    }

    internal static Vector3 Unit(Vector3 way)
    {
        float length = way.magnitude;
        return length > 1e-6f ? way * (1f / length) : Vector3.up;
    }
}
