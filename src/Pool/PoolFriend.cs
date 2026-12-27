using System;
using System.Collections.Generic;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// The friend at the table: his avatar's hands on his cue and its back bent as his is, a thin ring where his head is when no
/// body can show that, and nobody of us in the way of the one who aims. That his body stands beside the table and not in it is seen to by his own
/// PC, which only ever sends such places: PoolStandPlan.ToSend.
/// </summary>
internal static class PoolFriend
{
    private static readonly HookGuard Guard = new("your friend at the pool table");
    private static readonly TennisHidden Hidden = new();
    private static readonly List<Transform> Nobody = new();

    private static ushort _player;
    private static bool _isHolding, _isHidden, _hasEyes, _isDown, _isBowing;
    private static GameObject _body, _hiddenBody;
    private static ushort _bodyOf;
    private static float _askedAt = -100f;
    private static Vector3 _eyes;

    /// <summary>Before the avatars are posed.</summary>
    /// <param name="isCueDrawn">Not while the computer's cue is drawn instead of his. Then his arms just follow his controllers.</param>
    public static void Pose(ushort player, Transform root, TablePlan table, in CueMessage cue, in HandsMessage hands, bool hasHands, bool isCueDrawn = true)
    {
        if (!Guard.On || !root)
        {
            return;
        }
        try
        {
            if (_isHolding && _player != player)
            {
                LetGo();
            }
            _player = player;
            _isHolding = true;
            _hasEyes = hasHands;
            _isDown = hasHands && hands.IsDown;
            _eyes = hasHands ? PoolAxes.ToUnity(hands.Eyes) : default;
            bool isDrawn = HandSync.DrawnHands.TryGetValue(player, out RemoteVrHands drawn) && drawn;
            PoolLook.MeetFriend(isDrawn ? drawn : null);
            if (isDrawn && hasHands)
            {
                drawn.BowTo(root, _eyes);
            }
            _isBowing = isDrawn && hasHands && drawn.IsBowing;
            if (!isDrawn || !isCueDrawn)
            {
                return; // He plays on a monitor, nothing of his hands has come yet, or there is nothing in them.
            }
            // The arms end where his gloves are seen. Without gloves his own hands hold the cue.
            if (!PoolLook.TryFriendWrist(true, cue, hands, out Vector3 wrist, out Quaternion way))
            {
                PoolFriendSums.Wrist(cue, out wrist, out Vector3 fingers, out Vector3 palm);
                way = Quaternion.LookRotation(fingers, palm);
            }
            drawn.HoldBat(root, cue.IsLeft, wrist, way);
            if (hasHands && PoolLook.TryFriendWrist(false, cue, hands, out wrist, out way))
            {
                drawn.HoldWrist(root, !cue.IsLeft, wrist, way);
            }
            else if (hasHands)
            {
                drawn.HoldBall(root, !cue.IsLeft, PoolFriendSums.Palm(cue, hands));
            }
        }
        catch (Exception e)
        {
            LetGo();
            Guard.Failed(e);
        }
    }

    /// <summary>While I aim: whoever stands over the table or within 0.6 m of my line isn't drawn, only his ring.</summary>
    public static void ClearLine(ushort player, bool isAiming, V3 from, V3 to)
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            GameObject body = BodyOf(player);
            bool isInTheWay = false;
            Transform root = PoolLook.Root;
            if (isAiming && body && root)
            {
                Vector3 at = root.InverseTransformPoint(body.transform.position);
                isInTheWay = PoolFriendSums.IsInTheWay(PoolAxes.ToTable(at), from, to, _isHidden)
                    || (_isBowing && PoolFriendSums.IsInTheWay(PoolAxes.ToTable(_eyes), from, to, _isHidden)); // He bends over the table.
            }
            if (isInTheWay != _isHidden || _isHidden && !ReferenceEquals(body, _hiddenBody))
            {
                Hidden.Give();
                _isHidden = isInTheWay;
                _hiddenBody = body;
                if (isInTheWay)
                {
                    Hidden.Take(body, Nobody, alsoCanvases: true);
                }
            }
            PoolLook.HeadRing(_eyes, _hasEyes && (_isHidden || (_isDown && !_isBowing)));
        }
        catch (Exception e)
        {
            LetGo();
            Guard.Failed(e);
        }
    }

    // Asked twice a second: Nitrox can only be asked the slow way.
    private static GameObject BodyOf(ushort player)
    {
        float now = Time.unscaledTime;
        if (_bodyOf != player || now - _askedAt > 0.5f || now < _askedAt)
        {
            _bodyOf = player;
            _askedAt = now;
            _body = NitroxBridge.BodyOf(NitroxBridge.FindRemote(player));
        }
        return _body;
    }

    /// <summary>His hands and his body are his own again.</summary>
    public static void LetGo()
    {
        if (_isHolding && HandSync.DrawnHands.TryGetValue(_player, out RemoteVrHands drawn) && drawn)
        {
            drawn.LetGoOfBat();
        }
        _isHolding = _hasEyes = _isDown = _isBowing = false;
        Hidden.Give();
        _isHidden = false;
        _hiddenBody = null;
        PoolLook.HeadRing(default, false);
    }
}

/// <summary>Where the friend's hand is on his cue, and whether he stands in my way. Plain numbers.</summary>
internal static class PoolFriendSums
{
    // Metres from the wrist to the cue: along the fingers, and out of the palm. As with the bat.
    private static float _toKnuckles = 0.07f, _behindCue = 0.022f;
    private static float _behindBridge = 0.05f, _belowBridge = 0.028f;

    // How near to my line somebody disturbs, and how much further he has to go until he is drawn again.
    private static double _near = 0.6, _again = 0.2, _behindBall = 1.5;

    /// <summary>The hand hangs down on the cue from above, with its palm on the outer side: the right one on the right.</summary>
    /// <param name="fingers">Where they point, and where the palm looks. In the axes of the root, one long.</param>
    public static void Wrist(in CueMessage cue, out Vector3 wrist, out Vector3 fingers, out Vector3 palm)
    {
        Vector3 way = PoolAxes.ToUnity(cue.Way).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, way);
        right = right.sqrMagnitude < 1e-6f ? Vector3.right : right.normalized;
        fingers = -Vector3.Cross(way, right).normalized;
        palm = cue.IsLeft ? right : -right;
        Vector3 fist = PoolAxes.ToUnity(V3.Add(cue.Tip, cue.Way, -cue.Fist));
        wrist = fist - fingers * _toKnuckles - palm * _behindCue;
    }

    /// <summary>
    /// A wrist that was at his cue in the last picture, for the cue of this one. His arm is posed before his glove is drawn,
    /// and while he carries his cue quickly the cuff would come off it.
    /// </summary>
    public static void Follow(in CueMessage from, in CueMessage to, ref Vector3 wrist, ref Quaternion way)
    {
        Vector3 before = PoolAxes.ToUnity(V3.Add(from.Tip, from.Way, -from.Fist)), now = PoolAxes.ToUnity(V3.Add(to.Tip, to.Way, -to.Fist));
        Vector3 one = PoolAxes.ToUnity(from.Way).normalized, other = PoolAxes.ToUnity(to.Way).normalized, axis = Vector3.Cross(one, other);
        Quaternion turn = GloveMotion.Unit(axis.x, axis.y, axis.z, 1f + Vector3.Dot(one, other));
        wrist = now + turn * (wrist - before);
        way = turn * way;
    }

    /// <summary>The middle of his other palm: below and behind the place where the cue lies on it, or below the cue ball.</summary>
    public static Vector3 Palm(in CueMessage cue, in HandsMessage hands)
    {
        Vector3 bridge = PoolAxes.ToUnity(hands.Bridge);
        if (hands.HoldsBall || cue.State is not (CueState.Planted or CueState.OnRest))
        {
            return bridge; // Only a bridge that stands is told by the place of the cue.
        }
        Vector3 way = PoolAxes.ToUnity(cue.Way);
        way.y = 0f;
        return bridge - (way.sqrMagnitude > 1e-6f ? way.normalized : Vector3.zero) * _behindBridge + Vector3.down * _belowBridge;
    }

    /// <summary>
    /// Whether somebody stands within 0.6 m of the line from behind my cue ball to where I aim. Whoever is hidden already
    /// has to go a little further away, or he would flicker at the edge of it.
    /// </summary>
    public static bool IsInTheWay(V3 at, V3 from, V3 to, bool isHidden)
    {
        double x = to.x - from.x, y = to.y - from.y, length = Math.Sqrt(x * x + y * y);
        if (length < 1e-6)
        {
            return false;
        }
        x /= length;
        y /= length;
        double along = (at.x - from.x) * x + (at.y - from.y) * y;
        along = Math.Max(-_behindBall, Math.Min(length, along));
        double offX = at.x - from.x - along * x, offY = at.y - from.y - along * y, near = _near + (isHidden ? _again : 0);
        return offX * offX + offY * offY < near * near;
    }
}
