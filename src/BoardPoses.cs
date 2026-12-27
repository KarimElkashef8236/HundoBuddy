using UnityEngine;

namespace HundoBuddy;

/// <summary>Where a piece is, in metres in the axes of its board, and how it is turned.</summary>
internal readonly struct PiecePose
{
    public readonly Vector3 Place;
    public readonly Quaternion Turn;

    public PiecePose(Vector3 place, Quaternion turn)
    {
        Place = place;
        Turn = turn;
    }
}

/// <summary>
/// Where the real pieces of a table game lie, on the board and in their trays. Pure sums.
///
/// The axes are those of the board: x to the right, y up from the table, z away from whoever put it there. The first side
/// has its tray on the left. The measures belong to art/models/boardgames.py.
/// </summary>
internal static class BoardPoses
{
    public const int Discs = 21, Marks = 5; // For each side.

    private const float Unit = 0.001f;
    private const float Tray = 0.235f, TrayFloor = 0.0029f, TrayEnd = 0.094f, NextInTray = 0.044f, Tilt = 12f;
    private const float Trough = 0.290f, TroughHeight = 0.0287f, NextInTrough = 0.0091f;
    private const float OnTile = 0.0164f, HalfThick = 0.005f, Round = 0.0415f;
    private const float PostEnd = 0.218f, PostDeep = 0.015f, OverPost = 0.405f; // The frame's posts, and the middle of a disc that clears them.

    /// <summary>The radius of a disc, and half its thickness.</summary>
    public const float DiscRound = 0.0265f, DiscThick = 0.004f;

    /// <summary>The middle of a disc that far from the middle of the frame gets past a post: at its side, and before or behind it.</summary>
    public const float PastPost = PostEnd + DiscRound, BesidePost = PostDeep + DiscRound + 0.003f;

    public static int PerSide(BoardGame game) => game == BoardGame.Four ? Discs : game == BoardGame.Noughts ? Marks : 0;

    /// <summary>
    /// Where a piece waits. The one with the highest number is on top and goes first. Discs go from both ends of the trough in
    /// turn, so that after a game about as many of them fly home in front of the frame as behind it.
    /// </summary>
    public static PiecePose InTray(BoardGame game, int side, int slot)
    {
        float left = side == 0 ? -1f : 1f;
        if (game == BoardGame.Four)
        {
            int taken = Discs - 1 - slot, outwards = (Discs - 1) / 2 - taken / 2;
            return new PiecePose(new Vector3(left * Trough, TroughHeight, (taken % 2 == 0 ? outwards : -outwards) * NextInTrough), Quaternion.identity);
        }
        // Like tiles on a roof: the first lies flat, and each of the others leans on the one before.
        float tilt = slot == 0 ? 0f : slot == 1 ? Tilt * 0.7f : Tilt;
        float height = TrayFloor + HalfThick + Round * Mathf.Sin(tilt * Mathf.Deg2Rad);
        return new PiecePose(new Vector3(left * Tray, height, left * (TrayEnd - NextInTray * slot)), About(Vector3.right, -left * tilt));
    }

    /// <summary>Where it lies in the game.</summary>
    /// <param name="place">As the bits of the stones are numbered.</param>
    public static PiecePose OnBoard(BoardGame game, int place)
    {
        if (game == BoardGame.Four)
        {
            Vector2 hole = BoardLayout.HoleMiddle(ColumnOf(place), RowOf(place)) * Unit;
            return new PiecePose(new Vector3(hole.x, hole.y, 0f), Quaternion.identity);
        }
        Vector2 square = BoardLayout.SquareMiddle(place) * Unit;
        return new PiecePose(new Vector3(square.x, OnTile, square.y), Quaternion.identity);
    }

    public static int ColumnOf(int place) => place / FourInARow.Stride;

    public static int RowOf(int place) => place % FourInARow.Stride;

    /// <summary>Over the slot, where a disc begins to fall. High enough to get there over the posts.</summary>
    public static PiecePose OverColumn(int column) =>
        new(new Vector3(BoardLayout.HoleMiddle(column, 0f).x * Unit, OverPost, 0f), Quaternion.identity);

    /// <summary>
    /// Where a disc comes to lie on the table after the slide opened: on the side of the frame where its place in the trough
    /// is, and on top of whatever lies there already. The first two of a column have room beside each other.
    /// </summary>
    /// <param name="home">Its place in the trough.</param>
    /// <param name="heap">What lies there already, and how many of them.</param>
    public static Vector3 InHeap(int place, Vector3 home, Vector3[] heap, int count)
    {
        int column = ColumnOf(place), row = RowOf(place), before = 0;
        float middle = OverColumn(column).Place.x, way = home.z < 0f ? -1f : 1f;
        for (int i = 0; i < count; i++)
        {
            before += heap[i].z * way > 0f && Mathf.Abs(heap[i].x - middle) < DiscRound ? 1 : 0;
        }
        // Not in a row, but the same every time. Clear of the frame's feet, and of the panels.
        float far = (before % 3 == 0 ? 0.106f : before % 3 == 1 ? 0.050f : 0.077f) + 0.009f * Mathf.Sin(column * 3.7f + row);
        var at = new Vector3(middle * 0.97f, DiscThick + 0.0005f, way * Mathf.Max(BesidePost, far));
        for (int i = 0; i < count; i++)
        {
            float x = heap[i].x - at.x, z = heap[i].z - at.z;
            if (x * x + z * z < 4f * DiscRound * DiscRound)
            {
                at.y = Mathf.Max(at.y, heap[i].y + 2f * DiscThick + 0.0003f);
            }
        }
        return at;
    }

    /// <summary>The square or the column that a piece in your hand is at, or -1.</summary>
    public static int Under(BoardGame game, Vector3 at)
    {
        if (game == BoardGame.Noughts)
        {
            return at.y > -0.03f && at.y < 0.14f ? BoardLayout.SquareAt(at.x / Unit, at.z / Unit) : -1;
        }
        float top = OverColumn(0).Place.y;
        bool isNear = Mathf.Abs(at.z) < 0.09f && at.y > 0.05f && at.y < top + 0.14f;
        return game == BoardGame.Four && isNear ? BoardLayout.ColumnAt(at.x / Unit, Mathf.Min(at.y, top) / Unit) : -1;
    }

    /// <summary>A turn about an axis, which has to be one metre long. Unity's own can't be used in the tests.</summary>
    public static Quaternion About(Vector3 axis, float degrees)
    {
        float half = degrees * 0.5f * Mathf.Deg2Rad, sine = Mathf.Sin(half);
        return new Quaternion(axis.x * sine, axis.y * sine, axis.z * sine, Mathf.Cos(half));
    }

    /// <summary>Between two turns, the short way round.</summary>
    public static Quaternion Between(Quaternion from, Quaternion to, float share)
    {
        float same = from.x * to.x + from.y * to.y + from.z * to.z + from.w * to.w, sign = same < 0f ? -share : share, rest = 1f - share;
        float x = from.x * rest + to.x * sign, y = from.y * rest + to.y * sign, z = from.z * rest + to.z * sign, w = from.w * rest + to.w * sign;
        float length = Mathf.Sqrt(x * x + y * y + z * z + w * w);
        return length < 1e-4f ? to : new Quaternion(x / length, y / length, z / length, w / length);
    }
}

/// <summary>
/// How a piece gets from one place to another. Only a picture: the move counts from the press on, and every game shows it
/// by itself. Pure sums, for any moment, so that a stutter loses nothing.
/// </summary>
internal struct PieceWay
{
    private enum Kind { Rest, Fly, Drop, Lift, Around, Pour }

    /// <summary>Seconds after a pour begins: the slide is open, and it is shut again.</summary>
    public const float Opens = 0.10f, Shuts = 0.78f;

    /// <summary>Seconds from the tray to the slot, at most.</summary>
    public const float LongestReach = 0.34f;

    private const float Pull = 5f;         // Half of real gravity, as in BoardLayout.Fall.
    private const float NextRow = 0.045f;  // Seconds after which the disc above follows.
    private const float Slides = 0.32f, Lies = 1.00f, NextHome = 0.012f, Home = 0.42f;
    private const float Up = 0.10f, UpEach = 0.035f, Down = 0.36f;
    private const float OverTrough = 0.088f; // Over the discs that stand there already.
    private const float GapWide = 0.007f, GapHigh = 0.024f; // The lower edge of the frame: from its middle, and from the table.

    private Kind _kind;
    private PiecePose _from, _over, _to;
    private Vector3 _lies;
    private float _since, _reach, _falls, _lasts;
    private int _place, _order;

    /// <summary>When it can be heard, and when it lies still.</summary>
    public float Lands { get; private set; }
    public float Ends => _since + _lasts;

    public static PieceWay Rest(PiecePose at) => new() { _kind = Kind.Rest, _from = at, _to = at, _since = float.NegativeInfinity, Lands = float.NegativeInfinity };

    /// <summary>Through the air, and down onto its place.</summary>
    public static PieceWay Fly(PiecePose from, PiecePose to, float now)
    {
        float lasts = Mathf.Clamp(0.14f + 0.55f * Vector3.Distance(from.Place, to.Place), 0.14f, 0.40f);
        return new PieceWay { _kind = Kind.Fly, _from = from, _to = to, _since = now, _lasts = lasts, Lands = now + lasts };
    }

    /// <summary>To the slot, and down through its column.</summary>
    public static PieceWay Drop(PiecePose from, int place, float now)
    {
        PiecePose over = BoardPoses.OverColumn(BoardPoses.ColumnOf(place));
        PiecePose there = BoardPoses.OnBoard(BoardGame.Four, place);
        float reach = Mathf.Clamp(0.12f + 0.5f * Vector3.Distance(from.Place, over.Place), 0.12f, LongestReach);
        float falls = over.Place.y - there.Place.y, lands = Mathf.Sqrt(2f * falls / Pull);
        return new PieceWay
        {
            _kind = Kind.Drop, _from = from, _over = over, _to = there, _since = now, _reach = reach, _falls = falls * 1000f,
            _lasts = reach + lands * 1.7f, Lands = now + reach + lands, _place = place,
        };
    }

    /// <summary>Taken back: up through its column and home.</summary>
    public static PieceWay Lift(PiecePose from, int place, PiecePose home, float now)
    {
        float reach = Up + UpEach * (FourInARow.Rows - BoardPoses.RowOf(place));
        return new PieceWay
        {
            _kind = Kind.Lift, _from = from, _over = BoardPoses.OverColumn(BoardPoses.ColumnOf(place)), _to = home, _since = now, _reach = reach,
            _lasts = reach + Down, Lands = now + reach + Down,
        };
    }

    /// <summary>
    /// Home from anywhere but the frame, such as your hand: past a post if there is room beside it, or else over the top.
    /// </summary>
    public static PieceWay Return(PiecePose from, PiecePose home, float now)
    {
        if (from.Place.x * Mathf.Sign(home.Place.x) >= BoardPoses.PastPost)
        {
            return Fly(from, home, now);
        }
        if (Mathf.Abs(from.Place.z) >= BoardPoses.BesidePost)
        {
            float lasts = Mathf.Clamp(0.24f + 0.5f * Vector3.Distance(from.Place, home.Place), 0.24f, 0.50f);
            return new PieceWay { _kind = Kind.Around, _from = from, _to = home, _since = now, _lasts = lasts, Lands = now + lasts };
        }
        float high = Mathf.Max(from.Place.y, BoardPoses.OverColumn(0).Place.y), reach = 0.04f + 0.6f * (high - from.Place.y);
        return new PieceWay
        {
            _kind = Kind.Lift, _from = from, _over = new PiecePose(new Vector3(from.Place.x, high, from.Place.z), from.Turn), _to = home, _since = now,
            _reach = reach, _lasts = reach + Down, Lands = now + reach + Down,
        };
    }

    /// <summary>The slide opened: it falls out, slides over the table, and goes home.</summary>
    /// <param name="lies">Where it lies in between, see BoardPoses.InHeap.</param>
    /// <param name="order">Which one it is to go home.</param>
    public static PieceWay Pour(PiecePose from, int place, Vector3 lies, PiecePose home, int order, float now)
    {
        float falls = Opens + NextRow * BoardPoses.RowOf(place) + Mathf.Sqrt(2f * Mathf.Max(0f, from.Place.y - BoardPoses.DiscRound) / Pull);
        return new PieceWay
        {
            _kind = Kind.Pour, _from = from, _lies = lies, _to = home, _since = now, _falls = falls, _place = place, _order = order,
            _lasts = Lies + NextHome * order + Home, Lands = now + falls,
        };
    }

    /// <summary>How far the slide is open, from 0 to 1.</summary>
    /// <param name="since">Seconds since the pour began.</param>
    public static float SlideOpen(float since) =>
        since <= 0f || since >= Shuts ? 0f : Mathf.Min(Mathf.Clamp01(since / Opens), Mathf.Clamp01((Shuts - since) / Opens));

    public PiecePose At(float now)
    {
        float since = now - _since;
        if (_kind == Kind.Rest || since >= _lasts)
        {
            return _to;
        }
        if (since <= 0f)
        {
            return _from;
        }
        switch (_kind)
        {
            case Kind.Fly:
                return Arc(_from, _to, since / _lasts);
            case Kind.Around:
                return Around(_from, _to, since / _lasts);
            case Kind.Drop:
                return since < _reach ? Reach(_from, _over, since / _reach)
                    : new PiecePose(_to.Place + Vector3.up * (BoardLayout.Fall(since - _reach, _falls) * 0.001f), _to.Turn);
            case Kind.Lift:
                return since < _reach ? new PiecePose(Vector3.Lerp(_from.Place, _over.Place, Smooth(since / _reach)), _from.Turn)
                    : Reach(_to, _over, 1f - (since - _reach) / Down);
            default:
                return Pouring(since);
        }
    }

    private PiecePose Pouring(float since)
    {
        float home = Lies + NextHome * _order;
        if (since >= home)
        {
            return Around(Lying(1f), _to, (since - home) / Home);
        }
        if (since >= _falls)
        {
            return Lying(Mathf.Min(1f, (since - _falls) / Slides));
        }
        float falling = Mathf.Max(0f, since - Opens - NextRow * BoardPoses.RowOf(_place));
        return new PiecePose(_from.Place + Vector3.down * (0.5f * Pull * falling * falling), _from.Turn);
    }

    /// <summary>
    /// It lands on its edge under the frame. The edge slips out to one of you and the upper one comes down behind it, with the
    /// face just under the lower edge of the frame. Once it is through that gap it goes on over the table.
    /// </summary>
    private PiecePose Lying(float share)
    {
        const float round = BoardPoses.DiscRound, thick = BoardPoses.DiscThick;
        float way = _lies.z < 0f ? -1f : 1f, tips = Smooth(Mathf.Min(1f, share * 2.2f)), goes = Smooth(Mathf.Max(0f, (share - 0.35f) / 0.65f));
        float cosine = Mathf.Cos(90f * tips * Mathf.Deg2Rad), sine = Mathf.Sin(90f * tips * Mathf.Deg2Rad);
        float under = (GapWide * cosine + GapHigh * sine - thick - sine * (round * cosine + thick * sine)) / Mathf.Max(0.05f, cosine);
        float far = Mathf.Lerp(Mathf.Clamp(under, 0f, round * sine), way * _lies.z, goes);
        var place = new Vector3(Mathf.Lerp(_from.Place.x, _lies.x, Smooth(share)), round * cosine + Mathf.Lerp(thick * sine, _lies.y, goes), way * far);
        return new PiecePose(place, BoardPoses.About(Vector3.right, -way * 90f * tips) * _from.Turn);
    }

    /// <summary>
    /// To the trough past a post: well before or behind it, and in towards the middle only when it is past. High over the discs
    /// that stand there, and then down between them.
    /// </summary>
    private static PiecePose Around(PiecePose from, PiecePose home, float share)
    {
        float left = Mathf.Sign(home.Place.x), way = from.Place.z < 0f ? -1f : 1f, along = Smooth(Mathf.Min(1f, share / 0.82f));
        float x = Mathf.Lerp(from.Place.x, home.Place.x, along);
        float ends = way * home.Place.z, wide = Mathf.Max(ends, BoardPoses.BesidePost);
        float past = Smooth(Mathf.InverseLerp(BoardPoses.PastPost, left * home.Place.x, left * x));
        float up = 1f - Mathf.Min(1f, share / 0.40f), down = Mathf.Max(0f, (share - 0.72f) / 0.28f);
        float high = Mathf.Lerp(from.Place.y, OverTrough, from.Place.y < OverTrough ? 1f - up * up : along);
        var place = new Vector3(x, Mathf.Lerp(high, home.Place.y, down * down), way * (Mathf.Lerp(way * from.Place.z, wide, along) - (wide - ends) * past));
        return new PiecePose(place, BoardPoses.Between(from.Turn, home.Turn, along));
    }

    /// <summary>In an arc, and down with a little speed left.</summary>
    private static PiecePose Arc(PiecePose from, PiecePose to, float share)
    {
        float high = Mathf.Min(0.09f, 0.02f + 0.20f * Vector3.Distance(from.Place, to.Place)), along = Smooth(share);
        Vector3 place = Vector3.Lerp(from.Place, to.Place, along) + Vector3.up * (4f * high * share * (1f - share));
        return new PiecePose(place, BoardPoses.Between(from.Turn, to.Turn, along));
    }

    /// <summary>First up, and across and round only when it is as high as it has to be, so that it doesn't go through a post.</summary>
    private static PiecePose Reach(PiecePose from, PiecePose over, float share)
    {
        float left = 1f - Mathf.Min(1f, share / 0.50f), up = 1f - left * left, across = Smooth(Mathf.Max(0f, (share - 0.42f) / 0.58f));
        Vector3 beside = Vector3.Lerp(from.Place, over.Place, across);
        var place = new Vector3(beside.x, Mathf.Lerp(from.Place.y, over.Place.y, up), beside.z);
        return new PiecePose(place, BoardPoses.Between(from.Turn, over.Turn, across));
    }

    private static float Smooth(float share) => share * share * (3f - 2f * share);
}
