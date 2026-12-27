using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy.Tennis;

/// <summary>
/// The two boards, one above each end. You read the one above your friend's head: your own name and points are on its
/// left. Nothing is written anew before something has changed.
/// </summary>
internal static class TennisBoard
{
    // Not constants, so they can be tried out while the game runs. Metres from the middle of the table, and degrees.
    private static float _along = 2.55f, _up = 1.62f, _lean = 12f;

    private static readonly Color Paper = new(0.020f, 0.042f, 0.060f, 0.94f), Edge = new(0.20f, 0.42f, 0.52f, 0.8f),
        Letters = new(0.90f, 0.95f, 0.97f), Quiet = new(0.55f, 0.68f, 0.74f), Won = new(0.45f, 0.88f, 1f), Red = new(0.62f, 0.09f, 0.07f, 1f);

    private static readonly HookGuard Guard = new("the score board at the tennis table");
    private static readonly TennisMade Made = new();

    /// <summary>One board. Its reader stands at the other end.</summary>
    private sealed class Board
    {
        public Side Reader;
        public GameObject Numbers, Alarm;
        public TextMeshProUGUI LeftName, RightName, LeftPoints, RightPoints, Games, GamesWord, Count, Main, Small, AlarmText;
        public RawImage LeftServe, RightServe;
    }

    /// <summary>All that a board shows, to see whether anything is new.</summary>
    private struct Shown
    {
        public IReferee Referee;
        public Phase Phase;
        public ScoreNow Score;
        public Call Call;
        public int Strokes;
        public bool IsSecond;
        public string NameA, NameB, Extra;

        public bool Is(in Shown other) =>
            ReferenceEquals(Referee, other.Referee) && Phase == other.Phase && Strokes == other.Strokes && IsSecond == other.IsSecond
            && Score.A == other.Score.A && Score.B == other.Score.B && Score.GamesA == other.Score.GamesA && Score.GamesB == other.Score.GamesB
            && Score.Server == other.Score.Server && Score.Winner == other.Score.Winner && Score.IsOver == other.Score.IsOver
            && Call.Verdict == other.Call.Verdict && Call.For == other.Call.For && Call.Why == other.Call.Why
            && NameA == other.NameA && NameB == other.NameB && Extra == other.Extra;
    }

    private static readonly Board[] Boards = new Board[2];
    private static Transform _root;
    private static Shown _shown;
    private static string _alarm, _told;

    public static void Build(Transform tableRoot)
    {
        if (_root && _root.parent == tableRoot)
        {
            return;
        }
        Clear();
        try
        {
            TextMeshProUGUI like = Like(tableRoot);
            _root = Made.Thing("Boards", tableRoot).transform;
            Texture2D dot = Made.Texture("HundoBuddyTennisDot", 64, 64, TennisPaint.Disc(64, 0f), TextureWrapMode.Clamp);
            Boards[0] = Make(Side.A, like, dot);
            Boards[1] = Make(Side.B, like, dot);
            TennisFrame.Build(_root, _up, _along, _lean);
        }
        catch (Exception e)
        {
            Clear();
            Plugin.LogOnce("tennis-board", $"The score board at the tennis table can't be made, so there is none. {e}");
        }
    }

    /// <summary>A text of the ship's own displays, for its letters.</summary>
    internal static TextMeshProUGUI Like(Transform inShip)
    {
        SubRoot ship = inShip.GetComponentInParent<SubRoot>();
        CyclopsHelmHUDManager helm = ship ? ship.GetComponentInChildren<CyclopsHelmHUDManager>(true) : null;
        return helm && helm.depthText ? helm.depthText : HandReticle.main.compTextHand;
    }

    private static Board Make(Side reader, TextMeshProUGUI like, Texture2D dot)
    {
        var board = new Board { Reader = reader };
        float way = reader == Side.A ? 1f : -1f; // A stands at the end below 0, so his board is at the other one.
        GameObject thing = Made.Thing("Board", _root);
        thing.transform.localPosition = new Vector3(0f, _up, way * _along);
        thing.transform.localRotation = Quaternion.Euler(-_lean, reader == Side.A ? 0f : 180f, 0f);
        thing.transform.localScale = Vector3.one * 0.001f;
        Transform root = Canvas(thing, TennisBoardLayout.Width, TennisBoardLayout.Height);
        OutsideScreen.Add<Image>("Paper", root, Vector2.zero, new Vector2(TennisBoardLayout.Width, TennisBoardLayout.Height)).color = Paper;
        foreach (int side in new[] { -1, 1 })
        {
            OutsideScreen.Add<Image>("Edge", root, new Vector2(0f, side * (TennisBoardLayout.Height - TennisBoardLayout.Line) / 2f),
                new Vector2(TennisBoardLayout.Width, TennisBoardLayout.Line)).color = Edge;
        }

        GameObject numbers = board.Numbers = new GameObject("Numbers", typeof(RectTransform));
        numbers.transform.SetParent(root, false);
        board.LeftName = Text("LeftName", root, TennisBoardLayout.Name, like, Letters, 1f);
        board.RightName = Text("RightName", root, TennisBoardLayout.Name, like, Letters, -1f);
        board.LeftPoints = Text("LeftPoints", numbers.transform, TennisBoardLayout.Points, like, Letters, 1f);
        board.RightPoints = Text("RightPoints", numbers.transform, TennisBoardLayout.Points, like, Letters, -1f);
        board.Games = Text("Games", numbers.transform, TennisBoardLayout.Games, like, Letters, 1f);
        board.GamesWord = Text("GamesWord", numbers.transform, TennisBoardLayout.GamesWord, like, Quiet, 1f);
        board.GamesWord.text = "Games";
        board.LeftServe = Dot(numbers.transform, dot, 1f);
        board.RightServe = Dot(numbers.transform, dot, -1f);
        board.Count = Text("Count", root, TennisBoardLayout.Count, like, Letters, 1f);
        board.Main = Text("Main", root, TennisBoardLayout.Main, like, Letters, 1f);
        board.Small = Text("Small", root, TennisBoardLayout.Small, like, Quiet, 1f);
        numbers.SetActive(false); // Until there is a score.

        TennisBoardLayout.Spot band = TennisBoardLayout.Alarm;
        Image alarm = OutsideScreen.Add<Image>("Alarm", root, new Vector2(band.X, band.Y), new Vector2(band.Width, band.Height));
        alarm.color = Red;
        board.Alarm = alarm.gameObject;
        board.AlarmText = Text("AlarmText", alarm.transform, new TennisBoardLayout.Spot(0f, 0f, band.Width - 60f, band.Height, band.Letters),
            like, Color.white, 1f);
        board.Alarm.SetActive(false);
        return board;
    }

    /// <summary>A flat sheet in the ship that can be written on. Nothing can be pointed at on it.</summary>
    internal static Transform Canvas(GameObject thing, float width, float height)
    {
        Canvas canvas = thing.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal
            | AdditionalCanvasShaderChannels.Tangent; // What the letters need.
        ((RectTransform)thing.transform).sizeDelta = new Vector2(width, height);
        return thing.transform;
    }

    /// <summary>A line that gets smaller when it doesn't fit. Names may have anything in them, so nothing in it is a command.</summary>
    internal static TextMeshProUGUI Text(string name, Transform root, TennisBoardLayout.Spot spot, TextMeshProUGUI like, Color color, float side,
        bool isWrapped = false)
    {
        TextMeshProUGUI text = OutsideScreen.AddText(name, root, like);
        text.rectTransform.anchoredPosition = new Vector2(side * spot.X, spot.Y);
        // A text also gets smaller when it is too high for its place, and a line is higher than its letters.
        text.rectTransform.sizeDelta = new Vector2(spot.Width, isWrapped ? spot.Height : 1.5f * spot.Letters);
        text.enableWordWrapping = isWrapped;
        text.fontSize = text.fontSizeMax = spot.Letters;
        text.fontSizeMin = spot.Letters * 0.45f;
        text.enableAutoSizing = true;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.alignment = TextAlignmentOptions.Center;
        text.color = color;
        text.richText = false;
        text.text = "";
        return text;
    }

    internal static void Put(RectTransform thing, TennisBoardLayout.Spot at)
    {
        thing.anchoredPosition = new Vector2(at.X, at.Y);
        thing.sizeDelta = new Vector2(at.Width, at.Height);
    }

    private static RawImage Dot(Transform root, Texture2D dot, float side)
    {
        TennisBoardLayout.Spot spot = TennisBoardLayout.Serve;
        RawImage image = OutsideScreen.Add<RawImage>("Serve", root, new Vector2(side * spot.X, spot.Y), new Vector2(spot.Width, spot.Height));
        image.texture = dot;
        image.color = Won;
        return image;
    }

    /// <summary>May be called as often as you like.</summary>
    /// <param name="extraLine">Something small besides: how fast the last ball was, the record in the warm-up. Or null.</param>
    public static void Show(IReferee referee, string nameA, string nameB, string extraLine)
    {
        if (!_root || referee == null || !Guard.On)
        {
            return;
        }
        try
        {
            var now = new Shown
            {
                Referee = referee, Phase = referee.Phase, Score = referee.Score, Call = referee.LastCall, Strokes = referee.Strokes,
                IsSecond = referee.IsSecondServe, NameA = nameA, NameB = nameB, Extra = extraLine,
            };
            if (now.Is(in _shown))
            {
                return;
            }
            bool isMatch = referee.Rules.Mode == PlayMode.Match;
            if (referee.Rules.Mode != PlayMode.Machine && now.Strokes > _shown.Strokes)
            {
                TennisSound.Rally(now.Strokes);
            }
            _shown = now;
            _told = null;
            TennisWords.Lines lines = TennisWords.Say(referee, nameA, nameB, Referee.Text(now.Call.Why), extraLine);
            foreach (Board board in Boards)
            {
                Write(board, in now, in lines, isMatch);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>One line and nothing else, for somebody who only looks on. May be called as often as you like.</summary>
    public static void Tell(string line)
    {
        if (!_root || line == _told || !Guard.On)
        {
            return;
        }
        try
        {
            _told = line;
            _shown = default;
            foreach (Board board in Boards)
            {
                board.LeftName.text = board.RightName.text = board.Count.text = board.Small.text = "";
                board.Main.text = line;
                board.Numbers.SetActive(false);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void Write(Board board, in Shown now, in TennisWords.Lines lines, bool isMatch)
    {
        bool isA = board.Reader == Side.A;
        Side own = board.Reader, other = isA ? Side.B : Side.A;
        ScoreNow score = now.Score;
        board.LeftName.text = isA ? now.NameA : now.NameB;
        board.RightName.text = isA ? now.NameB : now.NameA;
        board.Main.text = lines.Main ?? "";
        board.Small.text = lines.Small ?? "";
        board.Numbers.SetActive(isMatch);
        board.Count.text = !isMatch && now.Strokes > 1 ? TennisWords.Number(now.Strokes) : "";
        if (!isMatch)
        {
            return;
        }
        bool isPoint = now.Phase == Phase.Called && now.Call.Verdict == Verdict.Point;
        // When the match is over the points are back at 0:0, and the big numbers say how it ended.
        int left = isA ? score.A : score.B, right = isA ? score.B : score.A;
        int leftGames = isA ? score.GamesA : score.GamesB, rightGames = isA ? score.GamesB : score.GamesA;
        board.LeftPoints.text = TennisWords.Number(score.IsOver ? leftGames : left);
        board.RightPoints.text = TennisWords.Number(score.IsOver ? rightGames : right);
        board.LeftPoints.color = score.IsOver ? score.Winner == own ? Won : Letters : isPoint && now.Call.For == own ? Won : Letters;
        board.RightPoints.color = score.IsOver ? score.Winner == other ? Won : Letters : isPoint && now.Call.For == other ? Won : Letters;
        board.Games.text = score.IsOver ? "" : $"{leftGames}:{rightGames}";
        board.LeftServe.enabled = !score.IsOver && score.Server == own;
        board.RightServe.enabled = !score.IsOver && score.Server == other;
    }

    /// <summary>A red line over everything else, until null comes.</summary>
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

    public static void Clear()
    {
        TennisFrame.Clear();
        Made.Drop();
        _root = null;
        _shown = default;
        _alarm = _told = null;
        Boards[0] = Boards[1] = null;
    }
}
