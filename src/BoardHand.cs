using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Taking a piece out of your tray with your hand, and putting it into the game yourself. In VR only.
///
/// It is another way to make the same move as with a fingertip or the laser: the friends' games hear of the move, and
/// nothing of the hand. Whatever goes wrong on the way, the piece just returns to its tray.
/// </summary>
internal static class BoardHand
{
    // Not constants, so they can be tried out while the game runs.
    private static float _reach = 0.075f, _farthest = 0.95f, _settles = 14f;
    private static Vector3 _grip = new(0.022f, 0.050f, 0f); // Off the palm: the way it faces, and towards the thumb.

    private static readonly TrayPiece Taking = new();
    private static readonly int[] ReachedAt = { -100, -100 };

    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            HandDesk.Add("a piece of a table game", Taking);
        }
    }

    public static void Reset() => Taking.Forget();

    /// <summary>Whether this hand is where it takes a piece when it closes. Its trigger may be the beginning of that.</summary>
    public static bool Reaches(int hand) => Time.frameCount - ReachedAt[hand] <= 1;

    /// <summary>Whether there are hands, and real pieces to take at this table.</summary>
    public static bool CanTake(BoardTable table) => BoardPointing.HasHands && table.View?.Pieces != null;

    /// <summary>Whether this hand has a piece.</summary>
    public static bool Has(int hand) => Taking.Hand == hand;

    private sealed class TrayPiece : Grab
    {
        private BoardTable _table;
        private PieceSet _pieces;
        private int _hand = -1, _piece = -1, _nearest = -1;
        private Vector3 _hold;    // In the axes of the hand: where the piece is held,
        private Quaternion _turn; // and how it was turned when the hand took it.
        private float _share;

        /// <summary>The hand that has a piece, or -1.</summary>
        public int Hand => _hand;

        public override int Rank => HandDesk.Thing;

        public override bool Ready(Player player) => _hand >= 0 || (BoardGames.TablesOn && Pieces(BoardTables.Near) != null && GameHands.MayPlay());

        private static PieceSet Pieces(BoardTable table) => table?.View != null && table.View.Exists ? table.View.Pieces : null;

        /// <summary>The side whose pieces are yours in a game that is going on, or -1.</summary>
        private static int Mine(BoardTable table) =>
            BoardPlay.Turn(table.State) == BoardPlay.Nobody ? BoardPlay.Nobody : BoardTables.MySide(table);

        public override float Distance(int hand, HandPlace at)
        {
            BoardTable table = BoardTables.Near;
            PieceSet pieces = Pieces(table);
            int side = pieces == null || _hand >= 0 ? BoardPlay.Nobody : Mine(table);
            if (side == BoardPlay.Nobody || !GameHands.IsFree(hand, Time.unscaledTime))
            {
                return float.MaxValue;
            }
            Vector3 palm = at.Palm + GameHands.PalmFaces(hand) * _grip.x;
            _nearest = pieces.Nearest(side, table.View.ToBoard(palm, at.Turn).Place, out float away);
            if (_nearest < 0 || away >= _reach)
            {
                return float.MaxValue;
            }
            ReachedAt[hand] = Time.frameCount;
            return away;
        }

        public override bool Take(int hand, HandPlace at)
        {
            BoardTable table = BoardTables.Near;
            PieceSet pieces = Pieces(table);
            if (pieces == null || _nearest < 0 || !pieces.Take(_nearest))
            {
                return false;
            }
            _table = table;
            _pieces = pieces;
            _piece = _nearest;
            _hand = hand;
            _share = 0f;
            Quaternion back = Quaternion.Inverse(at.Turn);
            _turn = back * table.View.ToWorld(pieces.PoseOf(_piece).Turn);
            _hold = back * (at.Palm + GameHands.PalmFaces(hand) * _grip.x + GameHands.ToThumb(hand) * _grip.y - at.Wrist);
            BoardFeel.Lands(null, at.Palm, inGame: false);
            return true;
        }

        public override bool Hold(int hand, HandPlace at)
        {
            if (!StillHas())
            {
                Forget();
                return false;
            }
            PiecePose held = _table.View.ToBoard(at.Wrist + at.Turn * _hold, at.Turn * _turn);
            if (held.Place.sqrMagnitude > _farthest * _farthest)
            {
                Forget();
                return false;
            }
            // It doesn't jump into the hand.
            _share = Mathf.Min(1f, _share + _settles * Time.unscaledDeltaTime);
            PiecePose now = _pieces.PoseOf(_piece);
            _pieces.Carry(new PiecePose(Vector3.Lerp(now.Place, held.Place, _share), BoardPoses.Between(now.Turn, held.Turn, _share)));
            int place = Place();
            if (place >= 0)
            {
                _table.View.Hover(place, BoardButton.None, Time.unscaledTime);
            }
            return true;
        }

        public override void LetGo(int hand, bool opened)
        {
            if (opened && StillHas())
            {
                int place = Place();
                if (place >= 0 && BoardPointing.Put(_table, place, Time.unscaledTime)) // The move takes the piece out of the hand.
                {
                    BoardFeel.Pressed(hand);
                }
                else if (BoardPoses.Under(_table.State.Game, _pieces.PoseOf(_piece).Place) >= 0)
                {
                    BoardFeel.Refused(hand); // Not your turn, or no room there.
                }
            }
            Forget();
        }

        /// <summary>The same board is still there, no other move has used this piece, and your side still plays with it.</summary>
        private bool StillHas() => _pieces != null && ReferenceEquals(Pieces(_table), _pieces) && _pieces.IsHeld(_piece) && Mine(_table) == _pieces.SideOf(_piece);

        /// <summary>Where it would go now, or -1.</summary>
        private int Place()
        {
            int place = BoardPoses.Under(_table.State.Game, _pieces.PoseOf(_piece).Place);
            return place >= 0 && BoardTables.CanPut(_table, place) ? place : -1;
        }

        /// <summary>A piece that is still in the hand flies back to its tray.</summary>
        public void Forget()
        {
            if (_pieces != null && ReferenceEquals(Pieces(_table), _pieces) && _pieces.IsHeld(_piece))
            {
                _pieces.LetGo(Time.unscaledTime);
            }
            _table = null;
            _pieces = null;
            _hand = _piece = _nearest = -1;
        }
    }
}
