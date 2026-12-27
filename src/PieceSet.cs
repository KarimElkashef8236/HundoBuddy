using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The pieces of one table game: which of them lies where, and which is on its way. What is seen follows the state of the
/// game and never the other way round, so whatever comes in, in whatever order, the pieces end up where they belong. Pure
/// code. BoardPieces draws it.
/// </summary>
internal sealed class PieceSet
{
    public const int None = -1;

    private struct Piece
    {
        public int Side, Slot, Place; // Place is None in the tray.
        public PieceWay Way;
        public PiecePose Now;
        public bool IsMoving, IsHeard, HasChanged;
    }

    private readonly BoardGame _game;
    private readonly Piece[] _pieces;
    private readonly Vector3[] _heap; // What fell out of the frame, in the order in which it lies on the table.
    private float _pouredAt = float.NegativeInfinity;
    private int _held = None;

    public PieceSet(BoardGame game)
    {
        _game = game;
        int perSide = BoardPoses.PerSide(game);
        _pieces = new Piece[2 * perSide];
        _heap = new Vector3[_pieces.Length];
        for (int i = 0; i < _pieces.Length; i++)
        {
            PiecePose home = BoardPoses.InTray(game, i / perSide, i % perSide);
            _pieces[i] = new Piece { Side = i / perSide, Slot = i % perSide, Place = None, Way = PieceWay.Rest(home), Now = home, HasChanged = true };
        }
    }

    public int Count => _pieces.Length;

    /// <summary>Whether something still falls or flies.</summary>
    public bool IsMoving { get; private set; }

    /// <summary>
    /// Whether the pieces may look as this line wants it: a finished one lights up when the last disc has fallen, but in a new
    /// game nothing shines or stays dark on its way home.
    /// </summary>
    /// <param name="line">The places of a finished line, or 0.</param>
    public bool IsTimeFor(ulong line) => line == 0 || !IsMoving;

    public int SideOf(int piece) => _pieces[piece].Side;

    /// <summary>Where it lies in the game, or None. It has its place from the move on, also while it still falls.</summary>
    public int PlaceOf(int piece) => _pieces[piece].Place;

    public PiecePose PoseOf(int piece) => _pieces[piece].Now;

    /// <summary>Whether it has another pose since the last time this was asked.</summary>
    public bool HasChanged(int piece)
    {
        bool has = _pieces[piece].HasChanged;
        _pieces[piece].HasChanged = false;
        return has;
    }

    /// <summary>How far the slide under the frame is open, from 0 to 1.</summary>
    public float SlideOpen(float now) => PieceWay.SlideOpen(now - _pouredAt);

    // ---------- What the game says ----------

    /// <summary>Sends the pieces to where a newer version of the game has them. True when the slide opens for it.</summary>
    /// <param name="animate">False when somebody only now sees the board: then everything is in its place at once.</param>
    public bool Show(BoardState state, bool animate, float now)
    {
        int left = 0, stay = 0;
        foreach (Piece piece in _pieces)
        {
            if (piece.Place != None)
            {
                stay += IsThere(state, piece) ? 1 : 0;
                left += IsThere(state, piece) ? 0 : 1;
            }
        }
        // A piece or two that go are a move taken back. All of them are a new game.
        bool pours = animate && _game == BoardGame.Four && stay == 0 && left > 2;
        _pouredAt = pours ? now : animate ? _pouredAt : float.NegativeInfinity;
        if (pours)
        {
            Pour(left, now);
        }
        for (int i = 0, order = 0; i < _pieces.Length; i++)
        {
            int from = _pieces[i].Place;
            if (from == None || IsThere(state, _pieces[i]))
            {
                continue;
            }
            PiecePose home = Home(i), at = _pieces[i].Now;
            _pieces[i].Place = None;
            Send(i, !animate ? PieceWay.Rest(home) : _game != BoardGame.Four ? PieceWay.Fly(at, home, now + 0.04f * order++)
                : IsInColumn(at, from) ? PieceWay.Lift(at, from, home, now) : PieceWay.Return(at, home, now));
        }
        // Nothing can be put into the frame while the slide is open.
        float starts = _game == BoardGame.Four ? Mathf.Max(now, _pouredAt + PieceWay.Shuts - PieceWay.LongestReach) : now;
        for (int place = 0; place < 64; place++)
        {
            bool first = Stones.Has(state.FirstStones, place);
            int piece = (first || Stones.Has(state.SecondStones, place)) && At(place) == None ? Next(first ? 0 : 1) : None;
            if (piece == None)
            {
                continue; // Also when there are none left. No real game gets there, but it comes from outside.
            }
            _held = piece == _held ? None : _held;
            PiecePose at = _pieces[piece].Now;
            _pieces[piece].Place = place;
            Send(piece, !animate ? PieceWay.Rest(BoardPoses.OnBoard(_game, place))
                : _game == BoardGame.Four ? PieceWay.Drop(at, place, starts) : PieceWay.Fly(at, BoardPoses.OnBoard(_game, place), now));
        }
        return pours;
    }

    /// <summary>All discs leave the frame, the lowest ones first. They are at the bottom then, so they go home last.</summary>
    private void Pour(int count, float now)
    {
        int lying = 0;
        for (int i = 0; i < FourInARow.Rows * FourInARow.Columns; i++)
        {
            int place = FourInARow.Place(i % FourInARow.Columns, i / FourInARow.Columns), piece = At(place);
            if (piece == None)
            {
                continue;
            }
            PiecePose home = Home(piece), at = _pieces[piece].Now;
            _pieces[piece].Place = None;
            count--;
            if (IsInColumn(at, place))
            {
                Vector3 lies = _heap[lying] = BoardPoses.InHeap(place, home.Place, _heap, lying);
                lying++;
                Send(piece, PieceWay.Pour(at, place, lies, home, count, now));
            }
            else
            {
                Send(piece, PieceWay.Return(at, home, now)); // The last disc hadn't even got there.
            }
        }
    }

    /// <summary>False while a disc is still on its way to the slot.</summary>
    private static bool IsInColumn(PiecePose at, int place)
    {
        Vector3 over = BoardPoses.OverColumn(BoardPoses.ColumnOf(place)).Place;
        return Mathf.Abs(at.Place.x - over.x) < 0.001f && Mathf.Abs(at.Place.z) < 0.001f && at.Place.y <= over.y;
    }

    private static bool IsThere(BoardState state, Piece piece) => Stones.Has(piece.Side == 0 ? state.FirstStones : state.SecondStones, piece.Place);

    private PiecePose Home(int piece) => BoardPoses.InTray(_game, _pieces[piece].Side, _pieces[piece].Slot);

    private int At(int place)
    {
        for (int i = 0; i < _pieces.Length; i++)
        {
            if (_pieces[i].Place == place)
            {
                return i;
            }
        }
        return None;
    }

    /// <summary>The piece for a move: the one in your hand, or the top one in the tray, or one that is still on its way there.</summary>
    private int Next(int side)
    {
        if (_held != None && _pieces[_held].Side == side)
        {
            return _held;
        }
        int best = None;
        for (int i = 0; i < _pieces.Length; i++)
        {
            if (_pieces[i].Side == side && _pieces[i].Place == None && (best == None || !_pieces[i].IsMoving || _pieces[best].IsMoving))
            {
                best = i;
            }
        }
        return best;
    }

    private void Send(int i, PieceWay way)
    {
        _pieces[i].Way = way;
        _pieces[i].IsMoving = true;
        _pieces[i].IsHeard = float.IsNegativeInfinity(way.Lands);
        IsMoving = true;
    }

    // ---------- Every frame ----------

    /// <summary>Moves on whatever is on its way. The piece that landed just now, or None.</summary>
    public int Tick(float now)
    {
        int landed = None;
        if (!IsMoving)
        {
            return landed;
        }
        IsMoving = false;
        for (int i = 0; i < _pieces.Length; i++)
        {
            if (!_pieces[i].IsMoving)
            {
                continue;
            }
            PieceWay way = _pieces[i].Way;
            _pieces[i].Now = way.At(now);
            _pieces[i].HasChanged = true;
            _pieces[i].IsMoving = now < way.Ends;
            IsMoving |= _pieces[i].IsMoving;
            if (!_pieces[i].IsHeard && now >= way.Lands)
            {
                _pieces[i].IsHeard = true;
                landed = i;
            }
        }
        return landed;
    }

    // ---------- In your hand ----------

    /// <summary>The piece of this side in its tray that a hand can take, or None.</summary>
    /// <param name="at">In the axes of the board.</param>
    public int Nearest(int side, Vector3 at, out float away)
    {
        int best = None;
        away = float.MaxValue;
        for (int i = 0; i < _pieces.Length; i++)
        {
            if (_pieces[i].Side != side || _pieces[i].Place != None || _pieces[i].IsMoving || i == _held)
            {
                continue;
            }
            float distance = Vector3.Distance(at, _pieces[i].Now.Place);
            // Crosses and rings lie on one another, so only the top one can be taken.
            if (_game == BoardGame.Noughts || distance < away)
            {
                best = i;
                away = distance;
            }
        }
        return best;
    }

    /// <summary>From now on a hand has it. False when it is needed elsewhere, or when the other hand has one.</summary>
    public bool Take(int piece)
    {
        if (_held != None || _pieces[piece].Place != None)
        {
            return false;
        }
        _held = piece;
        _pieces[piece].IsMoving = false;
        return true;
    }

    /// <summary>Whether the hand still has it. A move made in another way takes it out of the hand.</summary>
    public bool IsHeld(int piece) => piece != None && _held == piece;

    public void Carry(PiecePose at)
    {
        if (_held != None)
        {
            _pieces[_held].Now = at;
            _pieces[_held].HasChanged = true;
        }
    }

    /// <summary>Back to its tray.</summary>
    public void LetGo(float now)
    {
        if (_held != None)
        {
            int piece = _held;
            _held = None;
            PiecePose at = _pieces[piece].Now, home = Home(piece);
            Send(piece, _game == BoardGame.Four ? PieceWay.Return(at, home, now) : PieceWay.Fly(at, home, now));
        }
    }
}
