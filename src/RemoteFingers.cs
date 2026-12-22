using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Curls the fingers of one hand of a remote avatar.
///
/// The bend of each joint runs from a straight pose to a closed one. Those angles are SubmersedVR's own, from
/// VRHands.SetupFingers (MIT, Copyright (c) 2023 Okabintaro, ihatetn931), so other players see your
/// fingers the way you do. The avatar has the same hand bones, because it is a copy of the player's body.
///
/// The game's animation writes the finger bones every frame, before this runs. Each joint remembers that
/// animated pose, blends from it, and goes back to it when the fingers are let go.
/// </summary>
internal sealed class RemoteFingers
{
    private const float FadeTime = 0.25f;
    private const float Smoothing = 0.05f;

    internal readonly struct Bend
    {
        public readonly int Finger; // Index into FingerCurls.
        public readonly string LeftPath, RightPath;
        public readonly Vector3 Straight, Closed;

        public Bend(int finger, string leftPath, string rightPath, Vector3 straight, Vector3 closed)
        {
            Finger = finger;
            LeftPath = leftPath;
            RightPath = rightPath;
            Straight = straight;
            Closed = closed;
        }
    }

    // Bone paths below hand_L and hand_R. Only the fingertip bones are named differently on the right.
    internal static readonly Bend[] Bends = Join(
        Finger(0, "thumb",
            new Vector3(50.2f, 65.0f, 23.1f), new Vector3(20.2f, 50.2f, 31.6f),
            new Vector3(2.7f, -8f, 10f), new Vector3(37.7f, -8f, 34.0f),
            new Vector3(0f, 0f, 2.2f), new Vector3(0f, 0f, 52.9f)),
        Finger(1, "point",
            Vector3.zero, new Vector3(-10f, -16f, 79.1f),
            Vector3.zero, new Vector3(30.0f, 0f, 109.8f),
            Vector3.zero, new Vector3(0f, 2.7f, 76.5f)),
        Finger(2, "midl",
            Vector3.zero, new Vector3(-9f, -16f, 77.1f),
            Vector3.zero, new Vector3(20.0f, 0f, 96.8f),
            Vector3.zero, new Vector3(7.0f, 2.7f, 78.5f)),
        Finger(3, "ring",
            Vector3.zero, new Vector3(-10f, -20f, 74.1f),
            Vector3.zero, new Vector3(15.0f, 0f, 94.8f),
            Vector3.zero, new Vector3(0f, 2.7f, 78.5f)),
        Finger(4, "pinky",
            Vector3.zero, new Vector3(-7f, -15f, 71.1f),
            Vector3.zero, new Vector3(6.0f, 0f, 101.8f),
            Vector3.zero, new Vector3(-8f, 2.7f, 78.5f)));

    private static Bend[] Finger(int index, string name, Vector3 baseStraight, Vector3 baseClosed, Vector3 midStraight, Vector3 midClosed, Vector3 tipStraight, Vector3 tipClosed)
    {
        string left = $"hand_L_{name}", right = $"hand_R_{name}";
        return new[]
        {
            new Bend(index, $"{left}_base", $"{right}_base", baseStraight, baseClosed),
            new Bend(index, $"{left}_base/{left}_mid", $"{right}_base/{right}_mid", midStraight, midClosed),
            new Bend(index, $"{left}_base/{left}_mid/{left}_tip", $"{right}_base/{right}_mid/{right}_tip_rig", tipStraight, tipClosed),
        };
    }

    private static Bend[] Join(params Bend[][] fingers)
    {
        var all = new List<Bend>();
        foreach (Bend[] finger in fingers)
        {
            all.AddRange(finger);
        }
        return all.ToArray();
    }

    private sealed class Joint
    {
        public Transform Bone;
        public Bend Bend;
        private Quaternion _animated, _written;
        private bool _driving;

        public void Apply(float weight, float curl)
        {
            if (!Bone)
            {
                return;
            }
            // If the bone still has exactly what was written last time, the animation didn't touch it this frame
            // (it pauses for avatars you aren't looking at), so the remembered pose still stands.
            Quaternion current = Bone.localRotation;
            if (!_driving || !Same(current, _written))
            {
                _animated = current;
            }
            if (weight <= 0f)
            {
                if (_driving)
                {
                    Bone.localRotation = _animated;
                    _driving = false;
                }
                return;
            }
            Quaternion curled = Quaternion.Euler(Bend.Straight + (Bend.Closed - Bend.Straight) * curl);
            Bone.localRotation = Quaternion.Slerp(_animated, curled, weight);
            _written = Bone.localRotation;
            _driving = true;
        }

        private static bool Same(Quaternion a, Quaternion b) => a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;
    }

    private readonly List<Joint> _joints = new();
    private readonly float[] _curls = new float[FingerCurls.PerHand];
    private float _weight;

    /// <summary>Null when the hand doesn't have the expected finger bones.</summary>
    public static RemoteFingers Create(Transform hand, bool left)
    {
        var fingers = new RemoteFingers();
        foreach (Bend bend in Bends)
        {
            Transform bone = hand.Find(left ? bend.LeftPath : bend.RightPath);
            if (!bone)
            {
                Plugin.LogOnce("fingers-bones", $"A remote avatar has no '{(left ? bend.LeftPath : bend.RightPath)}' bone, so other players' fingers aren't shown.");
                return null;
            }
            fingers._joints.Add(new Joint { Bone = bone, Bend = bend });
        }
        return fingers;
    }

    /// <summary>Once per frame: follow the newest curls while they are valid, and fade out when they aren't.</summary>
    public void Follow(bool valid, float[] curls, float deltaTime)
    {
        if (valid)
        {
            // Coming back from nothing, start at the new pose instead of sweeping from an old one.
            float a = _weight <= 0f ? 1f : 1f - Mathf.Exp(-deltaTime / Smoothing);
            for (int i = 0; i < _curls.Length; i++)
            {
                _curls[i] += (curls[i] - _curls[i]) * a;
            }
        }
        _weight = Mathf.MoveTowards(_weight, valid ? 1f : 0f, deltaTime / FadeTime);
    }

    /// <summary>After the animation has run. When the arm isn't following the player's hand, the fingers don't either.</summary>
    public void Apply(bool armFollows)
    {
        float weight = armFollows ? _weight : 0f;
        foreach (Joint joint in _joints)
        {
            joint.Apply(weight, _curls[joint.Bend.Finger]);
        }
    }
}
