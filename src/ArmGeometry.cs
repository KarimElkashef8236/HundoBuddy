using RootMotion.FinalIK;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Whether an arm on a body copy has real bones that the arm IK can solve. Under SubmersedVR the local
/// player's hand is moved out from under the elbow and the elbow is shrunk to nothing; a copy that still
/// looks like that can't be posed, so its arm is left to its normal animation instead.
/// </summary>
internal static class ArmGeometry
{
    public static bool Intact(FBIKChain chain, out string problem)
    {
        problem = null;
        if (chain?.nodes == null || chain.nodes.Length < 3)
        {
            problem = "no arm bones";
            return false;
        }
        Transform upper = chain.nodes[0].transform;
        Transform elbow = chain.nodes[1].transform;
        Transform hand = chain.nodes[2].transform;
        if (!upper || !elbow || !hand || hand == elbow || elbow == upper)
        {
            problem = "missing arm bones";
        }
        else if (!elbow.IsChildOf(upper) || !hand.IsChildOf(elbow))
        {
            problem = $"{hand.name} isn't under {elbow.name}";
        }
        else if (upper.lossyScale.sqrMagnitude < 0.01f || elbow.lossyScale.sqrMagnitude < 0.01f)
        {
            problem = $"{elbow.name} is shrunk";
        }
        else if (Vector3.Distance(upper.position, elbow.position) < 0.05f || Vector3.Distance(elbow.position, hand.position) < 0.05f)
        {
            problem = "arm bones are collapsed";
        }
        return problem == null;
    }

    public static bool BothIntact(FullBodyBipedIK ik, out string problem)
    {
        if (!ik || ik.solver?.chain == null || ik.solver.chain.Length < 3)
        {
            problem = "no arm IK";
            return false;
        }
        if (!Intact(ik.solver.leftArmChain, out string left))
        {
            problem = "left arm: " + left;
            return false;
        }
        if (!Intact(ik.solver.rightArmChain, out string right))
        {
            problem = "right arm: " + right;
            return false;
        }
        problem = null;
        return true;
    }
}
