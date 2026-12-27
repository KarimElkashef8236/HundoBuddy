using System;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// What one hand does at the pool table, for HallGlove: which pose, or what between two of them, where its zero is and how
/// it is turned. In the axes of PoolRoot. Plain numbers.
/// </summary>
internal sealed class PoolHandPlan
{
    /// <summary>When a hand goes from one of these to another one, it glides there.</summary>
    internal enum Task { Fist, Bridge, Under, Ball, Free, Closed, Points }

    // How fast the fist follows a hand that turns about the cue, each second. And from which steepness on the arm of a friend,
    // of whom only the cue is known, comes from his body instead of from above: a cue that stands upright is held in front.
    private static float _turns = 14f, _hangsTo = 0.55f, _frontFrom = 0.9f;

    private static readonly Vector3 Down = Vector3.down;

    public readonly GloveMix Mix = new();

    private readonly PoolBridge _bridge;
    private Vector3 _side; // Across the cue, where x of the fist is.
    private bool _hasSide;

    public PoolHandPlan(GloveSkins skins) => _bridge = new PoolBridge(skins);

    /// <summary>What it holds.</summary>
    public CueKind Cue { get; set; }

    public Task Does { get; private set; }
    public Vector3 At { get; private set; }
    public Quaternion Way { get; private set; } = Quaternion.identity;

    // ---------- The fist round the cue ----------

    /// <summary>The hand that has the cue.</summary>
    /// <param name="grip">Where, on the middle of the cue.</param>
    /// <param name="way">Along the cue towards its tip.</param>
    /// <param name="palm">Where its palm looks. Zero: nobody knows, see <see cref="HangingPalm"/>.</param>
    public void Fist(TablePlan table, V3 tip, V3 grip, V3 way, Vector3 palm, bool isLeft, float seconds)
    {
        Does = Task.Fist;
        PoolBridge.Fist(Mix, PoolLookSums.CueHalf(table, Cue, (tip - grip).Len));
        Vector3 back = -PoolAxes.ToUnity(way);
        back = back.sqrMagnitude > 1e-6f ? back.normalized : Vector3.forward;
        Vector3 wished = isLeft ? -palm : palm;
        wished -= back * Vector3.Dot(back, wished);
        Vector3 last = _side - back * Vector3.Dot(back, _side);
        if (!_hasSide || last.sqrMagnitude < 0.01f)
        {
            last = wished.sqrMagnitude > 0.01f ? wished : Across(back);
        }
        last = last.normalized;
        if (wished.sqrMagnitude > 0.04f) // Or else the palm looks along the cue, and that says nothing.
        {
            // Bit by bit: near the upright cue a small movement of it would turn the whole hand.
            float share = _hasSide ? 1f - (float)Math.Exp(-_turns * Mathf.Clamp(seconds, 0f, 0.1f)) : 1f;
            wished = wished.normalized;
            Vector3 aim = Vector3.Dot(last, wished) < -0.95f ? Vector3.Cross(back, last) : wished;
            last = (last + (aim - last) * share).normalized;
        }
        _side = last;
        _hasSide = true;
        Way = BatGrip.Facing(Vector3.Cross(back, last), back);
        At = PoolAxes.ToUnity(grip);
    }

    /// <summary>The next hand isn't the same one as before.</summary>
    public void Forget()
    {
        _hasSide = false;
        _bridge.Forget();
    }

    /// <summary>Where the palm looks when the arm hangs down onto the cue from above, or comes from the body when the cue stands upright.</summary>
    /// <param name="toBody">From the hand to the middle of the player.</param>
    public static Vector3 HangingPalm(V3 way, Vector3 toBody, bool isLeft)
    {
        Vector3 back = -PoolAxes.ToUnity(way);
        toBody.y = 0f;
        float front = toBody.sqrMagnitude < 0.0025f ? 0f : Mathf.Clamp01((Math.Abs(back.y) - _hangsTo) / (_frontFrom - _hangsTo));
        Vector3 arm = Vector3.up * (1f - front) + (front > 0f ? toBody.normalized * front : Vector3.zero);
        return Vector3.Cross(arm, back) * (isLeft ? -1f : 1f);
    }

    /// <summary>For my own hand, of which it is known where its palm looks: a hand that is closed round a cue doesn't press its palm flat onto it.</summary>
    public static Vector3 RealPalm(V3 way, Vector3 palm, bool isLeft)
    {
        Vector3 back = -PoolAxes.ToUnity(way);
        return palm * PalmCos + Vector3.Cross(back, palm) * (isLeft ? PalmSin : -PalmSin);
    }

    // In the model of the fist the palm of the wrist is turned by 25 degrees about the cue.
    private const float PalmCos = 0.906f, PalmSin = 0.423f;

    private static Vector3 Across(Vector3 back)
    {
        Vector3 across = Vector3.Cross(Vector3.up, back);
        return across.sqrMagnitude > 0.01f ? across : Vector3.right;
    }

    // ---------- The other hand ----------

    /// <summary>The hand under the cue.</summary>
    /// <param name="bridge">Where the bridge stands, on the middle of the cue. Or else where the palm is.</param>
    /// <param name="stands">It is planted. Or else the cue only lies through the hand.</param>
    public void Bridge(TablePlan table, V3 tip, V3 bridge, V3 way, bool isLeft, bool stands, float seconds)
    {
        Task does = stands ? Task.Bridge : Task.Under;
        if (Does != does)
        {
            _bridge.Forget();
        }
        Does = does;
        double behind = V3.Dot(tip - bridge, way);
        if (!stands)
        {
            bridge = V3.Add(tip, way, -Math.Max(0.02, Math.Min(table.LengthOf(Cue) - 0.05, behind)));
        }
        _bridge.Step(table, Cue, bridge, way, (float)behind, isLeft, stands, seconds);
        Mix.Take(_bridge.Mix);
        At = _bridge.At;
        Way = _bridge.Way;
    }

    /// <summary>The hand that carries a ball over the cloth, from above, with the fingers round it.</summary>
    /// <param name="ball">The middle of the ball.</param>
    /// <param name="fingers">Where the fingers point, more or less.</param>
    public void Ball(TablePlan table, V3 ball, Vector3 fingers, bool isLeft)
    {
        Does = Task.Ball;
        float radius = (float)table.Radius, big = Mathf.Clamp01((radius - 0.025f) / 0.005f);
        Vector3 middle = PoolAxes.ToUnity(ball), ahead = fingers;
        ahead.y = 0f;
        ahead = ahead.sqrMagnitude > 0.01f ? ahead.normalized : Vector3.right;
        // With the frame behind it the wrist is higher, and the fingers don't reach so far round the ball.
        Vector3 wrist = middle - ahead * 0.12f;
        double inside = Math.Min(0.5 * table.Length - Math.Abs(wrist.x), 0.5 * table.Width - Math.Abs(wrist.z));
        float high = Mathf.Clamp01((float)(0.06 - inside) / 0.06f) * 0.22f;
        float closed = Mathf.Lerp(0.30f, 0.50f, big) - 1.1f * high;
        Mix.Clear().Add(GlovePose.Open, 1f - closed).Add(GlovePose.Closed, closed);
        float level = (float)Math.Sqrt(1f - high * high);
        Way = BatGrip.Facing(Down * level - ahead * high, ahead * level + Down * high);
        At = middle - Way * HallGlove.Mirrored(new Vector3(Mathf.Lerp(0.006f, 0f, big), radius - 0.0035f, Mathf.Lerp(0.015f, 0.008f, big)), isLeft);
    }

    /// <summary>A hand that has nothing to do with the cue.</summary>
    /// <param name="pose">Open, Closed or Points.</param>
    /// <param name="palm">The middle of its palm. Way: y out of it, z along the fingers.</param>
    public void Free(GlovePose pose, Vector3 palm, Quaternion way)
    {
        Does = pose == GlovePose.Points ? Task.Points : pose == GlovePose.Closed ? Task.Closed : Task.Free;
        Mix.Only(pose);
        At = palm;
        Way = way;
    }
}
