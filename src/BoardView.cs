using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// Draws the game on one table: the board in the middle, the same for everyone, and your own panel in front of you.
///
/// The board and its pieces are real things (see BoardPieces). Until those are ready, flat pictures stand in for them. The
/// rest lies or stands on canvases without a raycaster. Nothing here has anything to bump into, so nothing of it gets in the
/// way of the laser or of the game's own buttons. BoardPointing works out what a finger or the laser is on, and measures it
/// on the canvas of the board, which stays where it is. One unit is one millimetre.
/// </summary>
internal sealed class BoardView
{
    private const float Unit = 0.001f, AboveTop = 0.012f, Lean = 8f;
    private const int RowsAndOne = FourInARow.Rows + 1;

    private static readonly Color Dark = new(0.01f, 0.05f, 0.08f, 0.82f), Glass = new(0.03f, 0.16f, 0.22f, 0.45f);
    private static readonly Color Lines = new(0.45f, 0.85f, 1f, 0.75f), Letters = new(0.88f, 0.95f, 0.97f);
    private static readonly Color Key = new(0.08f, 0.32f, 0.42f, 0.95f), KeyOff = new(0.06f, 0.14f, 0.18f, 0.7f);
    private static readonly Color KeyLit = new(0.2f, 0.62f, 0.76f, 1f);
    private static readonly Color[] Sides = { new(1f, 0.67f, 0.22f), new(0.3f, 0.78f, 1f) };

    private sealed class Piece
    {
        public Image Image;
        public Vector2 Place;
        public float Since, From; // When it began to fall, and from how high.
    }

    private sealed class PanelKey
    {
        public BoardLayout.Spot Spot;
        public Image Card, Icon;
        public TextMeshProUGUI Label;
        public bool Works;
        public float LitUntil;
    }

    private readonly GameObject _root;
    private readonly Transform _pivot;
    private readonly List<Piece> _pieces = new();
    private readonly List<PanelKey> _keys = new();
    private readonly List<BoardLayout.Spot> _spots;
    private readonly float _panelAt, _step;
    private RectTransform _board, _panel, _signs;
    private GameObject _under, _over; // The flat pictures of the board, below and above what lights up on it.
    private BoardPieces _real;
    private TextMeshProUGUI _status, _score;
    private Image _mark, _hover, _dot, _dotBehind;
    private readonly Image[] _shown = new Image[2], _back = new Image[2];
    private readonly Image[] _rounds = new Image[2 * Signs.Wins];
    private BoardState _state;
    private ulong _line;
    private int _facing = -1, _hovered = -1;
    private float _hoverUntil;
    private bool _moving, _isLastDue;

    public readonly BoardGame Game;

    /// <summary>False once the table is gone, because it takes the board along.</summary>
    public bool Exists => _root;

    /// <summary>The way the board is turned. Another one needs a new view.</summary>
    public readonly byte Turned;

    public BoardView(Transform table, BoardSurface surface, BoardState state)
    {
        Game = state.Game;
        Turned = state.Turned;
        _panelAt = surface.PanelAt;
        _step = surface.Step;
        _spots = BoardLayout.Buttons(Game);
        _root = new GameObject("HundoBuddy board") { layer = table.gameObject.layer };
        _root.transform.SetParent(table, false);
        _root.transform.localPosition = surface.Middle;
        _root.transform.localRotation = Quaternion.Euler(0f, Turned * 45f, 0f);
        _pivot = new GameObject("Side").transform;
        _pivot.SetParent(_root.transform, false);
        switch (Game)
        {
            case BoardGame.Noughts:
                BuildSquares();
                break;
            case BoardGame.Four:
                BuildRack();
                break;
            case BoardGame.Signs:
                BuildSigns();
                break;
        }
        BuildPanel();
    }

    public void Remove()
    {
        _real?.Remove();
        _real = null;
        if (_root)
        {
            UnityEngine.Object.Destroy(_root);
        }
    }

    // ---------- Building ----------

    private RectTransform Sheet(string name, Transform parent, Vector3 place, Quaternion turn, Vector2 size)
    {
        var sheet = new GameObject(name, typeof(RectTransform), typeof(Canvas)) { layer = _root.layer };
        sheet.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)sheet.transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = size;
        rect.localPosition = place;
        rect.localRotation = turn;
        rect.localScale = Vector3.one * Unit;
        return rect;
    }

    private T Add<T>(string name, Transform parent, Vector2 at, Vector2 size) where T : Graphic
    {
        var made = new GameObject(name, typeof(RectTransform)) { layer = _root.layer };
        var rect = (RectTransform)made.transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = at;
        rect.sizeDelta = size;
        T graphic = made.AddComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    private Image Picture(string name, Transform parent, BoardPicture picture, Color colour, Vector2 at, Vector2 size)
    {
        Image image = Add<Image>(name, parent, at, size);
        image.sprite = BoardPictures.Get(picture);
        image.color = colour;
        if (picture == BoardPicture.Card || picture == BoardPicture.Bar)
        {
            image.type = Image.Type.Sliced; // The corners keep their size.
            image.pixelsPerUnitMultiplier = picture == BoardPicture.Card ? 2f : 126f / Mathf.Min(size.x, size.y);
        }
        return image;
    }

    private TextMeshProUGUI Text(string name, Transform parent, float size, Vector2 at, Vector2 area)
    {
        TextMeshProUGUI text = Add<TextMeshProUGUI>(name, parent, at, area);
        text.font = HandReticle.main.compTextHand.font;
        text.fontSize = size;
        text.color = Letters;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Truncate;
        return text;
    }

    private void BuildSquares()
    {
        const float wide = 3f * BoardLayout.Square;
        _board = Sheet("Board", _root.transform, new Vector3(0f, AboveTop, 0f), Quaternion.Euler(90f, 0f, 0f), new Vector2(wide, wide));
        _under = Group("Flat");
        Transform under = _under.transform;
        Picture("Back", under, BoardPicture.Card, Dark, Vector2.zero, new Vector2(wide + 16f, wide + 16f));
        for (int i = 0; i < 2; i++)
        {
            float at = (i - 0.5f) * BoardLayout.Square;
            Picture("Line", under, BoardPicture.Bar, Lines, new Vector2(at, 0f), new Vector2(26f, wide));
            Picture("Line", under, BoardPicture.Bar, Lines, new Vector2(0f, at), new Vector2(wide, 26f));
        }
        _hover = Picture("Hover", _board, BoardPicture.Card, Color.clear, Vector2.zero, Vector2.one * (BoardLayout.Square - 14f));
        _over = Group("Flat pieces");
        for (int square = 0; square < Noughts.Squares; square++)
        {
            AddPiece(BoardLayout.SquareMiddle(square), 90f);
        }
        _dot = Picture("Last", _board, BoardPicture.Bar, Color.clear, Vector2.zero, new Vector2(24f, 24f));
    }

    private void BuildRack()
    {
        const float wide = FourInARow.Columns * BoardLayout.Pitch, high = FourInARow.Rows * BoardLayout.Pitch;
        _board = Sheet("Rack", _root.transform, Vector3.zero, Quaternion.identity, new Vector2(wide, high));
        Vector2 middle = new(0f, BoardLayout.RackFoot + high / 2f);
        _under = Group("Flat");
        Picture("Back", _under.transform, BoardPicture.Card, Glass, middle, new Vector2(wide + 14f, high + 14f));
        Picture("Foot", _under.transform, BoardPicture.Bar, Lines, new Vector2(0f, BoardLayout.RackFoot - 9f), new Vector2(wide + 40f, 30f));
        _hover = Picture("Hover", _board, BoardPicture.Card, Color.clear, middle, new Vector2(BoardLayout.Pitch - 4f, high + 4f));
        _over = Group("Flat pieces");
        for (int i = 0; i < FourInARow.Columns * RowsAndOne; i++)
        {
            Vector2 at = BoardLayout.HoleMiddle(i / RowsAndOne, i % RowsAndOne);
            if (i % RowsAndOne < FourInARow.Rows)
            {
                Picture("Hole", _over.transform, BoardPicture.Hole, new Color(0.45f, 0.85f, 1f, 0.5f), at, Vector2.one * (BoardLayout.Pitch - 3f));
            }
        }
        // In the same order as the bits, with one that is never used on top of each column.
        for (int i = 0; i < FourInARow.Columns * RowsAndOne; i++)
        {
            AddPiece(BoardLayout.HoleMiddle(i / RowsAndOne, i % RowsAndOne), BoardLayout.Pitch + 6f);
        }
        _dot = Picture("Last", _board, BoardPicture.Bar, Color.clear, Vector2.zero, new Vector2(24f, 24f));
    }

    private GameObject Group(string name)
    {
        var group = new GameObject(name, typeof(RectTransform)) { layer = _root.layer };
        group.transform.SetParent(_board, false);
        return group;
    }

    /// <summary>The real board takes the place of the flat pictures as soon as it is ready. What is on it is there at once.</summary>
    private void PutUpReal(float now)
    {
        _real = BoardPieces.Make(Game, _root.transform);
        if (_real == null)
        {
            return;
        }
        _under.SetActive(false);
        _over.SetActive(false);
        if (Game == BoardGame.Four)
        {
            // On the face of the disc, for whoever sits on either side. Between the two sides of the frame one sees what
            // lights up only through the holes, so it may be stronger.
            _dotBehind = Picture("Last behind", _board, BoardPicture.Bar, Color.clear, Vector2.zero, Vector2.one * 12f);
            _dot.rectTransform.sizeDelta = Vector2.one * 12f;
            Lift(_dot, BoardPoses.DiscThick / Unit + 0.6f);
            Lift(_dotBehind, -BoardPoses.DiscThick / Unit - 0.6f);
        }
        else
        {
            // The whole square, because a cross covers its middle and a ring everything else.
            _dot.sprite = BoardPictures.Get(BoardPicture.Card);
            _dot.pixelsPerUnitMultiplier = 2f;
            _dot.rectTransform.sizeDelta = _hover.rectTransform.sizeDelta;
        }
        _real.Show(_state, _line, animate: false, now);
        ShowLast();
    }

    private static void Lift(Image image, float millimetres)
    {
        Vector3 at = image.rectTransform.localPosition;
        image.rectTransform.localPosition = new Vector3(at.x, at.y, -millimetres);
    }

    private void AddPiece(Vector2 at, float size)
    {
        Image image = Picture("Piece", _over.transform, BoardPicture.Disc, Color.white, at, new Vector2(size, size));
        image.gameObject.SetActive(false);
        _pieces.Add(new Piece { Image = image, Place = at });
    }

    /// <summary>Two large signs, yours on the left. They hang in the middle and turn to you like the panel.</summary>
    private void BuildSigns()
    {
        _signs = Sheet("Signs", _pivot, new Vector3(0f, 0.2f, 0f), Quaternion.identity, new Vector2(400f, 260f));
        for (int i = 0; i < 2; i++)
        {
            float x = i == 0 ? -95f : 95f;
            _back[i] = Picture("Back", _signs, BoardPicture.Card, Glass, new Vector2(x, 20f), new Vector2(176f, 200f));
            _shown[i] = Picture("Sign", _signs, BoardPicture.Rock, Color.white, new Vector2(x, 32f), new Vector2(150f, 150f));
            for (int round = 0; round < Signs.Wins; round++)
            {
                _rounds[i * Signs.Wins + round] = Picture("Round", _signs, BoardPicture.Disc, Color.white,
                    new Vector2(x + (round - 1) * 34f, -62f), new Vector2(30f, 30f));
            }
        }
    }

    private void BuildPanel()
    {
        const float wide = BoardLayout.PanelWidth, high = BoardLayout.PanelHeight;
        float above = AboveTop + 0.5f * high * Unit * Mathf.Sin(Lean * Mathf.Deg2Rad);
        _panel = Sheet("Panel", _pivot, new Vector3(0f, above, -_panelAt), Quaternion.Euler(90f - Lean, 0f, 0f), new Vector2(wide, high));
        Picture("Back", _panel, BoardPicture.Card, Dark, Vector2.zero, new Vector2(wide, high));
        BoardLayout.Spot words = BoardLayout.WordsSpot;
        bool pieces = Game == BoardGame.Noughts || Game == BoardGame.Four;
        float left = pieces ? 44f : 0f;
        _status = Text("Status", _panel, 23f, new Vector2(words.X + left / 2f, words.Y + 9f), new Vector2(words.Width - left, 34f));
        _score = Text("Score", _panel, 17f, new Vector2(words.X + left / 2f, words.Y - 18f), new Vector2(words.Width - left, 24f));
        _status.enableAutoSizing = true; // Names can be long.
        _status.fontSizeMin = 13f;
        _status.fontSizeMax = 23f;
        if (pieces)
        {
            _mark = Picture("Turn", _panel, BoardPicture.Disc, Color.clear, new Vector2(words.X - words.Width / 2f + 24f, words.Y), Vector2.one * 48f);
        }
        foreach (BoardLayout.Spot spot in _spots)
        {
            var at = new Vector2(spot.X, spot.Y);
            var key = new PanelKey { Spot = spot, Card = Picture("Key", _panel, BoardPicture.Card, Key, at, new Vector2(spot.Width, spot.Height)) };
            BoardPicture? icon = Icon(spot.Button);
            float words2 = icon == null ? spot.Height - 4f : 32f;
            if (icon != null)
            {
                key.Icon = Picture("Icon", _panel, icon.Value, Letters, at + new Vector2(0f, 14f), Vector2.one * 52f);
            }
            key.Label = Text("Label", _panel, 14f, icon == null ? at : at + new Vector2(0f, -(spot.Height - words2) / 2f + 2f),
                new Vector2(spot.Width - 6f, words2));
            _keys.Add(key);
        }
    }

    private static BoardPicture? Icon(BoardButton button) => button switch
    {
        BoardButton.Noughts => BoardPicture.Cross,
        BoardButton.Four => BoardPicture.Disc,
        BoardButton.Signs => BoardPicture.Scissors,
        BoardButton.Rock => BoardPicture.Rock,
        BoardButton.Paper => BoardPicture.Paper,
        BoardButton.Scissors => BoardPicture.Scissors,
        _ => null,
    };

    // ---------- Showing a game ----------

    /// <summary>Shows a newer version of the game. A new piece drops into place.</summary>
    /// <param name="mine">The side of whoever looks, or -1.</param>
    /// <param name="picked">In rock, paper, scissors: your own sign, as long as the other one hasn't come.</param>
    public void Show(BoardState state, int mine, HandSign picked, bool theyPicked, bool animate, float now)
    {
        ulong before = _state.AllStones;
        _state = state;
        _line = BoardPlay.Line(state);
        for (int i = 0; i < _pieces.Count; i++)
        {
            Piece piece = _pieces[i];
            bool there = Stones.Has(state.AllStones, i);
            if (piece.Image.gameObject.activeSelf != there)
            {
                piece.Image.gameObject.SetActive(there);
            }
            if (!there)
            {
                continue;
            }
            int side = Stones.Has(state.FirstStones, i) ? 0 : 1;
            piece.Image.sprite = BoardPictures.Get(Shape(side));
            Color colour = Sides[side];
            colour.a = _line != 0 && !Stones.Has(_line, i) ? 0.3f : 1f;
            piece.Image.color = colour;
            if (animate && !Stones.Has(before, i))
            {
                piece.Since = now;
                piece.From = Game == BoardGame.Four ? (FourInARow.Rows - i % RowsAndOne) * BoardLayout.Pitch : 0f;
                _moving = true;
            }
        }
        _real?.Show(state, _line, animate, now);
        ShowLast();
        if (Game == BoardGame.Signs)
        {
            ShowSigns(mine == 1 ? 1 : 0, picked, theyPicked);
        }
        if (_mark)
        {
            int turn = BoardPlay.Turn(state);
            _mark.color = turn == BoardPlay.Nobody ? Color.clear : Sides[turn];
            _mark.sprite = BoardPictures.Get(Shape(Mathf.Max(0, turn)));
        }
    }

    private BoardPicture Shape(int side) =>
        Game == BoardGame.Four ? BoardPicture.Disc : side == 0 ? BoardPicture.Cross : BoardPicture.Ring;

    private void ShowLast()
    {
        if (!_dot)
        {
            return;
        }
        _isLastDue = _real != null && _real.Set.IsMoving; // Once it has landed.
        bool any = _state.AllStones != 0 && _line == 0 && !_isLastDue;
        _dot.color = any ? new Color(1f, 1f, 1f, _real != null && Game == BoardGame.Noughts ? 0.13f : 0.9f) : Color.clear;
        if (_dotBehind)
        {
            _dotBehind.color = _dot.color;
        }
        if (any)
        {
            int at = Game == BoardGame.Four
                ? FourInARow.Place(_state.Last, Mathf.Max(0, FourInARow.Height(_state.AllStones, _state.Last) - 1)) : _state.Last;
            // On a disc it sits in the middle, beside a flat cross or ring in the corner.
            _dot.rectTransform.anchoredPosition = _pieces[at].Place + (Game == BoardGame.Four || _real != null ? Vector2.zero : new Vector2(36f, 36f));
            if (_dotBehind)
            {
                _dotBehind.rectTransform.anchoredPosition = _pieces[at].Place;
            }
        }
    }

    private void ShowSigns(int left, HandSign picked, bool theyPicked)
    {
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? left : 1 - left;
            HandSign sign = side == 0 ? _state.FirstSign : _state.SecondSign;
            bool waiting = i == 0 ? picked != HandSign.None : theyPicked;
            bool either = picked != HandSign.None || theyPicked;
            if (either)
            {
                sign = i == 0 ? picked : HandSign.None; // The next round has begun.
            }
            int better = Signs.Compare(_state.FirstSign, _state.SecondSign);
            bool won = !either && better != 0 && (better > 0) == (side == 0);
            _shown[i].enabled = sign != HandSign.None;
            _shown[i].sprite = BoardPictures.Get(BoardPictures.Of(sign));
            Color colour = Sides[side];
            colour.a = !either && better != 0 && !won ? 0.35f : 1f;
            _shown[i].color = colour;
            _back[i].color = waiting || won ? new Color(colour.r * 0.35f, colour.g * 0.35f, colour.b * 0.35f, 0.7f) : Glass;
            for (int round = 0; round < Signs.Wins; round++)
            {
                Color dot = Sides[side];
                dot.a = round < (side == 0 ? _state.FirstRounds : _state.SecondRounds) ? 1f : 0.15f;
                _rounds[i * Signs.Wins + round].color = dot;
            }
        }
    }

    public void Say(string status, string score)
    {
        if (_status.text != status)
        {
            _status.text = status;
        }
        if (_score.text != score)
        {
            _score.text = score;
        }
    }

    /// <summary>What a button says, and whether it does anything now.</summary>
    public void SetKeys(bool computerPlays, Func<BoardButton, bool> works)
    {
        foreach (PanelKey key in _keys)
        {
            key.Works = works(key.Spot.Button);
            key.Label.text = BoardWords.Label(key.Spot.Button, computerPlays);
            key.Label.alpha = key.Works ? 1f : 0.4f;
            if (key.Icon)
            {
                key.Icon.color = new Color(Letters.r, Letters.g, Letters.b, key.Works ? 1f : 0.4f);
            }
        }
    }

    // ---------- Every frame ----------

    /// <param name="eyes">Where whoever looks is, in the world.</param>
    /// <param name="near">Whether they are near enough to play. Others only see the board.</param>
    public void Tick(Vector3 eyes, bool near, float now)
    {
        Vector3 from = _root.transform.InverseTransformPoint(eyes);
        int facing = BoardLayout.Facing(Mathf.Atan2(-from.x, -from.z) * Mathf.Rad2Deg, _facing, _step);
        if (facing != _facing)
        {
            _facing = facing;
            _pivot.localRotation = Quaternion.Euler(0f, facing * 45f, 0f);
        }
        if (_panel.gameObject.activeSelf != near)
        {
            _panel.gameObject.SetActive(near);
        }
        if (near)
        {
            foreach (PanelKey key in _keys)
            {
                key.Card.color = !key.Works ? KeyOff : now < key.LitUntil ? KeyLit : Key;
            }
        }
        if (_hovered >= 0 && now >= _hoverUntil)
        {
            _hovered = -1;
            _hover.color = Color.clear;
        }
        if (_real != null)
        {
            _real.Tick(now);
            if (_isLastDue && !_real.Set.IsMoving)
            {
                ShowLast();
            }
            return;
        }
        if (_board)
        {
            PutUpReal(now);
        }
        if (_moving || _line != 0)
        {
            Move(now);
        }
    }

    private void Move(float now)
    {
        _moving = false;
        float beat = 1f + 0.07f * Mathf.Sin(now * 6f);
        for (int i = 0; i < _pieces.Count; i++)
        {
            Piece piece = _pieces[i];
            if (!piece.Image.gameObject.activeSelf)
            {
                continue;
            }
            float since = now - piece.Since;
            float high = Game == BoardGame.Four ? BoardLayout.Fall(since, piece.From) : 0f;
            float large = Game == BoardGame.Four ? 1f : 1f + 0.6f * Mathf.Clamp01(1f - since / 0.16f);
            _moving |= since < 2f && (high > 0f || large > 1f);
            piece.Image.rectTransform.anchoredPosition = piece.Place + new Vector2(0f, high);
            piece.Image.rectTransform.localScale = Vector3.one * (Stones.Has(_line, i) ? beat : large);
        }
    }

    /// <summary>Lights up what a finger or the laser is on. Say it every frame, because it goes out by itself.</summary>
    /// <param name="place">The square or column where a piece of yours can go, or -1.</param>
    public void Hover(int place, BoardButton button, float now)
    {
        foreach (PanelKey key in _keys)
        {
            if (key.Works && key.Spot.Button == button)
            {
                key.LitUntil = Mathf.Max(key.LitUntil, now + 0.05f);
            }
        }
        if (place < 0 || !_hover)
        {
            return;
        }
        _hoverUntil = now + 0.05f;
        if (place != _hovered)
        {
            _hovered = place;
            Color colour = Sides[Mathf.Max(0, BoardPlay.Turn(_state))];
            colour.a = _real != null && Game == BoardGame.Four ? 0.55f : 0.28f;
            _hover.color = colour;
            _hover.rectTransform.anchoredPosition = Game == BoardGame.Noughts ? BoardLayout.SquareMiddle(place)
                : new Vector2(BoardLayout.HoleMiddle(place, 0f).x, _hover.rectTransform.anchoredPosition.y);
        }
    }

    public void Pressed(BoardButton button, float now)
    {
        foreach (PanelKey key in _keys)
        {
            if (key.Spot.Button == button)
            {
                key.LitUntil = now + 0.2f;
            }
        }
    }

    // ---------- What is where ----------

    /// <summary>The board, for a finger or the laser: x and y in millimetres, z through it, away from whoever looks.</summary>
    public bool OnBoard(Vector3 world, out Vector3 at) => On(_board, world, out at);

    public bool OnPanel(Vector3 world, out Vector3 at) => On(_panel, world, out at);

    private static bool On(RectTransform sheet, Vector3 world, out Vector3 at)
    {
        at = sheet && sheet.gameObject.activeInHierarchy ? sheet.InverseTransformPoint(world) : default;
        return sheet && sheet.gameObject.activeInHierarchy;
    }

    /// <summary>The rack stands between you, and either of you sees it from the front.</summary>
    public bool BoardHasTwoSides => Game == BoardGame.Four;

    /// <summary>The square or the column at this place, or -1.</summary>
    public int PlaceAt(Vector3 onBoard) =>
        Game == BoardGame.Noughts ? BoardLayout.SquareAt(onBoard.x, onBoard.y)
        : Game == BoardGame.Four ? BoardLayout.ColumnAt(onBoard.x, onBoard.y) : -1;

    public BoardButton ButtonAt(Vector3 onPanel) => BoardLayout.ButtonAt(_spots, onPanel.x, onPanel.y);

    // ---------- The real pieces ----------

    /// <summary>Null while the game is drawn flat.</summary>
    public PieceSet Pieces => _real?.Set;

    /// <summary>From the world into the axes of the board, in metres.</summary>
    public PiecePose ToBoard(Vector3 place, Quaternion turn) =>
        new(_root.transform.InverseTransformPoint(place), Quaternion.Inverse(_root.transform.rotation) * turn);

    public Quaternion ToWorld(Quaternion turn) => _root.transform.rotation * turn;
}
