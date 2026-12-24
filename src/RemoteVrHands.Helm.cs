using System;
using RootMotion.FinalIK;
using UnityEngine;

namespace HundoBuddy;

// A friend's hands while they steer the Cyclops.
//
// Nitrox glues both hands of a pilot to the wheel, at two fixed places. A pilot in VR moves their hands freely, points
// at buttons, and holds the wheel wherever they like. So while their game sends a hand, it goes there. A hand that
// holds the wheel isn't sent; it stays on the wheel and turns with it, at the place where they took hold.
//
// All of this is measured from the seat or the wheel, which are part of the same ship in every game, so it fits
// however the ship moves. A friend whose HundoBuddy doesn't send any of this keeps both hands on the wheel, as before.
internal sealed partial class RemoteVrHands
{
    private struct Hold
    {
        public bool Known;
        public Vector3 Position; // In the axes of the wheel bone.
        public Quaternion Rotation;
    }

    private Func<PilotingChair> _helmOf;
    private PilotingChair _helm; // Where they sit. Null when they don't steer.
    private Hold _leftHold, _rightHold;

    /// <summary>They took hold of the wheel here. It counts until they do so somewhere else, or get up.</summary>
    public void HoldWheel(bool left, Vector3 position, Quaternion rotation)
    {
        float size = Mathf.Sqrt(Quaternion.Dot(rotation, rotation));
        if (position.sqrMagnitude > 1f || size < 0.5f || size > 2f)
        {
            return;
        }
        var way = new Quaternion(rotation.x / size, rotation.y / size, rotation.z / size, rotation.w / size);
        var hold = new Hold { Known = true, Position = position, Rotation = way };
        if (left)
        {
            _leftHold = hold;
        }
        else
        {
            _rightHold = hold;
        }
    }

    /// <summary>Once per frame. Whether they sit at a helm.</summary>
    private bool FollowHelm()
    {
        PilotingChair helm = _helmOf?.Invoke();
        if (!helm)
        {
            helm = null; // Also when it was destroyed with the ship.
        }
        if (!ReferenceEquals(helm, _helm))
        {
            _helm = helm;
            // Hands are measured from somewhere else now, so wait for new numbers. An older HundoBuddy won't send any.
            _latest.Flags = 0;
            _left.HaveValid = _right.HaveValid = false;
            _left.Weight = _right.Weight = 0f;
            if (!helm)
            {
                _leftHold = _rightHold = default;
            }
        }
        return helm;
    }

    private void ApplyAtHelm(IKSolverFullBodyBiped s)
    {
        bool any = DriveAtHelm(s, _left, _helm.leftHandPlug, _leftHold);
        any |= DriveAtHelm(s, _right, _helm.rightHandPlug, _rightHold);
        if (any)
        {
            s.IKPositionWeight = 1f;
        }
        _left.Fingers?.Apply(_left.Driving);
        _right.Fingers?.Apply(_right.Driving);
    }

    private bool DriveAtHelm(IKSolverFullBodyBiped s, Arm arm, Transform plug, Hold hold)
    {
        IKConstraintBend bend = s.GetBendConstraint(arm.Limb);
        bool right = arm.Limb == FullBodyBipedChain.RightArm;
        if (!plug || (arm.Effector.target != plug && arm.Effector.target != arm.Target))
        {
            // Nitrox hasn't put this hand on the wheel, or something else has it.
            if (arm.Driving)
            {
                Release(arm, bend, restoreBend: right, clearTarget: false);
            }
            return false;
        }
        bool free = arm.Weight > 0.001f && arm.HaveValid;
        bool placed = hold.Known && Plugin.ShowOtherHands.Value;
        if (!free)
        {
            // The game steers this elbow the way it does for any pilot.
            bend.bendGoal = right ? arm.OriginalBendGoal : null;
            bend.weight = right ? arm.OriginalBendWeight : 0f;
            arm.Chain.reach = arm.OriginalReach;
            if (!placed)
            {
                arm.Effector.target = plug;
                arm.Driving = false;
                return false;
            }
        }
        arm.Driving = true;

        Vector3 position = plug.position;
        Quaternion rotation = plug.rotation;
        if (placed)
        {
            position = plug.parent.position + plug.parent.rotation * hold.Position;
            rotation = plug.parent.rotation * hold.Rotation;
        }
        if (free)
        {
            // Their body sits exactly on the seat, which is where their hands were measured from.
            Vector3 theirs = WithinReach(arm, _body.position + _body.rotation * arm.Position);
            position = Vector3.Lerp(position, theirs, arm.Weight);
            rotation = Quaternion.Slerp(rotation, _body.rotation * arm.Rotation, arm.Weight);
            GuideElbow(arm, bend, position, _body.rotation);
            arm.Chain.reach = 0f;
        }
        arm.Target.SetPositionAndRotation(position, rotation);
        arm.Effector.target = arm.Target;
        arm.Effector.positionWeight = 1f;
        arm.Effector.rotationWeight = 1f;
        return true;
    }
}
