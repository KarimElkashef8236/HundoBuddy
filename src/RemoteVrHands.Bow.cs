using System;
using System.Collections.Generic;
using RootMotion.FinalIK;
using UnityEngine;

namespace HundoBuddy;

// A friend who bends over the pool table. Nitrox sends where he stands and which way he looks, so his figure stood upright
// beside the table, and its arms were too short for the cue that he really holds. His own PC says where his eyes are: here his
// back bends until his head is there. His feet stay where they stand, and his face goes on looking ahead.
internal sealed partial class RemoteVrHands
{
    private const float BowFadeTime = 0.25f, TwistTime = 0.12f;

    /// <summary>From the hips up to the head. Null until it is needed, and empty when it can't be found.</summary>
    private Transform[] _back;
    private bool _isHeadFirst; // The game's skeleton hangs from the head: the neck is its child, and so on down to the hips.
    private Vector3[] _backAt, _backWas;
    private Quaternion[] _backTurn, _backWasTurned;
    private bool _isBent;

    private Transform _bowTable;
    private Vector3 _bowEyes;
    private int _bowSaidIn = -100;
    private float _bowShare;
    private int _chest;          // Which bone of the back carries the arms.
    private float _twist;        // Degrees the chest is turned, so that the shoulder of a far hand comes forward.
    private int _iterations;     // Of the game's solver, while it only bends the limbs. Otherwise 0.
    private Vector3 _step;       // And he comes so much nearer with his whole body when that isn't enough. In the world.

    /// <summary>Where his eyes are, in the axes of the table. Say it every frame, before the arms are posed.</summary>
    public void BowTo(Transform table, Vector3 eyes)
    {
        _bowTable = table;
        _bowEyes = eyes;
        _bowSaidIn = Time.frameCount;
    }

    /// <summary>His head is drawn where he has it.</summary>
    public bool IsBowing => _bowShare > 0.9f;

    private void Bow()
    {
        bool isSaid = _bowTable && Time.frameCount - _bowSaidIn <= 1 && Plugin.ShowOtherHands.Value;
        _bowShare = Mathf.MoveTowards(_bowShare, isSaid ? 1f : 0f, Time.deltaTime / BowFadeTime);
        if (_bowShare <= 0f || !_bowTable || !FindBack())
        {
            _twist = 0f;
            _step = Vector3.zero;
            return;
        }
        int head = _back.Length - 1;
        for (int i = 0; i <= head; i++)
        {
            _backWas[i] = _back[i].localPosition;
            _backWasTurned[i] = _back[i].localRotation;
            _backAt[i] = _back[i].position;
            _backTurn[i] = _back[i].rotation;
        }
        Quaternion look = _backTurn[head];
        Vector3 to = _bowTable.TransformPoint(_bowEyes) - _body.forward * BowSums.EyesAhead;
        bool isBent = BowSums.Bend(_backAt, _backTurn, to, _bowTable.up, _bowShare);
        if (isBent)
        {
            _backTurn[head] = Quaternion.Slerp(_backTurn[head], look, BowSums.LooksAhead);
        }
        bool isTwisted = TwistBack(), isNearer = StepNearer();
        if (!isBent && !isTwisted && !isNearer)
        {
            return;
        }
        _isBent = true;
        for (int i = 0; i <= head; i++)
        {
            int bone = _isHeadFirst ? head - i : i; // What hangs on a bone goes with it, so that one first.
            _back[bone].SetPositionAndRotation(_backAt[bone], _backTurn[bone]);
        }
    }

    /// <summary>
    /// The game's solver poses the whole body so that the hands get to where they are. That moves the shoulders by up to
    /// 12 cm, away from where they have just been put. At a table the body is posed here, and the solver only bends the limbs.
    /// </summary>
    private void KeepBody(bool isPosed)
    {
        IKSolverFullBodyBiped solver = _ik.solver;
        if (isPosed && solver.iterations > 0)
        {
            _iterations = solver.iterations;
            solver.iterations = 0;
        }
        else if (!isPosed && _iterations > 0)
        {
            solver.iterations = _iterations;
            _iterations = 0;
        }
    }

    /// <summary>Who puts one hand far ahead on the table turns that shoulder to it, and the other one goes back with the cue.</summary>
    private bool TwistBack()
    {
        Vector3 chest = _backAt[_chest], axis = (chest - _backAt[0]).normalized;
        float wanted = 0f;
        if (IsAtTable && axis != Vector3.zero)
        {
            Quaternion turned = _backTurn[_chest] * Quaternion.Inverse(_back[_chest].rotation); // Its place in the picture is still the old one.
            Vector3 old = _back[_chest].position;
            Transform left = _left.Chain.nodes[0].transform, right = _right.Chain.nodes[0].transform;
            wanted = BowSums.Twist(chest, axis, chest + turned * (left.position - old), chest + turned * (right.position - old),
                WristAtTable(true), WristAtTable(false), LengthOf(_left), LengthOf(_right));
        }
        _twist = Mathf.Lerp(_twist, wanted * _bowShare, 1f - Mathf.Exp(-Time.deltaTime / TwistTime));
        if (Mathf.Abs(_twist) < 0.2f)
        {
            return false;
        }
        BowSums.Twist(_backTurn, _chest, axis, _twist);
        return true;
    }

    /// <summary>
    /// A hand that lies further out than even a grown arm gets takes the whole figure along, a hand's breadth at most. Nobody
    /// sees that the friend stands a little nearer to the table, but everybody sees a glove without an arm.
    /// </summary>
    private bool StepNearer()
    {
        Vector3 wanted = Vector3.zero;
        if (IsAtTable)
        {
            Quaternion turned = _backTurn[_chest] * Quaternion.Inverse(_back[_chest].rotation);
            Vector3 chest = _backAt[_chest], old = _back[_chest].position, up = _bowTable.up;
            for (int hand = 0; hand < 2; hand++)
            {
                Arm arm = hand == 0 ? _left : _right;
                Vector3 shoulder = chest + turned * (arm.Chain.nodes[0].transform.position - old);
                wanted += BowSums.Step(shoulder, WristAtTable(hand == 0), LengthOf(arm), up);
            }
        }
        _step = Vector3.Lerp(_step, Vector3.ClampMagnitude(wanted, BowSums.MostNearer) * _bowShare, 1f - Mathf.Exp(-Time.deltaTime / TwistTime));
        if (_step.sqrMagnitude < 1e-6f)
        {
            return false;
        }
        for (int i = 0; i < _backAt.Length; i++)
        {
            _backAt[i] += _step;
        }
        return true;
    }

    /// <summary>Where this hand holds something at the table, in the world. Not a number when it doesn't.</summary>
    private Vector3 WristAtTable(bool isLeft)
    {
        AtTable held = isLeft == _bat.IsLeft && _bat.Share > 0f ? _bat : isLeft == _ball.IsLeft && _ball.Share > 0f ? _ball : null;
        return held != null && held.IsWrist && held.Table ? held.Table.TransformPoint(held.Place) : new Vector3(float.NaN, 0f, 0f);
    }

    private static float LengthOf(Arm arm)
    {
        Vector3 elbow = arm.Chain.nodes[1].transform.position;
        return Vector3.Distance(arm.Chain.nodes[0].transform.position, elbow) + Vector3.Distance(elbow, arm.Chain.nodes[2].transform.position);
    }

    /// <summary>
    /// The arms of the game's figure are a good deal shorter than those of most people. What he holds is where it really is,
    /// so an arm that doesn't get there grows by as much as is needed, up to a third, and then the shoulder itself comes
    /// forward a little, as everybody's does for the last centimetres.
    /// </summary>
    private static void Lengthen(Arm arm, Vector3 to, float share)
    {
        Transform shoulder = arm.Chain.nodes[0].transform, elbow = arm.Chain.nodes[1].transform, wrist = arm.Chain.nodes[2].transform;
        float by = BowSums.Longer((to - shoulder.position).magnitude, LengthOf(arm), share);
        if (by <= 1f || arm.IsLonger)
        {
            return;
        }
        arm.IsLonger = true;
        arm.ShoulderWas = shoulder.localPosition;
        arm.ElbowWas = elbow.localPosition;
        arm.WristWas = wrist.localPosition;
        Vector3 upper = elbow.position - shoulder.position, lower = wrist.position - elbow.position, way = to - shoulder.position;
        shoulder.position += way.normalized * BowSums.ShoulderOut(way.magnitude, (upper.magnitude + lower.magnitude) * by, share);
        elbow.position = shoulder.position + upper * by;
        wrist.position = elbow.position + lower * by;
    }

    private static void Shorten(Arm arm)
    {
        if (!arm.IsLonger)
        {
            return;
        }
        arm.IsLonger = false;
        Transform shoulder = arm.Chain.nodes[0].transform, elbow = arm.Chain.nodes[1].transform, wrist = arm.Chain.nodes[2].transform;
        if (shoulder && elbow && wrist)
        {
            shoulder.localPosition = arm.ShoulderWas;
            elbow.localPosition = arm.ElbowWas;
            wrist.localPosition = arm.WristWas;
        }
    }

    /// <summary>Before the animator: it may leave a bone alone that nothing else moves, and that one would bend further every time.</summary>
    private void Straighten()
    {
        Shorten(_left);
        Shorten(_right);
        if (!_isBent)
        {
            return;
        }
        _isBent = false;
        for (int i = 0; i < _back.Length; i++)
        {
            if (_back[i])
            {
                _back[i].localPosition = _backWas[i];
                _back[i].localRotation = _backWasTurned[i];
            }
        }
    }

    private bool FindBack()
    {
        if (_back == null)
        {
            Transform hips = _ik.references.pelvis, head = _ik.references.head;
            _isHeadFirst = hips && head && hips.IsChildOf(head);
            Transform last = _isHeadFirst ? head : hips;
            var bones = new List<Transform>();
            for (Transform bone = _isHeadFirst ? hips : head; bone && last && bone.IsChildOf(last); bone = bone.parent)
            {
                bones.Add(bone);
            }
            if (!_isHeadFirst)
            {
                bones.Reverse();
            }
            _back = bones.Count >= 3 ? bones.ToArray() : new Transform[0];
            _chest = 0;
            for (int i = 0; i < _back.Length; i++)
            {
                if (_left.Chain.nodes[0].transform.IsChildOf(_back[_isHeadFirst ? _back.Length - 1 - i : i]))
                {
                    _chest = _isHeadFirst ? _back.Length - 1 - i : i; // The last one that is: the arms hang on it, and it on the others.
                }
            }
            _backAt = new Vector3[_back.Length];
            _backWas = new Vector3[_back.Length];
            _backTurn = new Quaternion[_back.Length];
            _backWasTurned = new Quaternion[_back.Length];
        }
        return _back.Length > 0 && _back[0] && _back[_back.Length - 1];
    }
}

/// <summary>How far a back has to bend. Plain numbers.</summary>
internal static class BowSums
{
    /// <summary>The eyes are so many metres before the bone of the head.</summary>
    public const float EyesAhead = 0.08f;

    /// <summary>So much of the way back up the neck bends, so that he looks at the table and not at his feet.</summary>
    public const float LooksAhead = 0.75f;

    // Degrees from the upright. Nobody's back bends further, and less than the least isn't worth it.
    private const float Most = 72f, Least = 0.3f;
    private const float Nearest = 0.25f; // Metres from the hips to the head. Whoever sits on the floor doesn't bend.
    private const float Hips = 0.55f;    // Their share. The rest is spread evenly.

    /// <summary>Bends a back until its head is where it shall be, or as near as it gets. The hips stay as they are.</summary>
    /// <param name="at">The places of its bones, from the hips up to the head.</param>
    /// <param name="turn">How they are turned.</param>
    /// <param name="share">0 not at all, 1 all the way.</param>
    /// <returns>False when nothing has to bend.</returns>
    public static bool Bend(Vector3[] at, Quaternion[] turn, Vector3 head, Vector3 up, float share)
    {
        int last = at.Length - 1;
        Vector3 upright = at[last] - at[0];
        if (!Turn(upright, head - at[0], up, out Vector3 axis, out float degrees))
        {
            return false;
        }
        Vector3 end = Turned(axis, degrees * share) * upright;
        for (int i = 0; i < last; i++)
        {
            Around(at, turn, i, axis, degrees * share * Part(i, last));
        }
        // The upper bones only took a part of it with them, so the hips do the rest.
        if (Turn(at[last] - at[0], end, up, out axis, out degrees))
        {
            Around(at, turn, 0, axis, degrees);
        }
        return true;
    }

    private static void Around(Vector3[] at, Quaternion[] turn, int joint, Vector3 axis, float degrees)
    {
        Quaternion by = Turned(axis, degrees);
        for (int i = joint; i < at.Length; i++)
        {
            at[i] = at[joint] + by * (at[i] - at[joint]);
            turn[i] = i == 0 ? turn[i] : by * turn[i]; // The legs hang on the hips.
        }
    }

    private const float MostTwisted = 44f, TwistStep = 2f;
    private const float Reaches = 0.97f;       // Of an arm that is stretched out. A straight elbow looks stiff, and flips.
    private const float MostLonger = 1.3f, MostOut = 0.09f;

    /// <summary>So many metres nearer to the table than he stands, at most.</summary>
    public const float MostNearer = 0.16f;

    /// <summary>How far the chest has to turn so that both hands get to where they are, or as near as possible.</summary>
    /// <param name="left">The left shoulder, and then the right one, with the chest as it is. In the world, as the rest.</param>
    /// <param name="toLeft">Where the left wrist has to be. Not a number when it is free.</param>
    /// <returns>Degrees round the axis. The least that does it.</returns>
    public static float Twist(Vector3 chest, Vector3 axis, Vector3 left, Vector3 right, Vector3 toLeft, Vector3 toRight, float leftLength, float rightLength)
    {
        float best = 0f, least = float.MaxValue;
        for (float degrees = 0f; degrees <= MostTwisted; degrees = degrees > 0f ? -degrees : TwistStep - degrees)
        {
            Quaternion by = Turned(axis, degrees);
            float cost = Short(chest + by * (left - chest), toLeft, leftLength) + Short(chest + by * (right - chest), toRight, rightLength)
                + 0.0002f * degrees * degrees / (MostTwisted * MostTwisted); // Nobody turns for a centimetre.
            if (cost < least)
            {
                least = cost;
                best = degrees;
            }
        }
        return best;
    }

    private static float Short(Vector3 shoulder, Vector3 to, float length)
    {
        float missing = (to - shoulder).magnitude - Reaches * length;
        return missing > 0f ? missing * missing : 0f; // Also for a free hand: then it is no number.
    }

    /// <summary>The chest turns, and what is below it less and less. The neck comes along a little, and the face not at all.</summary>
    public static void Twist(Quaternion[] turn, int chest, Vector3 axis, float degrees)
    {
        for (int i = 1; i < turn.Length - 1; i++)
        {
            turn[i] = Turned(axis, i <= chest ? degrees * i / chest : 0.4f * degrees) * turn[i];
        }
    }

    /// <summary>By how much an arm of this length has to grow to get that far.</summary>
    public static float Longer(float distance, float length, float share)
    {
        float by = distance / (Reaches * length);
        return by > 1f && length > Nearest ? 1f + (Math.Min(by, MostLonger) - 1f) * share : 1f;
    }

    /// <summary>How far the shoulder of a grown arm comes forward for what is still missing, in metres.</summary>
    public static float ShoulderOut(float distance, float length, float share)
    {
        float missing = distance - Reaches * length;
        return missing > 0f ? Math.Min(missing, MostOut) * share : 0f;
    }

    /// <summary>The way over the floor that is missing so that the longest arm gets there.</summary>
    /// <param name="to">Where the wrist has to be. Not a number when the hand is free.</param>
    public static Vector3 Step(Vector3 shoulder, Vector3 to, float length, Vector3 up)
    {
        Vector3 way = to - shoulder;
        float height = Vector3.Dot(way, up), reach = Reaches * length * MostLonger + MostOut;
        Vector3 aside = way - up * height;
        float far = aside.magnitude, left = reach * reach - height * height;
        float missing = far - (float)Math.Sqrt(Math.Max(0f, left));
        return missing > 0f && far > 0.01f ? aside * (Math.Min(missing, MostNearer) / far) : Vector3.zero; // Also for a free hand.
    }

    private static Quaternion Turned(Vector3 axis, float degrees)
    {
        double half = degrees * Math.PI / 360;
        float sine = (float)Math.Sin(half);
        return new Quaternion(axis.x * sine, axis.y * sine, axis.z * sine, (float)Math.Cos(half));
    }

    /// <summary>From the way the back goes now to the way it has to go.</summary>
    /// <param name="now">From the hips to the head. The same for wanted, where the head shall be.</param>
    /// <param name="axis">One long.</param>
    /// <returns>False when nothing has to bend.</returns>
    public static bool Turn(Vector3 now, Vector3 wanted, Vector3 up, out Vector3 axis, out float degrees)
    {
        axis = up;
        degrees = 0f;
        float length = wanted.magnitude;
        if (!(now.magnitude > Nearest) || !(length > Nearest) || float.IsInfinity(length))
        {
            return false; // Also for numbers that are none.
        }
        wanted /= length;
        now /= now.magnitude;
        // Not further down than a back can bend: then in the same direction, as far as it goes.
        float upright = Vector3.Dot(wanted, up), most = (float)Math.Cos(Most * Math.PI / 180);
        Vector3 aside = wanted - up * upright;
        if (upright < most)
        {
            if (aside.sqrMagnitude < 1e-6f)
            {
                return false;
            }
            wanted = up * most + aside.normalized * (float)Math.Sqrt(1 - most * most);
        }
        axis = Vector3.Cross(now, wanted);
        float sine = axis.magnitude;
        degrees = (float)(Math.Atan2(sine, Vector3.Dot(now, wanted)) * 180 / Math.PI);
        if (sine < 1e-5f || degrees < Least)
        {
            return false;
        }
        axis /= sine;
        return true;
    }

    /// <summary>What each bone of the back bends, from the hips up. Together 1.</summary>
    public static float Part(int bone, int count) => count == 1 ? 1f : bone == 0 ? Hips : (1f - Hips) / (count - 1);
}
