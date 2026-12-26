using System;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// The bats and the gloves. The game's own two hands are hidden while you play: they are drawn from the picture before,
/// so the bat would slip about in them.
/// </summary>
internal static partial class TennisLook
{
    private const int LastsFor = 2; // Frames that a drawn hand holds.
    private const int Kinds = 3, Grips = 3;

    private static readonly HookGuard HandGuard = new("hiding your own hands at the tennis table");

    private static readonly Mesh[] Bats = new Mesh[Kinds], OwnBats = new Mesh[2 * Kinds], Gloves = new Mesh[2 * Grips];

    private static TennisPiece _ownBat, _friendBat, _glove;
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
        _ownBat = new TennisPiece(Made, "OwnBat", _root, null, Made.Plain(3000, hides: true));
        _friendBat = new TennisPiece(Made, "FriendBat", _root, null, Made.Plain(3000, hides: true));
        _glove = new TennisPiece(Made, "Glove", _root, null, Made.Plain(3000, hides: true));
        HideHands();
    }

    private static void HideHands()
    {
        _ownBat?.Show(false);
        _friendBat?.Show(false);
        _glove?.Show(false);
    }

    private static void ForgetHands()
    {
        _ownBat = _friendBat = _glove = null;
        Array.Clear(Bats, 0, Bats.Length);
        Array.Clear(OwnBats, 0, OwnBats.Length);
        Array.Clear(Gloves, 0, Gloves.Length);
        _ownFrame = -100;
    }

    private static void DrawBat(in Picture picture, BatKind bat, bool isLeft)
    {
        _ownBat.Take(OwnBat(bat, isLeft));
        _ownBat.Paint(new Color(1f, 1f, 1f, Mathf.Clamp01((float)picture.MyBatSolid)));
        _ownBat.Put(TennisAxes.ToTable(picture.MyBat.Place), TennisAxes.ToTable(picture.MyBat.Way));
        _ownBat.Show(true);
    }

    private static void DrawFriend(in Picture picture)
    {
        _friendBat.Show(picture.HasFriendBat);
        if (picture.HasFriendBat)
        {
            _friendBat.Take(FriendBat(picture.FriendBatKind));
            _friendBat.Paint(new Color(1f, 1f, 1f, picture.IsFriendFresh ? 1f : 0.5f));
            _friendBat.Put(TennisAxes.ToTable(picture.FriendBat.Place), TennisAxes.ToTable(picture.FriendBat.Way));
        }
    }

    /// <param name="isLeft">Which hand has the bat, so the glove is the other one.</param>
    private static void DrawGlove(in FreeHand hand, bool isLeft, bool isFingerOut)
    {
        _glove.Show(hand.IsTracked);
        if (!hand.IsTracked)
        {
            return;
        }
        Vector3 palm = TennisAxes.ToTable(hand.Palm), up = TennisAxes.ToTable(hand.Up);
        bool knowsTip = !TennisHands.DoesBatPress;
        Vector3 tip = knowsTip ? TennisHands.PressPoint : palm + _fingers;
        _fingers = Fingers(up, tip - palm, isLeft, _fingers);
        Quaternion turn = Quaternion.LookRotation(_fingers, up);
        TennisShapes.Grip grip = isFingerOut && knowsTip ? TennisShapes.Grip.Points
            : hand.IsClosed ? TennisShapes.Grip.Closed : TennisShapes.Grip.Open;
        _glove.Take(Glove(grip, isLeft));
        if (grip == TennisShapes.Grip.Points)
        {
            // What presses a button is a point. The finger that is seen has to end right there.
            Vector3 own = TennisShapes.PointTip;
            palm = tip - turn * new Vector3(isLeft ? own.x : -own.x, own.y, own.z);
        }
        _glove.Put(palm, turn);
    }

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

    private static Mesh FriendBat(BatKind kind)
    {
        int index = Index(kind);
        return Bats[index] ? Bats[index] : Bats[index] = Mesh("Bat", TennisShapes.Bat(kind));
    }

    /// <summary>A bat with the hand that holds it, so that both are drawn at once.</summary>
    private static Mesh OwnBat(BatKind kind, bool isLeft)
    {
        int index = Index(kind) + (isLeft ? Kinds : 0);
        if (!OwnBats[index])
        {
            TennisShape shape = TennisShapes.Bat(kind);
            shape.Add(TennisShapes.BatGlove(), isLeft);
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

    private static int Index(BatKind kind) => (int)kind < Kinds ? (int)kind : 0;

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
            if (_isShown && _root && Guard.On && Time.frameCount - _ownFrame <= LastsFor && !IsPdaOut())
            {
                TakeHands(___leftHand, ___rightHand);
            }
            else if (_areHidden)
            {
                // Nobody draws bat and glove any more, so they must not stay in the air either.
                GiveHands();
                HideHands();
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
