using System;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// Your bat and your gloves. The game's own two hands are hidden while you play: they are drawn from the picture before,
/// so the bat would slip about in them.
///
/// Bats and gloves are models. Until those are ready, and when something is wrong with them, the plain shapes are drawn.
/// </summary>
internal static partial class TennisLook
{
    private const int LastsFor = 2; // Frames that a drawn hand holds.
    private const int Kinds = 5, Grips = 3;
    private const int HandsOrder = 3000;

    private static readonly HookGuard HandGuard = new("hiding your own hands at the tennis table");

    private static readonly Mesh[] Bats = new Mesh[Kinds * Kinds], OwnBats = new Mesh[4 * Kinds * Kinds], Gloves = new Mesh[2 * Grips];

    private static TennisPiece _ownBat, _friendBat, _glove;
    private static HallBat _ownModel, _friendModel;
    private static HallGlove _batHand, _freeHand;
    private static Color _ownRing;

    // The ball that lies still somewhere, and how far the free hand has gone from open to flat.
    private static Vector3? _lyingBall;
    private static float _flat;

    // The flat hand comes this much closer to the ball than the open one, in metres. And how often a second it gets there.
    private static float _flatIsHigher = 0.0158f, _flattens = 8f, _isInHand = 0.03f;

    // So much of the light is left on a modelled bat that is lost, and on its glove. The plain ones get half clear instead.
    private static float _lost = 0.35f;
    private static int _ownFrame = -100;
    private static Vector3 _fingers = Vector3.forward;

    // The two hands of your body, and how big they were before.
    private static Transform _leftHand, _rightHand;
    private static Vector3 _leftSize, _rightSize;
    private static bool _areHidden;

    /// <summary>Queues the hook, after those of the other hands, which have the same one. On a monitor there are none.</summary>
    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Submersed, "SubmersedVR.VRHands", "LateUpdate", typeof(TennisLook), postfix: nameof(LateUpdate_Postfix), priority: 100);
        }
    }

    private static void BuildHands()
    {
        _ownBat = new TennisPiece(Made, "OwnBat", _root, null, Made.Plain(HandsOrder, hides: true));
        _friendBat = new TennisPiece(Made, "FriendBat", _root, null, Made.Plain(HandsOrder, hides: true));
        _glove = new TennisPiece(Made, "Glove", _root, null, Made.Plain(HandsOrder, hides: true));
        _ownModel = new HallBat(_root, HandsOrder);
        _friendModel = new HallBat(_root, HandsOrder);
        _batHand = new HallGlove(_root, HandsOrder);
        _freeHand = new HallGlove(_root, HandsOrder);
        _ownRing = HallGlove.RingOf(null);
        BuildOthers();
        HideHands();
    }

    private static void HideHands()
    {
        HideOwn();
        _friendBat?.Show(false);
        _friendModel?.Hide();
        HideOthers();
    }

    private static void HideOwn()
    {
        _ownBat?.Show(false);
        _glove?.Show(false);
        _ownModel?.Hide();
        _batHand?.Hide();
        _freeHand?.Hide();
    }

    private static void ForgetHands()
    {
        _ownModel?.Remove();
        _friendModel?.Remove();
        _batHand?.Remove();
        _freeHand?.Remove();
        ForgetOthers();
        _ownBat = _friendBat = _glove = null;
        _ownModel = _friendModel = null;
        _batHand = _freeHand = null;
        Array.Clear(Bats, 0, Bats.Length);
        Array.Clear(OwnBats, 0, OwnBats.Length);
        Array.Clear(Gloves, 0, Gloves.Length);
        _ownFrame = -100;
    }

    private static void DrawBat(in Picture picture, Rubbers bat, bool isLeft, bool isPen)
    {
        Vector3 at = TennisAxes.ToTable(picture.MyBat.Place);
        Quaternion way = TennisAxes.ToTable(picture.MyBat.Way);
        HallLight light = HallRoom.Light;
        _lyingBall = picture.HasBall && picture.IsBallHeld ? TennisAxes.ToTable(picture.Ball) : (Vector3?)null;
        float lit = Lit(picture.MyBatSolid);
        bool isHand = _batHand.Show(isPen ? GlovePose.Pen : GlovePose.Bat, isLeft, at, way, light, _ownRing, lit: lit);
        bool isModel = isHand && _ownModel.Show(bat, at, way, light, lit);
        if (!isHand)
        {
            _batHand.Hide();
        }
        if (!isModel)
        {
            _ownModel.Hide();
            _ownBat.Take(isHand ? PlainBat(bat) : OwnBat(bat, isLeft, isPen));
            _ownBat.Paint(new Color(1f, 1f, 1f, Mathf.Clamp01((float)picture.MyBatSolid)));
            _ownBat.Put(at, way);
        }
        _ownBat.Show(!isModel);
    }

    /// <summary>How much light falls on a modelled bat that is this solid.</summary>
    /// <param name="solid">As Picture.MyBatSolid.</param>
    internal static float Lit(double solid) => Mathf.Lerp(_lost, 1f, Mathf.InverseLerp(0.5f, 1f, (float)solid));

    /// <param name="isLeft">Which hand has the bat, so the glove is the other one.</param>
    private static void DrawGlove(in FreeHand hand, bool isLeft, bool isFingerOut)
    {
        if (!hand.IsTracked)
        {
            _glove.Show(false);
            _freeHand.Hide();
            return;
        }
        Vector3 palm = TennisAxes.ToTable(hand.Palm), up = TennisAxes.ToTable(hand.Up);
        bool knowsTip = !TennisHands.DoesBatPress;
        Vector3 tip = knowsTip ? TennisHands.PressPoint : palm + _fingers;
        _fingers = Fingers(up, tip - palm, isLeft, _fingers);
        Quaternion turn = Quaternion.LookRotation(_fingers, up);
        GlovePose pose = isFingerOut && knowsTip ? GlovePose.Points : hand.IsClosed ? GlovePose.Closed
            : IsInHand(_lyingBall, palm, up) ? GlovePose.Palm : GlovePose.Open;
        if (pose == GlovePose.Points)
        {
            // What presses a button is a point. The finger that is seen has to end right there.
            palm = tip - turn * HallGlove.Mirrored(HallGlove.PointTip, !isLeft);
        }
        _flat = Mathf.MoveTowards(_flat, pose == GlovePose.Palm ? 1f : 0f, _flattens * Time.unscaledDeltaTime);
        bool isModel = _freeHand.Show(pose, !isLeft, palm + up * HigherBy(pose, _flat), turn, HallRoom.Light, _ownRing);
        _glove.Show(!isModel);
        if (!isModel)
        {
            _glove.Take(Glove(pose == GlovePose.Points ? TennisShapes.Grip.Points : pose == GlovePose.Closed ? TennisShapes.Grip.Closed : TennisShapes.Grip.Open, isLeft));
            _glove.Put(palm, turn);
        }
    }

    /// <summary>The ball lies in this open hand, and not in the friend's or in the mouth of the machine.</summary>
    internal static bool IsInHand(Vector3? ball, Vector3 palm, Vector3 up) =>
        ball is Vector3 at && (at - palm - up * (float)TennisNumbers.PalmToBall).sqrMagnitude < _isInHand * _isInHand;

    /// <summary>So that the palm goes to the ball and back instead of jumping there: the two hands aren't equally high.</summary>
    /// <param name="flat">0: open. 1: flat.</param>
    internal static float HigherBy(GlovePose pose, float flat) =>
        pose == GlovePose.Palm ? (flat - 1f) * _flatIsHigher : pose == GlovePose.Open ? flat * _flatIsHigher : 0f;

    /// <summary>Where the fingers of the free hand point, from its palm and the tip of its first finger.</summary>
    /// <param name="isRight">Whether it is the right one.</param>
    /// <param name="last">What to say when tip and palm don't tell.</param>
    internal static Vector3 Fingers(Vector3 up, Vector3 toTip, bool isRight, Vector3 last)
    {
        Vector3 flat = toTip - up * Vector3.Dot(up, toTip);
        if (flat.sqrMagnitude < 1e-6f)
        {
            return last;
        }
        // The first finger isn't in the middle of the hand, but a little towards the thumb.
        float aside = isRight ? TennisShapes.PointTip.x : -TennisShapes.PointTip.x, ahead = TennisShapes.PointTip.z;
        float size = Mathf.Sqrt(aside * aside + ahead * ahead);
        flat = flat.normalized;
        return flat * (ahead / size) - Vector3.Cross(up, flat) * (aside / size);
    }

    // ---------- The meshes, made when they are needed for the first time ----------

    private static Mesh PlainBat(in Rubbers bat)
    {
        int index = Index(bat);
        return Bats[index] ? Bats[index] : Bats[index] = Mesh("Bat", TennisShapes.Bat(bat));
    }

    /// <summary>A bat with the hand that holds it, so that both are drawn at once.</summary>
    private static Mesh OwnBat(in Rubbers bat, bool isLeft, bool isPen)
    {
        int index = Index(bat) + ((isLeft ? 1 : 0) + (isPen ? 2 : 0)) * Kinds * Kinds;
        if (!OwnBats[index])
        {
            TennisShape shape = TennisShapes.Bat(bat);
            shape.Add(TennisShapes.BatGlove(isLeft, isPen));
            OwnBats[index] = Mesh("OwnBat", shape);
        }
        return OwnBats[index];
    }

    private static Mesh Glove(TennisShapes.Grip grip, bool isRight)
    {
        int index = (int)grip + (isRight ? 0 : Grips);
        if (!Gloves[index])
        {
            var shape = new TennisShape();
            shape.Add(TennisShapes.Glove(grip), isMirrored: !isRight);
            Gloves[index] = Mesh("Glove", shape);
        }
        return Gloves[index];
    }

    private static Mesh Mesh(string name, TennisShape shape) => Made.Keep(shape.ToMesh("HundoBuddyTennis" + name));

    private static int Index(in Rubbers bat) => (int)bat.Red * Kinds + (int)bat.Black;

    // ---------- The game's own hands ----------

    // Postfix on SubmersedVR.VRHands.LateUpdate(), which has just put your two hands on their controllers. Only your own
    // body has one; see RemoteArmsGuard. The forearms are already shrunk to nothing there, in the same way.
    public static void LateUpdate_Postfix(Transform ___leftHand, Transform ___rightHand)
    {
        if (!HandGuard.On)
        {
            return;
        }
        try
        {
            if (TennisPlace.TableRoot)
            {
                WantHands();
            }
            bool isDrawn = _isShown && _root && Guard.On && Time.frameCount - _ownFrame <= LastsFor;
            if (isDrawn && !IsPdaOut())
            {
                TakeHands(___leftHand, ___rightHand);
            }
            else if (_areHidden)
            {
                GiveHands();
                if (isDrawn)
                {
                    HideOwn(); // It is only the PDA. Whoever is at the other end stays.
                }
                else
                {
                    HideHands(); // Nobody draws bat and glove any more, so they must not stay in the air either.
                }
            }
        }
        catch (Exception e)
        {
            GiveHands();
            HandGuard.Failed(e);
        }
    }

    /// <summary>The PDA hangs on the left hand, so it would shrink to nothing with it, and nobody could read it.</summary>
    private static bool IsPdaOut()
    {
        PDA pda = Player.main ? Player.main.GetPDA() : null;
        return pda && pda.isInUse;
    }

    /// <summary>
    /// Every picture, because nothing keeps the game's animations from writing a size of their own. A newly loaded game
    /// has new hands: then the old ones get back what they had, if they are still there.
    /// </summary>
    private static void TakeHands(Transform left, Transform right)
    {
        if (!_areHidden || !ReferenceEquals(left, _leftHand) || !ReferenceEquals(right, _rightHand))
        {
            GiveHands();
            if (!left || !right)
            {
                return;
            }
            _leftSize = left.localScale;
            _rightSize = right.localScale;
            _leftHand = left;
            _rightHand = right;
            _areHidden = true;
        }
        left.localScale = right.localScale = Vector3.zero;
    }

    private static void GiveHands()
    {
        if (!_areHidden)
        {
            return;
        }
        _areHidden = false;
        if (_leftHand)
        {
            _leftHand.localScale = _leftSize;
        }
        if (_rightHand)
        {
            _rightHand.localScale = _rightSize;
        }
        _leftHand = _rightHand = null;
    }
}
