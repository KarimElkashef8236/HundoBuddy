using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// Two diver's gloves at the pool table, mine or a friend's. One is round the cue. The other one is under it, carries a ball,
/// or does nothing. Every call says false when there is no glove to see: then something simpler has to do.
/// </summary>
internal sealed class PoolGloves
{
    private readonly HallGlove _cueHand, _otherHand;
    private PoolHandPlan _cue, _other;
    private Color _ring = HallGlove.UsualRing;
    private bool _isLeft; // The hand with the cue.

    public PoolGloves(Transform root)
    {
        _cueHand = new HallGlove(root, PoolArt.LooseOrder, followsLamps: true);
        _otherHand = new HallGlove(root, PoolArt.LooseOrder, followsLamps: true);
        HallGlove.Want();
    }

    /// <summary>Which of them are seen.</summary>
    public bool HasCueHand { get; private set; }
    public bool HasOtherHand { get; private set; }

    /// <summary>The other hand is at the cue or at a ball.</summary>
    public bool IsOtherBusy => _other?.Does is PoolHandPlan.Task.Bridge or PoolHandPlan.Task.Under or PoolHandPlan.Task.Ball;

    /// <summary>Of the hand with the cue, or of the other one: where its wrist is drawn, in the axes of PoolRoot.</summary>
    public Vector3 Wrist(bool isCueHand) => isCueHand ? _cueHand.Wrist : _otherHand.Wrist;

    /// <summary>y out of the palm, z along the fingers.</summary>
    public Quaternion WristWay(bool isCueHand) => isCueHand ? _cueHand.WristWay : _otherHand.WristWay;

    /// <summary>The middle of the other hand and of its fingers, in the axes of the table. For its shadow.</summary>
    public void Over(out V3 palm, out V3 fingers)
    {
        Quaternion way = _otherHand.WristWay;
        palm = PoolAxes.ToTable(_otherHand.Wrist + way * new Vector3(0f, 0f, 0.07f));
        fingers = PoolAxes.ToTable(_otherHand.Wrist + way * new Vector3(0f, 0.01f, 0.14f));
    }

    /// <summary>Before the others, in each picture.</summary>
    /// <param name="isLeft">Which hand has the cue.</param>
    /// <param name="cue">And which cue.</param>
    /// <returns>False while there are no gloves.</returns>
    public bool Begin(bool isLeft, CueKind cue, Color ring)
    {
        if (PoolArt.Light == null || HallGlove.Skins == null)
        {
            Hide();
            return false;
        }
        _cue ??= new PoolHandPlan(HallGlove.Skins);
        _other ??= new PoolHandPlan(HallGlove.Skins);
        if (_isLeft != isLeft)
        {
            _cue.Forget();
            _other.Forget();
        }
        _isLeft = isLeft;
        _cue.Cue = _other.Cue = cue;
        _ring = ring;
        return true;
    }

    /// <param name="solid">As CueView.Solid: while its controller is lost the hand is darker, as at the tennis table.</param>
    public bool Fist(TablePlan table, V3 tip, V3 grip, V3 way, Vector3 palm, double solid)
    {
        _cue.Fist(table, tip, grip, way, palm, _isLeft, Time.unscaledDeltaTime);
        return HasCueHand = Show(_cueHand, _cue, _isLeft, TennisLook.Lit(solid));
    }

    public bool Bridge(TablePlan table, V3 tip, V3 bridge, V3 way, bool stands)
    {
        _other.Bridge(table, tip, bridge, way, !_isLeft, stands, Time.unscaledDeltaTime);
        return ShowOther();
    }

    public bool Ball(TablePlan table, V3 ball, Vector3 fingers)
    {
        _other.Ball(table, ball, fingers, !_isLeft);
        return ShowOther();
    }

    /// <param name="palm">The middle of the palm.</param>
    public bool Free(GlovePose pose, Vector3 palm, Quaternion way)
    {
        _other.Free(pose, palm, way);
        return ShowOther();
    }

    /// <param name="wrist">The joint of the wrist.</param>
    public bool FreeOnWrist(GlovePose pose, Vector3 wrist, Quaternion way)
    {
        _other.Free(pose, wrist, way);
        return HasOtherHand = _otherHand.ShowOnWrist(_other.Mix, (int)_other.Does, !_isLeft, wrist, way, PoolArt.Light, _ring, Time.unscaledDeltaTime);
    }

    private bool ShowOther() => HasOtherHand = Show(_otherHand, _other, !_isLeft);

    private bool Show(HallGlove glove, PoolHandPlan plan, bool isLeft, float lit = 1f) =>
        glove.Show(plan.Mix, (int)plan.Does, isLeft, plan.At, plan.Way, PoolArt.Light, _ring, Time.unscaledDeltaTime, lit);

    public void HideCueHand()
    {
        _cueHand.Hide();
        _cue?.Forget();
        HasCueHand = false;
    }

    public void HideOtherHand()
    {
        _otherHand.Hide();
        _other?.Forget();
        HasOtherHand = false;
    }

    public void Hide()
    {
        HideCueHand();
        HideOtherHand();
    }

    /// <summary>For good.</summary>
    public void Remove()
    {
        Hide();
        _cueHand.Remove();
        _otherHand.Remove();
    }
}
