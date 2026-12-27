using System.Collections.Generic;
using RootMotion.FinalIK;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Puts a remote avatar's hands where the other player's VR controllers are.
///
/// Uses the game's own arm IK (FinalIK FullBodyBipedIK on player_view). On remote avatars Nitrox replaces
/// ArmsController.Update and rewrites the hand targets and weights every frame, so the targets are set from
/// the solver's OnPreUpdate callback instead, which runs inside the IK update after all of that. Targets the
/// game sets itself (vehicle handles) always win. The Cyclops's helm is different; see RemoteVrHands.Helm.cs.
///
/// The sender measures each hand from their eyes, in the yaw Nitrox sends as their body rotation, and sends it as
/// an offset from the avatar's origin that puts it in the same place seen from the avatar's eyes. While
/// RemoteMotionSmoother turns the avatar, the hand offsets are smoothed with the same delay as that turning,
/// so the hands stay with the torso instead of running ahead of it or trailing behind.
/// </summary>
internal sealed partial class RemoteVrHands : MonoBehaviour
{
    private const float FreshFor = 0.5f;
    private const float FadeTime = 0.25f;
    private const float MinSmoothing = 0.02f;
    private static readonly HashSet<string> VrAssemblies = new() { "SubmersedVR", "SteamVR", "SteamVR_Actions" };

    private sealed class Arm
    {
        public IKEffector Effector;
        public FBIKChain Chain;
        public FullBodyBipedChain Limb;
        public byte Flag;
        public float Side;          // -1 left, +1 right
        public bool Usable;         // the avatar's arm bones are in shape, so IK can solve it
        public Transform Target, BendGoal;
        public Transform OriginalBendGoal;
        public float OriginalBendWeight, OriginalReach;
        public bool Driving;
        public float Weight;
        public bool HaveValid;
        public Vector3 Position;
        public Quaternion Rotation = Quaternion.identity;
        public RemoteFingers Fingers;   // null when this hand's fingers can't be posed
        public bool IsLonger;           // it has grown for this picture, see Lengthen
        public Vector3 ShoulderWas, ElbowWas, WristWas;
        public Vector3 Palm;            // from the wrist to the middle of the palm, in the hand bone's own directions
    }

    private object _remote;
    private Transform _body;
    private FullBodyBipedIK _ik;
    private Arm _left, _right;
    private bool _active;
    private HandPose _latest;
    private readonly FingerCurls _latestFingers = new();
    private float _receivedAt = -100f;
    private float _interval = 1f / 30f;
    private RemoteMotionSmoother _smoother;
    private float _nextSmootherLookup;
    private RemotePda _pda;             // null when this avatar has none
    private RemoteToolEffects _tools;   // null when this avatar can't hold tools

    /// <summary>False when this avatar can't show hands (no IK, or arms the IK can't pose).</summary>
    public bool Ready => _active;

    public void Init(object remote, GameObject body)
    {
        _remote = remote;
        _body = body.transform;
        _ik = GetComponent<FullBodyBipedIK>();
        if (!_ik)
        {
            Plugin.LogOnce("hands-ik", "A remote avatar has no arm IK, so its hands can't follow VR controllers.");
            return;
        }

        // Defensive: an avatar must never carry SubmersedVR's VR hands, which would drive it with the
        // observer's own controllers.
        foreach (Component c in GetComponentsInChildren<Component>(true))
        {
            if (c && VrAssemblies.Contains(c.GetType().Assembly.GetName().Name))
            {
                DestroyImmediate(c);
            }
        }

        IKSolverFullBodyBiped s = _ik.solver;
        _left = MakeArm(s, s.leftHandEffector, s.leftArmChain, FullBodyBipedChain.LeftArm, HandCodec.FlagLeft, -1f, "L");
        _right = MakeArm(s, s.rightHandEffector, s.rightArmChain, FullBodyBipedChain.RightArm, HandCodec.FlagRight, 1f, "R");
        if (!_left.Usable || !_right.Usable)
        {
            // Leave the IK as BodyFix left it: turning it on here would let the game's vehicle and chair
            // targets pose arms that can't be posed.
            if (Hooks.SubmersedVr)
            {
                Plugin.LogOnce("hands-bones", "A remote avatar's arms aren't in shape for IK, so they keep their normal animation and VR hands aren't shown on them.");
            }
            return;
        }

        _pda = RemotePda.Create(gameObject);
        _tools = RemoteToolEffects.Create(gameObject, _right.Chain.nodes[2].transform);
        s.OnPreUpdate += ApplyHands;
        // The body copy normally has IK on already (BodyFix).
        _ik.enabled = true;
        _left.Fingers = RemoteFingers.Create(_left.Chain.nodes[2].transform, left: true);
        _right.Fingers = RemoteFingers.Create(_right.Chain.nodes[2].transform, left: false);
        _left.Palm = MiddleOfPalm(_left.Chain.nodes[2].transform, "hand_L_midl_base");
        _right.Palm = MiddleOfPalm(_right.Chain.nodes[2].transform, "hand_R_midl_base");
        _helmOf = NitroxBridge.HelmWatcher(remote);
        _active = true;
    }

    private Arm MakeArm(IKSolverFullBodyBiped s, IKEffector effector, FBIKChain chain, FullBodyBipedChain limb, byte flag, float side, string name)
    {
        IKConstraintBend bend = s.GetBendConstraint(limb);
        bool usable = ArmGeometry.Intact(chain, out string problem);
        if (!usable)
        {
            Plugin.Verbose($"Remote avatar's {(side < 0 ? "left" : "right")} arm can't be posed: {problem}.");
        }
        var arm = new Arm
        {
            Effector = effector,
            Chain = chain,
            Limb = limb,
            Flag = flag,
            Side = side,
            Usable = usable,
            Target = new GameObject("HundoBuddyHandTarget" + name).transform,
            BendGoal = new GameObject("HundoBuddyElbowGuide" + name).transform,
            OriginalBendGoal = bend.bendGoal,
            OriginalBendWeight = bend.weight,
            OriginalReach = chain.reach,
        };
        arm.Target.SetParent(_body, false);
        arm.BendGoal.SetParent(_body, false);
        return arm;
    }

    internal static Vector3 MiddleOfPalm(Transform hand, string middleFinger)
    {
        Transform finger = hand.Find(middleFinger);
        return finger ? Quaternion.Inverse(hand.rotation) * (finger.position - hand.position) * 0.5f : Vector3.zero;
    }

    /// <summary>From the wrist to the middle of the palm, in the hand bone's own directions. Your own hands are the same model.</summary>
    public Vector3 PalmOffset(bool left) => _active ? (left ? _left : _right).Palm : Vector3.zero;

    /// <summary>Where the middle of this avatar's palm is drawn. False while that hand isn't following a controller.</summary>
    public bool TryPalm(bool left, out Vector3 palm)
    {
        palm = default;
        Arm arm = left ? _left : _right;
        if (!_active || !arm.Driving || arm.Weight < 0.9f)
        {
            return false;
        }
        Transform hand = arm.Chain.nodes[2].transform;
        if (!hand)
        {
            return false;
        }
        palm = hand.position + hand.rotation * arm.Palm;
        return true;
    }

    /// <summary>Whether that hand is closed. False when the player doesn't send fingers.</summary>
    public bool IsFist(bool left) =>
        Time.time - _receivedAt < FreshFor
        && (_latestFingers.Flags & (left ? HandCodec.FlagLeft : HandCodec.FlagRight)) != 0
        && HighFives.IsFist(left ? _latestFingers.Left : _latestFingers.Right);

    /// <summary>Whether this player has their PDA open, which is also how they look into a locker.</summary>
    public bool HasPdaOpen => Time.time - _receivedAt < FreshFor && (_latest.Flags & HandCodec.FlagPda) != 0;

    /// <summary>The screen of the PDA in this avatar's hand, or null while none is shown.</summary>
    public Transform PdaScreen => _pda?.Screen;

    /// <summary>Takes the newest sample. fingers is null when it came without any.</summary>
    public void Push(HandPose pose, FingerCurls fingers)
    {
        // Track how often poses actually arrive; that sets how much smoothing matches the torso's delay.
        float now = Time.time;
        float gap = now - _receivedAt;
        if (gap > 0.005f && gap < 0.5f)
        {
            _interval = Mathf.Lerp(_interval, gap, 0.1f);
        }
        _latest = pose;
        if (fingers != null)
        {
            _latestFingers.CopyFrom(fingers);
        }
        else
        {
            _latestFingers.Flags = 0;
        }
        _receivedAt = now;
    }

    private void Update()
    {
        if (!_active)
        {
            return;
        }
        Straighten();
        bool atHelm = FollowHelm();
        bool fresh = Time.time - _receivedAt < FreshFor && Plugin.ShowOtherHands.Value && (atHelm || !NitroxBridge.InVehicleOrChair(_remote));
        _pda?.Follow(fresh && (_latest.Flags & HandCodec.FlagPda) != 0);
        _tools?.Follow(fresh && (_latest.Flags & HandCodec.FlagToolEffect) != 0);

        // While HundoBuddy's smoother turns the torso, it follows each new body yaw with a time constant of
        // RotationCorrectionTime. A pose is held between samples, which already adds half a sample interval of
        // delay on average, so smooth by the rest, and the hands and the torso share one delay. When Nitrox
        // turns the torso itself (with smoothing off), it turns with almost no delay, so
        // the hands only get enough smoothing to hide the steps between samples. The same goes for a seat at the helm.
        if (!_smoother && Time.time >= _nextSmootherLookup)
        {
            _smoother = _body.GetComponent<RemoteMotionSmoother>(); // Added on the first movement packet.
            _nextSmootherLookup = Time.time + 1f;
        }
        float torsoDelay = !atHelm && _smoother && _smoother.DrivesRotation ? RemoteMotionSmoother.RotationCorrectionTime : 0f;
        float tau = Mathf.Max(MinSmoothing, torsoDelay - 0.5f * _interval);
        float a = 1f - Mathf.Exp(-Time.deltaTime / tau);
        UpdateArm(_left, fresh, a, new Vector3(_latest.Lx, _latest.Ly, _latest.Lz), new Quaternion(_latest.Lqx, _latest.Lqy, _latest.Lqz, _latest.Lqw));
        UpdateArm(_right, fresh, a, new Vector3(_latest.Rx, _latest.Ry, _latest.Rz), new Quaternion(_latest.Rqx, _latest.Rqy, _latest.Rqz, _latest.Rqw));

        // At the helm, the fingers of a hand that isn't sent close around the wheel by the game's own animation.
        int shown = !fresh || !Plugin.ShowOtherFingers.Value ? 0 : atHelm ? _latestFingers.Flags & _latest.Flags : _latestFingers.Flags;
        _left.Fingers?.Follow((shown & HandCodec.FlagLeft) != 0, _latestFingers.Left, Time.deltaTime);
        _right.Fingers?.Follow((shown & HandCodec.FlagRight) != 0, _latestFingers.Right, Time.deltaTime);
    }

    private void UpdateArm(Arm arm, bool fresh, float a, Vector3 position, Quaternion rotation)
    {
        bool valid = fresh && arm.Usable && (_latest.Flags & arm.Flag) != 0;
        arm.Weight = Mathf.MoveTowards(arm.Weight, valid ? 1f : 0f, Time.deltaTime / FadeTime);
        if (!valid)
        {
            return; // Hold the last good pose while fading out.
        }
        if (!arm.HaveValid)
        {
            arm.Position = position;
            arm.Rotation = rotation;
            arm.HaveValid = true;
        }
        else
        {
            arm.Position = Vector3.Lerp(arm.Position, position, a);
            arm.Rotation = Quaternion.Slerp(arm.Rotation, rotation, a);
        }
    }

    // Runs inside the IK solver's LateUpdate, after the animator and ArmsController.
    private void ApplyHands()
    {
        if (!_active || !_ik || !_body)
        {
            return;
        }

        Bow(); // First, because the arms begin at the shoulders.
        KeepBody(IsAtTable || _bowShare > 0f);
        if (IsAtTable)
        {
            ApplyAtTable(_ik.solver);
            return;
        }
        if (_helm)
        {
            ApplyAtHelm(_ik.solver);
            return;
        }

        // The avatar's own rendered yaw, so the hands turn together with the torso.
        Quaternion yaw = Quaternion.Euler(0f, _body.eulerAngles.y, 0f);
        Vector3 anchor = _body.position + yaw * new Vector3(0f, Plugin.HandOffsetUp.Value, Plugin.HandOffsetForward.Value);
        if (float.IsNaN(anchor.x) || float.IsInfinity(anchor.x))
        {
            return;
        }

        IKSolverFullBodyBiped s = _ik.solver;
        FollowHang();
        bool any = Drive(s, _left, Hanging(true, anchor + yaw * _left.Position), yaw * _left.Rotation, yaw);
        any |= Drive(s, _right, Hanging(false, anchor + yaw * _right.Position), yaw * _right.Rotation, yaw);
        if (any)
        {
            s.IKPositionWeight = 1f;
        }
        _left.Fingers?.Apply(_left.Driving);
        _right.Fingers?.Apply(_right.Driving);
    }

    private bool Drive(IKSolverFullBodyBiped s, Arm arm, Vector3 position, Quaternion rotation, Quaternion yaw)
    {
        IKConstraintBend bend = s.GetBendConstraint(arm.Limb);

        // A target the game set (vehicle or chair handle) wins. The game's Reconfigure already set the left
        // arm's elbow for it; the right arm needs its original elbow settings back.
        if (arm.Effector.target != null && arm.Effector.target != arm.Target)
        {
            if (arm.Driving)
            {
                Release(arm, bend, restoreBend: arm.Limb == FullBodyBipedChain.RightArm, clearTarget: false);
            }
            return false;
        }
        if (arm.Weight <= 0.001f || !arm.HaveValid)
        {
            if (arm.Driving)
            {
                Release(arm, bend, restoreBend: true, clearTarget: true);
            }
            return false;
        }
        arm.Driving = true;
        position = WithinReach(arm, position);

        arm.Target.SetPositionAndRotation(position, rotation);
        arm.Effector.target = arm.Target;
        arm.Effector.positionWeight = arm.Weight;
        arm.Effector.rotationWeight = arm.Weight;
        GuideElbow(arm, bend, position, yaw);

        // Don't let the arm drag the torso toward the hand.
        arm.Chain.reach = 0f;
        return true;
    }

    // Keep the target within arm's reach, or the solver would pull the whole torso toward it.
    private static Vector3 WithinReach(Arm arm, Vector3 position)
    {
        Vector3 shoulder = arm.Chain.nodes[0].transform.position;
        Vector3 elbow = arm.Chain.nodes[1].transform.position;
        Vector3 wrist = arm.Chain.nodes[2].transform.position;
        float reach = 0.97f * (Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, wrist));
        Vector3 toTarget = position - shoulder;
        return reach > 0.05f && toTarget.magnitude > reach ? shoulder + toTarget.normalized * reach : position;
    }

    private static void GuideElbow(Arm arm, IKConstraintBend bend, Vector3 position, Quaternion yaw)
    {
        // Guide the elbow down, out and back from the arm, firmly when the hand is low and gently when it is
        // raised, so it doesn't swing with wrist roll or flip when the hand goes overhead.
        Vector3 shoulder = arm.Chain.nodes[0].transform.position;
        arm.BendGoal.position = (shoulder + position) * 0.5f + yaw * new Vector3(arm.Side * 0.25f, -0.2f, -0.15f);
        bend.bendGoal = arm.BendGoal;
        bend.weight = Mathf.Lerp(0.8f, 0.3f, Mathf.InverseLerp(-0.2f, 0.4f, position.y - shoulder.y)) * arm.Weight;
    }

    private static void Release(Arm arm, IKConstraintBend bend, bool restoreBend, bool clearTarget)
    {
        if (clearTarget)
        {
            arm.Effector.target = null;
            arm.Effector.positionWeight = 0f;
            arm.Effector.rotationWeight = 0f;
        }
        if (restoreBend)
        {
            bend.bendGoal = arm.OriginalBendGoal;
            bend.weight = arm.OriginalBendWeight;
        }
        arm.Chain.reach = arm.OriginalReach;
        arm.Driving = false;
    }

    private void OnDestroy()
    {
        if (_ik && _active)
        {
            Straighten();
            KeepBody(false);
            _ik.solver.OnPreUpdate -= ApplyHands;
        }
        foreach (Arm arm in new[] { _left, _right })
        {
            if (arm == null) continue;
            if (arm.Target) Destroy(arm.Target.gameObject);
            if (arm.BendGoal) Destroy(arm.BendGoal.gameObject);
        }
    }
}
