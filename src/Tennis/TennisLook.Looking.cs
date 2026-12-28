using System;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// What somebody sees who only looks on: the ball, and at each end a player with his bat and his gloves, the computer or the
/// ball machine. Everything is drawn as whoever plays sees it. Nothing of my own is in it, so my hands stay as they are.
/// </summary>
internal static partial class TennisLook
{
    private static SeenPlayer _seenHim, _seenOther; // At whom I look, and who plays with him when that is a friend, too.
    private static double _seenAt;
    private static bool _isSeenDrawn;

    /// <summary>One player with his bat, as others see him. Both hands of his body wear gloves then, if they can get to them.</summary>
    private sealed class SeenPlayer
    {
        private readonly HallBat _model = new(_root, HandsOrder);
        private readonly TennisPiece _plain = new(Made, "SeenBat", _root, null, Made.Plain(HandsOrder, hides: true));
        private readonly HallGlove _hand = new(_root, HandsOrder), _free = new(_root, HandsOrder);
        private RemoteVrHands _body;
        private Color _ring;
        private bool _isDressed;

        public void Meet(RemoteVrHands body)
        {
            if (!ReferenceEquals(body, _body))
            {
                _body = body;
                _ring = body ? body.RingColour : HallGlove.UsualRing;
            }
        }

        /// <summary>Where the wrist in his glove is, so that his arm ends in it. False while he wears none.</summary>
        public bool TryGloveWrist(out Vector3 wrist, out Quaternion way)
        {
            wrist = _isDressed ? _hand.Wrist : Vector3.zero;
            way = _isDressed ? _hand.WristWay : Quaternion.identity;
            return _isDressed;
        }

        public void Show(in SeenHands hands, HallLight light)
        {
            Vector3 at = TennisAxes.ToTable(hands.Bat.Place);
            Quaternion way = TennisAxes.ToTable(hands.Bat.Way);
            ShowBat(hands.Rubbers, at, way, light, hands.IsFresh);
            Dress(in hands, at, way, light, hands.IsFresh ? 1f : _lost);
        }

        public void ShowBat(Rubbers rubbers, Vector3 at, Quaternion way, HallLight light, bool isFresh)
        {
            bool isModel = _model.Show(rubbers, at, way, light, isFresh ? 1f : _lost);
            if (!isModel)
            {
                _model.Hide();
                _plain.Take(PlainBat(rubbers));
                _plain.Paint(new Color(1f, 1f, 1f, isFresh ? 1f : 0.5f));
                _plain.Put(at, way);
            }
            _plain.Show(!isModel);
        }

        // As DressFriend does it for whoever plays with me.
        private void Dress(in SeenHands hands, Vector3 at, Quaternion way, HallLight light, float lit)
        {
            bool isLeft = hands.IsLeft;
            _isDressed = TryWrist(isLeft, out Vector3 wrist, out _)
                && _hand.Show(hands.IsPen ? GlovePose.Pen : GlovePose.Bat, isLeft, at, way, light, _ring, lit: lit)
                && (_hand.Wrist - wrist).magnitude < (_isDressed ? _dressesTo : _dressesFrom);
            if (_isDressed)
            {
                _body.WearGlove(isLeft);
            }
            else
            {
                _hand.Hide();
            }
            if (_isDressed && TryWrist(!isLeft, out wrist, out Quaternion free) && (hands.HasPalm
                ? _free.Show(GlovePose.Palm, !isLeft, TennisAxes.ToTable(hands.Palm), free, light, _ring, lit: lit)
                : _free.ShowOnWrist(_body.IsFist(!isLeft) ? GlovePose.Closed : GlovePose.Open, !isLeft, wrist, free, light, _ring, lit)))
            {
                _body.WearGlove(!isLeft);
            }
            else
            {
                _free.Hide();
            }
        }

        private bool TryWrist(bool isLeft, out Vector3 wrist, out Quaternion way)
        {
            wrist = Vector3.zero;
            way = Quaternion.identity;
            if (!_body || !_body.TryWrist(isLeft, out wrist, out way))
            {
                return false;
            }
            wrist = _root.InverseTransformPoint(wrist);
            way = Quaternion.Inverse(_root.rotation) * way;
            return true;
        }

        public void Hide()
        {
            _model.Hide();
            _plain.Show(false);
            _hand.Hide();
            _free.Hide();
            _isDressed = false;
        }

        public void Remove()
        {
            _model.Remove();
            _hand.Remove();
            _free.Remove();
            _body = null;
        }
    }

    /// <summary>A bat and the two hands of its player, in the axes of the court.</summary>
    internal struct SeenHands
    {
        public BatPose Bat;
        public Rubbers Rubbers;
        public bool IsLeft, IsPen, IsFresh, HasPalm;
        public V3 Palm;
    }

    internal static SeenHands HisHands(in SeenPicture seen) => new()
    {
        Bat = seen.Picture.MyBat, Rubbers = seen.Bat, IsLeft = seen.IsLeft, IsPen = seen.IsPen, IsFresh = seen.Picture.MyBatSolid >= 1.0,
        HasPalm = seen.HasPalm, Palm = seen.Palm,
    };

    internal static SeenHands OthersHands(in SeenPicture seen) => new()
    {
        Bat = seen.Picture.FriendBat, Rubbers = seen.Picture.FriendBatKind, IsLeft = seen.Picture.IsFriendLeft, IsPen = seen.Picture.IsFriendPen,
        IsFresh = seen.Picture.IsFriendFresh, HasPalm = seen.Picture.HasFriendPalm, Palm = seen.Picture.FriendPalm,
    };

    /// <summary>The wrist of a glove that is drawn on one of the two players. False while he wears none.</summary>
    public static bool TrySeenWrist(bool isOther, out Vector3 wrist, out Quaternion way)
    {
        wrist = Vector3.zero;
        way = Quaternion.identity;
        return (isOther ? _seenOther : _seenHim)?.TryGloveWrist(out wrist, out way) == true;
    }

    /// <summary>One picture of somebody else's game.</summary>
    /// <param name="him">The hands of the body at which I look, and those of whoever plays with him. Null: not to be seen.</param>
    public static void DrawSeen(in SeenPicture seen, TennisOnlooker of, RemoteVrHands him, RemoteVrHands other, double shown)
    {
        if (!_root || !_isShown || !Guard.On)
        {
            return;
        }
        try
        {
            _isSeenDrawn = true;
            HallLight light = CourtLight.Now(_root.parent.parent);
            DrawBall(in seen.Picture, shown);
            _seenHim ??= new SeenPlayer();
            _seenOther ??= new SeenPlayer();
            _seenHim.Meet(him);
            _seenOther.Meet(other);
            if (seen.HasBat)
            {
                _seenHim.Show(HisHands(in seen), light);
            }
            else
            {
                _seenHim.Hide();
            }
            DrawOtherEnd(in seen, of, light, shown);
            DrawNet(shown);
            _seenAt = shown;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void DrawOtherEnd(in SeenPicture seen, TennisOnlooker of, HallLight light, double shown)
    {
        bool isFed = of.Game.Kind == GameKind.Machine, isComputer = !isFed && !of.Game.HasOther && seen.Picture.HasFriendBat;
        if (isFed)
        {
            _machine.Show(of, shown, light);
        }
        else
        {
            _machine.Hide();
        }
        if (isComputer)
        {
            Vector3 at = TennisAxes.ToTable(seen.Picture.FriendBat.Place);
            Quaternion way = TennisAxes.ToTable(seen.Picture.FriendBat.Way);
            OverTable.Lift(ref at, ref way, TennisShapes.HandleEnd, TableSize);
            _seenOther.Hide();
            _seenOther.ShowBat(seen.Picture.FriendBatKind, at, way, light, true);
            DrawSeenDrone(in seen, of, at, way, light, shown);
            return;
        }
        _drone.Hide();
        if (of.Game.HasOther && seen.Picture.HasFriendBat)
        {
            _seenOther.Show(OthersHands(in seen), light);
        }
        else
        {
            _seenOther.Hide();
        }
    }

    private static void DrawSeenDrone(in SeenPicture seen, TennisOnlooker of, Vector3 at, Quaternion way, HallLight light, double shown)
    {
        Vector3 soon = at;
        Quaternion soonWay = way;
        if (of.TryOther(DroneFlight.Ahead, out BatPose later))
        {
            soon = TennisAxes.ToTable(later.Place);
            soonWay = TennisAxes.ToTable(later.Way);
            OverTable.Lift(ref soon, ref soonWay, TennisShapes.HandleEnd, TableSize);
        }
        bool isPlayed = seen.Picture.HasBall && of.Referee.Phase != Phase.Called;
        Vector3 looksAt = TennisAxes.ToTable(isPlayed ? seen.Picture.Ball : seen.Picture.MyBat.Place);
        DroneTask task = DroneTask.Bat(at, way, soon, soonWay, TennisShapes.HandleEnd, new Vector3(0f, 0f, -(float)Sides.Sign(of.Game.Side)), looksAt, TableSize);
        _drone.Show(in task, MoodOf(of.LastPointTo, of.Game.Side, shown - of.LastPointAt), (float)(shown - _seenAt), light);
    }

    /// <summary>I don't look on any more. The table stays.</summary>
    public static void HideSeen()
    {
        if (!_isSeenDrawn)
        {
            return;
        }
        _isSeenDrawn = false;
        _seenHim?.Hide();
        _seenOther?.Hide();
        _machine?.Hide();
        _drone?.Hide();
        HideBall();
    }

    private static void ForgetSeen()
    {
        _seenHim?.Remove();
        _seenOther?.Remove();
        _seenHim = _seenOther = null;
        _isSeenDrawn = false;
    }
}
