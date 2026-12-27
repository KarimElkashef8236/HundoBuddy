using RootMotion.FinalIK;
using UnityEngine;

namespace HundoBuddy;

// A friend's hands while they play table tennis.
//
// Usually a hand is measured from the avatar's eyes, which trail a little behind the real head. That is fine for waving.
// But the bat is drawn where it really is, to the centimetre, because you have to play against it. A hand that floats
// beside it would look wrong, so here the hand comes to the handle, wherever the body is. If the arm is too short, it grows
// a little (Lengthen), and beyond that the bat stays right and the hand lets go of it. The same goes for the palm under a ball that is about to be served.
internal sealed partial class RemoteVrHands
{
    private const float TableFadeTime = 0.15f;

    /// <summary>What one hand is said to hold at the table. Counts only as long as somebody goes on saying it.</summary>
    private sealed class AtTable
    {
        public Transform Table;
        public bool IsLeft;
        public Vector3 Place;
        public Quaternion Way;
        public bool IsWrist; // Place is that of the wrist and Way is known. Or else Place is the middle of the palm.
        public int SaidIn = -100;
        public float Share; // 0 is where their hand is anyway, 1 is here.

        public void Say(Transform table, bool isLeft, Vector3 place, Quaternion way, bool isWrist)
        {
            if (isLeft != IsLeft)
            {
                IsLeft = isLeft;
                Share = 0f;
            }
            Table = table;
            Place = place;
            Way = way;
            IsWrist = isWrist;
            SaidIn = Time.frameCount;
        }

        public void Follow() =>
            Share = Table ? Mathf.MoveTowards(Share, Time.frameCount - SaidIn <= 1 ? 1f : 0f, Time.deltaTime / TableFadeTime) : 0f;
    }

    private readonly AtTable _bat = new(), _ball = new();
    private readonly HandAxes[] _axes = new HandAxes[2]; // Left and right, looked up once.
    private readonly bool[] _hasAxes = new bool[2];
    private readonly float[] _nextAxes = new float[2];

    /// <summary>This friend's hand holds the handle of a bat. Say it every frame, before the arms are posed.</summary>
    /// <param name="table">What the rest is measured from.</param>
    /// <param name="wristWay">Forward is where the fingers point, up is where the palm looks.</param>
    public void HoldBat(Transform table, bool isLeft, Vector3 wrist, Quaternion wristWay) => _bat.Say(table, isLeft, wrist, wristWay, true);

    /// <summary>A ball lies in this friend's open hand. Say it every frame, before the arms are posed.</summary>
    /// <param name="palm">The middle of the palm. The hand stays turned the way it is.</param>
    public void HoldBall(Transform table, bool isLeft, Vector3 palm) => _ball.Say(table, isLeft, palm, Quaternion.identity, false);

    /// <summary>The same for a hand of which the wrist is known, as in a glove that is under a cue. It holds nothing.</summary>
    /// <param name="wristWay">As for the bat.</param>
    public void HoldWrist(Transform table, bool isLeft, Vector3 wrist, Quaternion wristWay) => _ball.Say(table, isLeft, wrist, wristWay, true);

    /// <summary>They hung up the bat. The hands go back to where they are by themselves.</summary>
    public void LetGoOfBat() => _bat.SaidIn = _ball.SaidIn = -100;

    private bool IsAtTable => _bat.Table && (_bat.Share > 0f || Time.frameCount - _bat.SaidIn <= 1) && Plugin.ShowOtherHands.Value;

    private void ApplyAtTable(IKSolverFullBodyBiped s)
    {
        _bat.Follow();
        _ball.Follow();
        Quaternion yaw = Quaternion.Euler(0f, _body.eulerAngles.y, 0f);
        Vector3 anchor = _body.position + yaw * new Vector3(0f, Plugin.HandOffsetUp.Value, Plugin.HandOffsetForward.Value);
        if (float.IsNaN(anchor.x) || float.IsInfinity(anchor.x))
        {
            return;
        }
        bool any = DriveAtTable(s, _left, anchor, yaw);
        any |= DriveAtTable(s, _right, anchor, yaw);
        if (any)
        {
            s.IKPositionWeight = 1f;
        }
        _left.Fingers?.Apply(_left.Driving);
        _right.Fingers?.Apply(_right.Driving);
    }

    private bool DriveAtTable(IKSolverFullBodyBiped s, Arm arm, Vector3 anchor, Quaternion yaw)
    {
        Vector3 position = anchor + yaw * arm.Position;
        Quaternion rotation = yaw * arm.Rotation;
        bool isLeft = arm.Side < 0f, hasBat = isLeft == _bat.IsLeft && _bat.Share > 0f;
        AtTable held = hasBat ? _bat : isLeft == _ball.IsLeft && _ball.Share > 0f ? _ball : null;
        bool isFree = arm.Effector.target == null || arm.Effector.target == arm.Target;
        if (held == null || !isFree || (held.IsWrist && !TryAxes(arm, isLeft)))
        {
            return Drive(s, arm, position, rotation, yaw);
        }
        bool isSent = arm.Weight > 0.001f && arm.HaveValid;
        Vector3 place = held.Table.TransformPoint(held.Place);
        if (held.IsWrist)
        {
            HandAxes axes = _axes[isLeft ? 0 : 1];
            Quaternion way = held.Table.rotation * held.Way * Quaternion.Inverse(Quaternion.LookRotation(axes.Fingers, axes.Palm));
            rotation = isSent ? Quaternion.Slerp(rotation, way, held.Share) : way;
            if (hasBat)
            {
                // Every frame anew, because the fingers they send open whenever they lift one off a button.
                arm.Fingers?.Follow(true, OwnHands.Closed, 1f);
            }
        }
        else
        {
            if (!isSent)
            {
                return Drive(s, arm, position, rotation, yaw); // Nobody knows how the hand is turned.
            }
            place -= rotation * arm.Palm;
        }
        position = isSent ? Vector3.Lerp(position, place, held.Share) : place;
        Lengthen(arm, position, held.Share);
        position = WithinReach(arm, position);

        IKConstraintBend bend = s.GetBendConstraint(arm.Limb);
        float weight = Mathf.Max(arm.Weight, held.Share);
        arm.Driving = true;
        arm.Target.SetPositionAndRotation(position, rotation);
        arm.Effector.target = arm.Target;
        arm.Effector.positionWeight = weight;
        arm.Effector.rotationWeight = weight;
        GuideElbow(arm, bend, position, yaw);
        bend.weight = Mathf.Max(bend.weight, 0.5f * held.Share); // Also for somebody whose hands aren't sent.
        arm.Chain.reach = 0f;
        return true;
    }

    private bool TryAxes(Arm arm, bool isLeft)
    {
        int side = isLeft ? 0 : 1;
        if (!_hasAxes[side] && Time.unscaledTime >= _nextAxes[side])
        {
            _nextAxes[side] = Time.unscaledTime + 1f; // Not in every picture: bones are looked for by their names.
            _hasAxes[side] = arm.Usable && HandAxes.Try(arm.Chain.nodes[2].transform, isLeft, out _axes[side]);
        }
        return _hasAxes[side];
    }
}
