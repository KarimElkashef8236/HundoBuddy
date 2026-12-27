using System;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy.Pool;

/// <summary>
/// The score board over the ends of the table, the same for both players, and the small view from above on the panel.
/// </summary>
internal static class PoolBoard
{
    // Not constants, so they can be tried out while the game runs.
    private static float _toldFor = 4f, _aboveEvery = 0.2f;

    // Its own dark ground, so that it can be read before the bright walls of the ship, too.
    private static readonly Color Paper = new(0.020f, 0.042f, 0.060f, 0.94f), Edge = new(0.20f, 0.42f, 0.52f, 0.8f),
        Letters = new(0.90f, 0.95f, 0.97f), Quiet = new(0.55f, 0.68f, 0.74f), Won = new(0.45f, 0.88f, 1f), Blue = new(0.24f, 0.56f, 0.90f),
            Red = new(0.62f, 0.09f, 0.07f, 1f), Warn = new(1f, 0.62f, 0.22f);

    private static readonly HookGuard Guard = new("the score board at the pool table");
    private static readonly TennisMade Made = new(), MadeAbove = new();

    private sealed class Board
    {
        public Transform Whole;
        public GameObject Alarm;
        public TextMeshProUGUI LeftName, RightName, LeftGroup, RightGroup, Score, ScoreWord, Main, Small, Clock, AlarmText;
        public RawImage LeftTurn, RightTurn;
    }

    /// <summary>All that a board shows, to see whether anything is new.</summary>
    private struct Shown
    {
        public string Main, Small, Score, ScoreWord, NameA, NameB, GroupA, GroupB;
        public bool IsWarnedA, IsWarnedB;
        public Side Turn;

        public readonly bool Is(in Shown other) => Main == other.Main && Small == other.Small && Score == other.Score
            && ScoreWord == other.ScoreWord && Turn == other.Turn
            && NameA == other.NameA && NameB == other.NameB && GroupA == other.GroupA && GroupB == other.GroupB
            && IsWarnedA == other.IsWarnedA && IsWarnedB == other.IsWarnedB;
    }

    private static readonly Board[] Boards = new Board[2];
    private static readonly RawImage[] Dots = new RawImage[PoolBalls.Most], Stripes = new RawImage[PoolBalls.Most];
    private static Transform _root, _above, _chalk;
    private static RectTransform _chalkLeft;
    private static TablePlan _table;
    private static TextMeshProUGUI _like;
    private static Texture2D _dot;
    private static Shown _now, _written;
    private static bool _hasNow, _isAboveBroken, _isAboard;
    private static string _alarm, _told;
    private static float _toldTill, _aboveAt;
    private static int _seconds = -1;

    // ---------- Making them ----------

    /// <summary>Again with another table hangs them where that one needs them.</summary>
    public static void Build(Transform root, TablePlan table)
    {
        if (_root && _root.parent == root && ReferenceEquals(_table, table))
        {
            return;
        }
        Clear();
        try
        {
            _table = table;
            _like = TennisBoard.Like(root);
            _root = Made.Thing("PoolBoards", root).transform;
            _dot = Made.Texture("HundoBuddyPoolDot", 64, 64, TennisPaint.Disc(64, 0f), TextureWrapMode.Clamp);
            for (int i = 0; i < Boards.Length; i++)
            {
                Boards[i] = Make();
            }
            _isAboard = PoolLook.IsInShip;
            HangThem();
        }
        catch (Exception e)
        {
            Clear();
            Plugin.LogOnce("pool-board", $"The score board at the pool table can't be made, so there is none. {e}");
        }
    }

    private static void HangThem()
    {
        for (int i = 0; i < Boards.Length; i++)
        {
            Boards[i].Whole.localPosition = PoolAxes.ToUnity(PoolBoardLayout.Place(_table, i, _isAboard, out float yaw));
            Boards[i].Whole.localRotation = Quaternion.Euler(-PoolBoardLayout.Lean(_isAboard), yaw, 0f);
            Boards[i].Whole.localScale = Vector3.one * PoolBoardLayout.Scale(_isAboard);
        }
    }

    private static Board Make()
    {
        GameObject thing = Made.Thing("PoolBoard", _root);
        Transform root = TennisBoard.Canvas(thing, PoolBoardLayout.Width, PoolBoardLayout.Height);
        Ground(root, PoolBoardLayout.Width, PoolBoardLayout.Height, PoolBoardLayout.Line);
        var board = new Board
        {
            Whole = thing.transform,
            LeftName = Text(root, "LeftName", PoolBoardLayout.Name, Letters, 1f), RightName = Text(root, "RightName", PoolBoardLayout.Name,
                Letters, -1f),
            LeftGroup = Text(root, "LeftGroup", PoolBoardLayout.Group, Quiet, 1f), RightGroup = Text(root, "RightGroup", PoolBoardLayout.Group,
                Quiet, -1f),
            Score = Text(root, "Score", PoolBoardLayout.Score, Letters, 1f), ScoreWord = Text(root, "ScoreWord", PoolBoardLayout.ScoreWord,
                Quiet, 1f),
            Main = Text(root, "Main", PoolBoardLayout.Main, Letters, 1f, isWrapped: true),
            Small = Text(root, "Small", PoolBoardLayout.Small, Quiet, 1f, isWrapped: true),
            Clock = Text(root, "Clock", PoolBoardLayout.Clock, Quiet, 1f), LeftTurn = Dot(root, PoolBoardLayout.Turn, 1f),
                RightTurn = Dot(root, PoolBoardLayout.Turn, -1f),
        };
        TennisBoardLayout.Spot band = PoolBoardLayout.Alarm;
        Image alarm = OutsideScreen.Add<Image>("Alarm", root, new Vector2(band.X, band.Y), new Vector2(band.Width, band.Height));
        alarm.color = Red;
        board.Alarm = alarm.gameObject;
        board.AlarmText = Text(alarm.transform, "AlarmText", new TennisBoardLayout.Spot(0f, 0f, band.Width - 60f, band.Height, band.Letters),
            Color.white, 1f);
        board.Alarm.SetActive(false);
        return board;
    }

    private static void Ground(Transform root, float width, float height, float line)
    {
        OutsideScreen.Add<Image>("Paper", root, Vector2.zero, new Vector2(width, height)).color = Paper;
        for (int side = -1; side <= 1; side += 2)
        {
            OutsideScreen.Add<Image>("Edge", root, new Vector2(0f, side * (height - line) / 2f), new Vector2(width, line)).color = Edge;
        }
    }

    private static TextMeshProUGUI Text(Transform root, string name, TennisBoardLayout.Spot spot, Color color, float side, bool isWrapped = false) =>
        TennisBoard.Text(name, root, spot, _like, color, side, isWrapped);

    private static RawImage Dot(Transform root, TennisBoardLayout.Spot spot, float side)
    {
        RawImage image = OutsideScreen.Add<RawImage>("Turn", root, new Vector2(side * spot.X, spot.Y), new Vector2(spot.Width, spot.Height));
        image.texture = _dot;
        image.color = Won;
        image.enabled = false;
        return image;
    }

    // ---------- Writing on them ----------

    /// <summary>Only writes what has changed. A's name and points are on the left of both boards.</summary>
    /// <param name="helpA">How A aims. It is below his name until he has a group, or a warning.</param>
    public static void Show(in PoolSituation now, in PoolWords.Lines lines, string nameA, string nameB, string helpA, string helpB)
    {
        if (!_root || !Guard.On)
        {
            return;
        }
        try
        {
            string warningA = PoolWords.Warning(now, Side.A), warningB = PoolWords.Warning(now, Side.B);
            _now = new Shown
            {
                Main = lines.Main, Small = lines.Small, Score = lines.Score, ScoreWord = lines.ScoreWord, NameA = nameA, NameB = nameB,
                GroupA = warningA ?? PoolWords.Group(now, Side.A) ?? helpA, GroupB = warningB ?? PoolWords.Group(now, Side.B) ?? helpB,
                IsWarnedA = warningA != null, IsWarnedB = warningB != null, Turn = now.Phase < PoolPhase.Over ? now.Turn : Side.None,
            };
            _hasNow = true;
            Write();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>One line for a few seconds, over everything else.</summary>
    public static void Tell(string line)
    {
        if (!_root || !Guard.On)
        {
            return;
        }
        try
        {
            _told = string.IsNullOrEmpty(line) ? null : line;
            _toldTill = Time.unscaledTime + _toldFor;
            Write();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void Write()
    {
        if (_isAboard != PoolLook.IsInShip)
        {
            _isAboard = !_isAboard; // The room can be changed in the middle of a match.
            HangThem();
        }
        if (_told != null && Time.unscaledTime > _toldTill)
        {
            _told = null;
        }
        Shown next = _hasNow ? _now : default;
        next.Main = _told ?? next.Main;
        next.Small = _told != null ? null : next.Small;
        if (next.Is(in _written))
        {
            return;
        }
        _written = next;
        foreach (Board board in Boards)
        {
            board.LeftName.text = next.NameA ?? "";
            board.RightName.text = next.NameB ?? "";
            board.LeftGroup.text = next.GroupA ?? "";
            board.RightGroup.text = next.GroupB ?? "";
            board.LeftGroup.color = next.IsWarnedA ? Warn : Quiet;
            board.RightGroup.color = next.IsWarnedB ? Warn : Quiet;
            board.Score.text = next.Score ?? "";
            board.ScoreWord.text = next.ScoreWord ?? "";
            board.Main.text = next.Main ?? "";
            board.Small.text = next.Small ?? "";
            board.LeftTurn.enabled = next.Turn == Side.A;
            board.RightTurn.enabled = next.Turn == Side.B;
        }
    }

    /// <summary>"The ship is sinking!" Null: over.</summary>
    public static void Alarm(string textOrNull)
    {
        if (!_root || _alarm == textOrNull)
        {
            return;
        }
        _alarm = textOrNull;
        foreach (Board board in Boards)
        {
            board.AlarmText.text = textOrNull ?? "";
            board.Alarm.SetActive(textOrNull != null);
        }
    }

    /// <summary>After 60 seconds of thinking: how long already. Below 0: nothing.</summary>
    public static void Clock(int seconds)
    {
        seconds = Math.Max(-1, seconds);
        if (!_root || _seconds == seconds)
        {
            return;
        }
        _seconds = seconds;
        string text = seconds < 0 ? "" : PoolWords.Clock(seconds);
        foreach (Board board in Boards)
        {
            board.Clock.text = text;
        }
    }

    // ---------- The view from above ----------

    /// <summary>The balls from above, on the panel. A few times a second.</summary>
    public static void FromAbove(BallView[] views, bool isShown)
    {
        if (!_root || !Guard.On || _isAboveBroken)
        {
            return;
        }
        isShown &= TennisPanel.TryAt(out _);
        if (!isShown)
        {
            if (_above && _above.gameObject.activeSelf)
            {
                _above.gameObject.SetActive(false);
            }
            return;
        }
        float now = Time.unscaledTime;
        if (_above && _above.gameObject.activeSelf && now - _aboveAt < _aboveEvery)
        {
            return;
        }
        _aboveAt = now;
        try
        {
            if (!_above)
            {
                MakeAbove();
            }
            _above.gameObject.SetActive(true);
            Hang(_above, PoolBoardLayout.AboveUp(_chalk && _chalk.gameObject.activeSelf));
            for (int i = 0; i < Dots.Length && i < views.Length; i++)
            {
                if (!Dots[i])
                {
                    continue;
                }
                bool isThere = views[i].IsThere && views[i].Place.z > -_table.Radius;
                Dots[i].enabled = isThere;
                if (Stripes[i])
                {
                    Stripes[i].enabled = isThere;
                }
                if (isThere)
                {
                    PoolBoardLayout.Above(_table, views[i].Place, out float x, out float y);
                    Dots[i].rectTransform.anchoredPosition = new Vector2(x, y);
                }
            }
        }
        catch (Exception e)
        {
            _isAboveBroken = true;
            Plugin.LogOnce("pool-above", $"The view from above can't be shown. {e}");
        }
    }

    // Over the panel's upper edge and in its plane: it leans towards your eyes already, and this way nothing hides its buttons.
    private static void Hang(Transform thing, float up)
    {
        if (TennisPanel.TryAbove(up, out Vector3 at, out Quaternion turn))
        {
            thing.localPosition = at;
            thing.localRotation = turn;
        }
    }

    private static void MakeAbove()
    {
        GameObject thing = MadeAbove.Thing("PoolAbove", _root);
        thing.transform.localScale = Vector3.one * 0.001f;
        _above = TennisBoard.Canvas(thing, PoolBoardLayout.AboveWidth, PoolBoardLayout.AboveHeight);
        Ground(_above, PoolBoardLayout.AboveWidth, PoolBoardLayout.AboveHeight, 1.5f);
        float scale = (float)PoolBoardLayout.AboveScale(_table), ball = PoolBoardLayout.AboveBall(_table);
        Color cloth = PoolTableShape.Cloth(_table.Kind) * 0.75f;
        cloth.a = 1f;
        OutsideScreen.Add<Image>("Cloth", _above, Vector2.zero, new Vector2((float)_table.Length * scale, (float)_table.Width * scale)).color = cloth;
        foreach (PocketPlan pocket in _table.Pockets)
        {
            PoolBoardLayout.Above(_table, new V3(pocket.DropX, pocket.DropY, 0), out float x, out float y);
            Round("Pocket", _above, new Vector2(x, y), 1.1f * ball, Color.black);
        }
        uint there = PoolBallShape.BallsOf(_table.Balls);
        for (int i = 0; i < Dots.Length; i++)
        {
            if (!PoolBalls.Has(there, i))
            {
                continue;
            }
            int picture = PoolBallShape.PictureOf(_table.Balls, i);
            bool isStriped = PoolBallShape.IsStriped(picture);
            Dots[i] = Round("Ball", _above, Vector2.zero, ball, isStriped ? Letters : PoolBallShape.ColourOf(picture));
            // A stripe is a white ball with its colour in the middle.
            Stripes[i] = isStriped ? Round("Stripe", Dots[i].transform, Vector2.zero, 0.62f * ball, PoolBallShape.ColourOf(picture)) : null;
        }
    }

    /// <summary>How much chalk is left on my tip: a blue bar right over the panel. Every picture.</summary>
    /// <param name="left">0 to 1. Below 0: chalk doesn't count, and there is no bar.</param>
    public static void Chalk(double left)
    {
        if (!_root || !Guard.On)
        {
            return;
        }
        try
        {
            bool isShown = left >= 0 && TennisPanel.TryAt(out _);
            if (!isShown)
            {
                if (_chalk && _chalk.gameObject.activeSelf)
                {
                    _chalk.gameObject.SetActive(false);
                }
                return;
            }
            if (!_chalk)
            {
                GameObject thing = MadeAbove.Thing("PoolChalk", _root);
                thing.transform.localScale = Vector3.one * 0.001f;
                _chalk = TennisBoard.Canvas(thing, PoolBoardLayout.ChalkWidth, PoolBoardLayout.ChalkHeight);
                OutsideScreen.Add<Image>("Paper", _chalk, Vector2.zero, new Vector2(PoolBoardLayout.ChalkWidth,
                    PoolBoardLayout.ChalkHeight)).color = Paper;
                Image bar = OutsideScreen.Add<Image>("Left", _chalk, Vector2.zero, new Vector2(1f,
                    PoolBoardLayout.ChalkHeight - 2 * PoolBoardLayout.ChalkEdge));
                bar.color = Blue;
                _chalkLeft = bar.rectTransform;
            }
            if (!_chalk.gameObject.activeSelf)
            {
                _chalk.gameObject.SetActive(true);
            }
            Hang(_chalk, PoolBoardLayout.ChalkUp);
            float wide = PoolBoardLayout.Chalk(left, out float middle);
            if (Math.Abs(_chalkLeft.sizeDelta.x - wide) > 0.5f)
            {
                _chalkLeft.sizeDelta = new Vector2(wide, _chalkLeft.sizeDelta.y);
                _chalkLeft.anchoredPosition = new Vector2(middle, 0f);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static RawImage Round(string name, Transform root, Vector2 at, float size, Color seen)
    {
        RawImage image = OutsideScreen.Add<RawImage>(name, root, at, new Vector2(size, size));
        image.texture = _dot;
        image.color = seen;
        return image;
    }

    public static void Clear()
    {
        MadeAbove.Drop();
        Made.Drop();
        _root = _above = _chalk = null;
        _chalkLeft = null;
        _table = null;
        _like = null;
        _dot = null;
        _now = _written = default;
        _hasNow = _isAboveBroken = _isAboard = false;
        _alarm = _told = null;
        _seconds = -1;
        Array.Clear(Boards, 0, Boards.Length);
        Array.Clear(Dots, 0, Dots.Length);
        Array.Clear(Stripes, 0, Stripes.Length);
    }
}
