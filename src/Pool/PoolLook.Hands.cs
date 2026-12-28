using System;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// My two hands at the pool table and the friend's: diver's gloves, as at the tennis table. Until their model is there, or
/// when something is wrong with it, mine are plain shapes and the friend's are those of his body.
/// </summary>
internal static partial class PoolLook
{
    private enum Glove { Bridge, Fist, Open, Closed, Points }

    private const int Gloves = 5;

    private static readonly HookGuard HandGuard = new("the free hand at the pool table"), GloveGuard = new("my gloves at the pool table"),
        FriendGuard = new("the friend's gloves at the pool table");
    private static readonly Mesh[] GloveShapes = new Mesh[2 * Gloves];

    private static Hand _bridgeHand, _cueHand;
    private static PoolGloves _mine, _his;
    private static RemoteVrHands _friendBody;
    private static Color _ownRing, _friendRing;
    private static Vector3 _fingers = Vector3.forward;
    private static int _friendFrame = -100;
    private static bool _isAtBall, _isHisAtBall;
    private static CueMessage _hisCue; // For which his gloves were drawn last, and his other hand then.
    private static V3 _hisBridge;
    private static bool _isHisNoted; // An onlooker has found out what the hands do, and they aren't drawn yet.
    private static CueMessage _notedCue;
    private static HandsMessage _notedHands;
    private static bool _hasNotedHands;
    private static V3? _notedBall;

    /// <summary>One plain glove.</summary>
    private sealed class Hand
    {
        private readonly GameObject _thing;
        private readonly MeshFilter _filter;
        private bool _isShown = true;

        public Hand(string name)
        {
            _thing = Made.Thing(name, _root);
            _filter = _thing.AddComponent<MeshFilter>();
            GlideMapGround.Plain(_thing.AddComponent<MeshRenderer>(), Made.Plain(PoolArt.LooseOrder, hides: true));
        }

        public void Show(bool isShown)
        {
            if (_isShown != isShown && _thing)
            {
                _isShown = isShown;
                _thing.SetActive(isShown);
            }
        }

        /// <param name="high">1, or less for a hand that lies flatter.</param>
        public void Put(Mesh shape, Vector3 at, Quaternion turn, float high)
        {
            if (!ReferenceEquals(_filter.sharedMesh, shape))
            {
                _filter.sharedMesh = shape;
            }
            Transform place = _thing.transform;
            place.localPosition = at;
            place.localRotation = turn;
            place.localScale = new Vector3(1f, high, 1f);
        }
    }

    private static void BuildHands()
    {
        _mine = new PoolGloves(_root);
        _his = new PoolGloves(_root);
        _ownRing = HallGlove.RingOf(null);
        _bridgeHand = new Hand("PoolBridgeHand");
        _cueHand = new Hand("PoolCueHand");
        _bridgeHand.Show(false);
        _cueHand.Show(false);
    }

    private static void ForgetHands()
    {
        _bridgeHand = _cueHand = null;
        _mine?.Remove();
        _his?.Remove();
        _mine = _his = null;
        _friendBody = null;
        _isHisNoted = false;
        Array.Clear(GloveShapes, 0, GloveShapes.Length);
    }

    // ---------- Mine ----------

    /// <summary>The fist round my cue, and what the other hand does.</summary>
    /// <param name="way">How the cue is turned.</param>
    private static void DrawOwnHands(in CueView view, Quaternion way, bool isLeft, bool isPressing, V3? held, MagnetNumbers magnet)
    {
        if (!PoolOwnHands.TryHide())
        {
            HideOwnHands();
            return;
        }
        bool isFree = TryFreeHand(isLeft, isPressing, out Glove pose, out Vector3 palm, out Quaternion turn);
        bool isBridge = !isPressing && held == null && view.HasArrived && view.State is CueState.InBothHands or CueState.Planted;
        _isAtBall = isFree && !isPressing && IsAtBall(held, palm, _isAtBall, magnet);
        bool isFist = false, isGlove = false;
        if (GloveGuard.On)
        {
            try
            {
                if (_mine.Begin(isLeft, view.Cue, _ownRing))
                {
                    isFist = _mine.Fist(_table, view.Tip, view.Grip, view.Way, CuePalm(isLeft, view.Way), view.Solid);
                    isGlove = DrawOwnOther(in view, isBridge, isFree, pose, palm, turn, held, magnet.IsCalm);
                }
                ShadeHand(_mine, 0);
            }
            catch (Exception e)
            {
                // Then the plain hands, and at once.
                GloveGuard.Failed(e);
                isFist = isGlove = false;
                _mine.Hide();
                Marks.HandShade(_table, 0, default, default, false);
            }
        }
        _cueHand.Show(!isFist);
        if (!isFist)
        {
            _cueHand.Put(ShapeOf(Glove.Fist, !isLeft), PoolAxes.ToUnity(view.Grip), way, 1f);
        }
        bool isPlain = !isGlove && (isBridge || isFree);
        _bridgeHand.Show(isPlain);
        if (isPlain && isBridge)
        {
            PutBridge(in view, isLeft);
        }
        else if (isPlain)
        {
            _bridgeHand.Put(ShapeOf(pose, isLeft), palm, turn, 1f);
        }
    }

    /// <summary>The glove that isn't on the cue.</summary>
    /// <returns>False when there is none to see.</returns>
    private static bool DrawOwnOther(in CueView view, bool isBridge, bool isFree, Glove pose, Vector3 palm, Quaternion turn, V3? held, bool isCalm)
    {
        if (isBridge)
        {
            // Until it stands, the hand is drawn where mine is: the cue lies through it there. A calm cue lies where the wrist
            // of the glove is mine, a strong one over my palm.
            return _mine.Bridge(_table, view.Tip, isCalm || view.IsDown || !isFree ? view.Bridge : PoolAxes.ToTable(palm), view.Way, view.IsDown);
        }
        if (isFree)
        {
            return _isAtBall ? _mine.Ball(_table, held.Value, turn * Vector3.forward) : _mine.Free(PoseOf(pose), palm, turn);
        }
        _mine.HideOtherHand();
        return false;
    }

    private static void ShadeHand(PoolGloves gloves, int who)
    {
        V3 palm = default, fingers = default;
        if (gloves.HasOtherHand)
        {
            gloves.Over(out palm, out fingers);
        }
        Marks.HandShade(_table, who, palm, fingers, gloves.HasOtherHand);
    }

    private static GlovePose PoseOf(Glove glove) => glove == Glove.Points ? GlovePose.Points : glove == Glove.Closed ? GlovePose.Closed : GlovePose.Open;

    /// <summary>A hand that carries a ball is drawn at the ball. When it is far away from it, it is only a hand.</summary>
    private static bool IsAtBall(V3? ball, Vector3 palm, bool isNow, MagnetNumbers magnet) =>
        ball is V3 at && (at - PoolAxes.ToTable(palm)).Len < (isNow ? magnet.BallTo : magnet.BallFrom);

    /// <summary>Where the palm of the hand with the cue looks: as my own does, or down onto the cue while it can't be seen.</summary>
    private static Vector3 CuePalm(bool isLeft, V3 way)
    {
        HallHands.Read(isLeft ? 0 : 1, out HallHands.Reading reading);
        return reading.IsSeen && HallStand.TryToTable(out ToTable table)
            ? PoolHandPlan.RealPalm(way, table.Direction(reading.Way * BatGrip.Palm(isLeft)), isLeft)
            : PoolHandPlan.HangingPalm(way, Vector3.zero, isLeft);
    }

    private static void HideOwnHands()
    {
        _bridgeHand.Show(false);
        _cueHand.Show(false);
        _mine.Hide();
        Marks.HandShade(_table, 0, default, default, false);
        _isAtBall = false;
    }

    private static void PutBridge(in CueView view, bool isLeft)
    {
        Vector3 along = PoolAxes.ToUnity(new V3(view.Way.x, view.Way.y, 0));
        if (along.sqrMagnitude < 1e-6f)
        {
            along = Vector3.right;
        }
        // On the frame the cue lies lower over the hand than on the cloth, so the hand is flatter there.
        float high = (float)(view.Bridge.z - PoolMarks.Ground(_table, view.Bridge.x, view.Bridge.y));
        _bridgeHand.Put(ShapeOf(Glove.Bridge, isLeft), PoolAxes.ToUnity(view.Bridge), Quaternion.LookRotation(along, Vector3.up),
            view.State == CueState.Planted ? PoolLookSums.Flatter(high) : 1f);
    }

    // The hand that isn't on the cue: where its controller is, or at least where it presses.
    private static bool TryFreeHand(bool isLeft, bool isPressing, out Glove pose, out Vector3 palm, out Quaternion turn)
    {
        bool isRight = isLeft;
        pose = Glove.Open;
        palm = Vector3.zero;
        turn = Quaternion.identity;
        if (!HandGuard.On)
        {
            return false;
        }
        try
        {
            int hand = isLeft ? 1 : 0;
            HallHands.Read(hand, out HallHands.Reading reading);
            if (!reading.IsSeen || !HallStand.TryToTable(out ToTable table))
            {
                return false;
            }
            HallHands.Fist(hand, out _, out _, out Vector3 middle, out Vector3 finger);
            Vector3 up = table.Direction(reading.Way * BatGrip.Palm(!isRight));
            palm = table.Point(reading.Place + reading.Way * middle);
            Vector3 tip = isPressing ? PoolHands.PressPoint : table.Point(reading.Place + reading.Way * finger);
            _fingers = TennisLook.Fingers(up, tip - palm, isRight, _fingers);
            turn = Quaternion.LookRotation(_fingers, up);
            pose = isPressing ? Glove.Points : reading.Grip ? Glove.Closed : Glove.Open;
            if (isPressing)
            {
                // What presses a button is a point. The finger that is seen has to end right there.
                palm = tip - turn * HallGlove.Mirrored(HallGlove.PointTip, !isRight);
            }
            return true;
        }
        catch (Exception e)
        {
            HandGuard.Failed(e);
            return false;
        }
    }

    private static Mesh ShapeOf(Glove glove, bool isRight)
    {
        int index = (int)glove + (isRight ? 0 : Gloves);
        if (!GloveShapes[index])
        {
            TennisShape made = glove switch
            {
                Glove.Bridge => TennisShapes.Bridge(),
                Glove.Fist => TennisShapes.CueFist(),
                Glove.Open => TennisShapes.Glove(TennisShapes.Grip.Open),
                Glove.Closed => TennisShapes.Glove(TennisShapes.Grip.Closed),
                _ => TennisShapes.Glove(TennisShapes.Grip.Points),
            };
            var shape = new TennisShape();
            shape.Add(made, isMirrored: isRight == (glove == Glove.Fist)); // The fist is made as a left one, the others as right ones.
            GloveShapes[index] = Made.Keep(shape.ToMesh("HundoBuddyPoolGlove" + glove));
        }
        return GloveShapes[index];
    }

    // ---------- The friend's ----------

    /// <summary>Before his body is posed: whose hands they are, and in which colour.</summary>
    /// <param name="body">Null: nothing of his hands has come yet.</param>
    internal static void MeetFriend(RemoteVrHands body)
    {
        if (!ReferenceEquals(body, _friendBody))
        {
            _friendBody = body;
            _friendRing = body ? body.RingColour : HallGlove.UsualRing;
        }
    }

    /// <summary>
    /// Where the wrist in one of his gloves is, so that the arm of his body ends there. False when that hand has none, or when
    /// it does nothing: then its glove is on the wrist of his body, and not the other way round.
    /// </summary>
    /// <param name="cue">In this picture, as the hands. His gloves are still where they were in the last one, and go along with it.</param>
    internal static bool TryFriendWrist(bool isCueHand, in CueMessage cue, in HandsMessage hands, out Vector3 wrist, out Quaternion way)
    {
        wrist = Vector3.zero;
        way = Quaternion.identity;
        if (_his == null || !(isCueHand ? _his.HasCueHand : _his.HasOtherHand && _his.IsOtherBusy))
        {
            return false;
        }
        wrist = _his.Wrist(isCueHand);
        way = _his.WristWay(isCueHand);
        if (isCueHand)
        {
            PoolFriendSums.Follow(_hisCue, cue, ref wrist, ref way);
        }
        else
        {
            wrist += PoolAxes.ToUnity(hands.Bridge - _hisBridge);
        }
        return true;
    }

    /// <summary>The friend's two hands, right after his cue. The hands of his body aren't drawn meanwhile.</summary>
    /// <param name="ball">The ball that he carries, or null.</param>
    public static void FriendsHands(in CueMessage cue, in HandsMessage hands, bool hasHands, V3? ball)
    {
        if (!MayDraw || !FriendGuard.On)
        {
            return;
        }
        try
        {
            if (!_his.Begin(cue.IsLeft, cue.Cue, _friendRing))
            {
                return;
            }
            _friendFrame = Time.frameCount;
            (_hisCue, _hisBridge) = (cue, hands.Bridge);
            V3 grip = V3.Add(cue.Tip, cue.Way, -cue.Fist);
            Vector3 fist = PoolAxes.ToUnity(grip), toBody = hasHands ? PoolAxes.ToUnity(hands.Eyes) - fist : Vector3.zero;
            _his.Fist(_table, cue.Tip, grip, cue.Way, PoolHandPlan.HangingPalm(cue.Way, toBody, cue.IsLeft), SolidOf(cue));
            DrawFriendsOther(in cue, in hands, hasHands, ball);
            ShadeHand(_his, 1);
            if (_friendBody)
            {
                Dress(cue.IsLeft, _his.HasCueHand);
                Dress(!cue.IsLeft, _his.HasOtherHand);
            }
        }
        catch (Exception e)
        {
            HideFriendsHands();
            FriendGuard.Failed(e);
        }
    }

    /// <summary>
    /// The same for an onlooker, who knows it long before the picture is made. The gloves come on when the arms of his body
    /// have been posed, as they do for whoever plays: otherwise they are always one picture behind them.
    /// </summary>
    public static void NoteFriendsHands(in CueMessage cue, in HandsMessage hands, bool hasHands, V3? ball)
    {
        _isHisNoted = true;
        (_notedCue, _notedHands, _hasNotedHands, _notedBall) = (cue, hands, hasHands, ball);
    }

    private static void DrawNotedHands()
    {
        if (_isHisNoted)
        {
            _isHisNoted = false;
            FriendsHands(_notedCue, _notedHands, _hasNotedHands, _notedBall);
        }
    }

    private static void Dress(bool isLeft, bool hasGlove)
    {
        if (hasGlove)
        {
            _friendBody.WearGlove(isLeft);
        }
    }

    private static void DrawFriendsOther(in CueMessage cue, in HandsMessage hands, bool hasHands, V3? ball)
    {
        bool stands = cue.State == CueState.Planted;
        if (hasHands && (stands || cue.State == CueState.InBothHands))
        {
            _isHisAtBall = false;
            _his.Bridge(_table, cue.Tip, hands.Bridge, cue.Way, stands);
            return;
        }
        bool isKnown = TryFriendsBody(!cue.IsLeft, out Vector3 wrist, out Quaternion way);
        _isHisAtBall = hasHands && IsAtBall(ball, PoolAxes.ToUnity(hands.Bridge), _isHisAtBall, MagnetNumbers.Strong);
        if (_isHisAtBall)
        {
            Vector3 fingers = PoolAxes.ToUnity(hands.Bridge - hands.Eyes); // Away from him, when nothing better is known.
            _his.Ball(_table, ball.Value, isKnown ? way * Vector3.forward : fingers);
        }
        else if (isKnown)
        {
            _his.FreeOnWrist(ball != null || _friendBody.IsFist(!cue.IsLeft) ? GlovePose.Closed : GlovePose.Open, wrist, way);
        }
        else
        {
            _his.HideOtherHand();
        }
    }

    // Where a wrist of his body is, in the axes of PoolRoot: y out of the palm, z along the fingers.
    private static bool TryFriendsBody(bool isLeft, out Vector3 wrist, out Quaternion way)
    {
        wrist = Vector3.zero;
        way = Quaternion.identity;
        if (!_friendBody || !_friendBody.TryWrist(isLeft, out wrist, out way))
        {
            return false;
        }
        wrist = _root.InverseTransformPoint(wrist);
        way = Quaternion.Inverse(_root.rotation) * way;
        return true;
    }

    private static void HideFriendsHands()
    {
        _his?.Hide();
        Marks.HandShade(_table, 1, default, default, false);
        _isHisAtBall = false;
    }

    // Whoever isn't drawn any more must not leave his hands in the air.
    private static void TidyHands()
    {
        if (Time.frameCount - _friendFrame > 2)
        {
            HideFriendsHands();
        }
    }
}
