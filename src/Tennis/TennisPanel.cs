using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy.Tennis;

internal enum PanelButton : byte
{
    None, Friendly, Club, Strong, Machine, PlayForPoints, Yes, NotYet, SitsWrong, Lower, Higher, StandHere,
    TimeOut, WrongCall, PlayAgain, MyPoint, FriendsPoint, Back, Ready, Again, WarmUp, GoOn, AllFree, Leave, GameMenu,
    Keep, Undo, Reset, NextPage, BuzzEarlier, BuzzLater, SoundEarlier, SoundLater, BatLess, BatMore,
    PenGrip, FistGrip, IServe, IReceive, OtherEnd,
    Surroundings, Pool, // On the strip below the panel. From 100 on they belong to a guest of the hall.
}

/// <summary>
/// The small board with big buttons beside you. The laser is off while you play, so a finger presses them, or the end of
/// the bat's handle when the other controller is away. During a rally it can hardly be seen and does nothing.
///
/// A ring fills up on it while Y or B is held for the game's menu. That works in a rally, too, so the ring stays bright.
/// </summary>
internal static class TennisPanel
{
    private const float LitFor = 0.18f, DimSpeed = 5f;
    internal const float DimTo = 0.15f;

    private static readonly HookGuard Guard = new("the panel at the tennis table");
    private static readonly TennisMade Made = new();
    private static readonly TennisPanelLayout Layout = new();
    private static readonly FingerPress Press = new();
    private static readonly PanelPatience Patience = new();
    private const float ReachFrom = 200f; // Millimetres in front of a button.

    private sealed class Plate
    {
        public Image Box;
        public TextMeshProUGUI Text;
        public float LitUntil;
        public Color Color;
    }

    // The six places, the two corners at the top, and the two buttons below.
    private static readonly Plate[] Plates = new Plate[TennisPanelLayout.BelowRight + 1];

    private static Transform _root;
    private static CanvasGroup _group;
    private static TextMeshProUGUI _title;
    private static Image _ring;
    private static TextMeshProUGUI _ringText;
    private static GameObject _ringThing;
    private static string _titleShown, _ringShown;
    private static PanelButton[] _buttons = Array.Empty<PanelButton>();
    private static int _page;
    private static bool _isDim;
    private static float _at, _light = 1f; // How well it can be seen right now.
    private static float _alpha = 1f;
    private static Func<PanelButton, string> _words;
    private static Func<bool> _isLeftPressing;
    private static GameObject _strip;
    private static PanelButton _belowLeft, _belowRight;
    private static string _leftWords, _rightWords;

    /// <summary>The panel of the tennis, or of a guest who brings words, pairs and a hand of his own.</summary>
    /// <param name="words">What is written on a guest's button. Null, or an answer of null: what the tennis writes there.</param>
    /// <param name="isPair">Two of his buttons that have to stand beside each other, less on the left.</param>
    /// <param name="isLeftPressing">Which of his hands feels it when a button is pressed.</param>
    public static void Build(Transform tableRoot, Func<PanelButton, string> words = null, Func<PanelButton, PanelButton, bool> isPair = null,
        Func<bool> isLeftPressing = null)
    {
        if (_root && _root.parent == tableRoot)
        {
            return;
        }
        Clear();
        _words = words;
        _isLeftPressing = isLeftPressing;
        Layout.Pairs = isPair;
        try
        {
            TextMeshProUGUI like = TennisBoard.Like(tableRoot);
            GameObject thing = Made.Thing("Panel", tableRoot);
            Transform root = TennisBoard.Canvas(thing, TennisPanelLayout.Width, TennisPanelLayout.Height);
            _root = root; // Not before: a canvas gives its object a new transform and throws the old one away.
            _root.localScale = Vector3.one * 0.001f;
            var sheet = new GameObject("Sheet", typeof(RectTransform));
            sheet.transform.SetParent(root, false);
            _group = sheet.AddComponent<CanvasGroup>();
            _group.interactable = _group.blocksRaycasts = false;
            Fill(sheet.transform, like);
            AddRing(root, like);
            TennisLectern.Build(tableRoot);
            Place(Side.A, isOnTheLeft: true);
            thing.SetActive(false);
        }
        catch (Exception e)
        {
            Clear();
            Plugin.LogOnce("tennis-panel", $"The panel at the tennis table can't be made. Hold Y or B for the game's menu. {e}");
        }
    }

    private static void Fill(Transform sheet, TextMeshProUGUI like)
    {
        Paper(sheet, 0f, TennisPanelLayout.Width, TennisPanelLayout.Height);
        _title = TennisBoard.Text("Title", sheet, Layout.TitleSpot(0), like, WallPanel.Letters, 1f, isWrapped: true);
        _title.fontSizeMin = 9f; // A long question.
        for (int i = 0; i <= TennisPanelLayout.More; i++)
        {
            Plates[i] = AddPlate(sheet, like, i == TennisPanelLayout.Arrow ? TennisPanelLayout.BackSpot
                : i == TennisPanelLayout.More ? TennisPanelLayout.MoreSpot : Layout.SpotOf(0, i));
        }
        _strip = new GameObject("Strip", typeof(RectTransform));
        _strip.transform.SetParent(sheet, false);
        Paper(_strip.transform, TennisPanelLayout.Strip.Y, TennisPanelLayout.Strip.Width, TennisPanelLayout.Strip.Height);
        for (int i = TennisPanelLayout.BelowLeft; i <= TennisPanelLayout.BelowRight; i++)
        {
            Plates[i] = AddPlate(_strip.transform, like, Layout.BelowSpot(i));
        }
        _strip.SetActive(false);
    }

    private static void Paper(Transform sheet, float y, float width, float height)
    {
        OutsideScreen.Add<Image>("Paper", sheet, new Vector2(0f, y), new Vector2(width, height)).color = WallPanel.Paper;
        foreach (int side in new[] { -1, 1 })
        {
            OutsideScreen.Add<Image>("Edge", sheet, new Vector2(0f, y + side * height / 2f), new Vector2(width + 1.5f, 1.5f)).color = WallPanel.Edge;
            OutsideScreen.Add<Image>("Edge", sheet, new Vector2(side * width / 2f, y), new Vector2(1.5f, height)).color = WallPanel.Edge;
        }
    }

    private static Plate AddPlate(Transform sheet, TextMeshProUGUI like, TennisBoardLayout.Spot at)
    {
        Image box = OutsideScreen.Add<Image>("Button", sheet, new Vector2(at.X, at.Y), new Vector2(at.Width, at.Height));
        box.color = WallPanel.Rest;
        TextMeshProUGUI text = TennisBoard.Text("Words", box.transform, Within(at), like, WallPanel.Letters, 1f, isWrapped: true);
        box.gameObject.SetActive(false);
        return new Plate { Box = box, Text = text, Color = WallPanel.Rest };
    }

    // An image only fills up when it has a sprite, and the game has none that is a plain ring.
    private static void AddRing(Transform root, TextMeshProUGUI like)
    {
        Image back = OutsideScreen.Add<Image>("Menu", root, Vector2.zero, new Vector2(150f, 150f));
        back.sprite = Round("Disc", 0f);
        back.color = new Color(0.02f, 0.06f, 0.09f, 0.96f);
        _ringThing = back.gameObject;
        _ring = OutsideScreen.Add<Image>("Ring", back.transform, Vector2.zero, new Vector2(142f, 142f));
        _ring.sprite = Round("Ring", 0.80f);
        _ring.type = Image.Type.Filled;
        _ring.fillMethod = Image.FillMethod.Radial360;
        _ring.fillOrigin = (int)Image.Origin360.Top;
        _ring.color = WallPanel.Lit;
        var middle = new TennisBoardLayout.Spot(0f, 0f, 100f, 70f, 25f);
        _ringText = TennisBoard.Text("Words", back.transform, middle, like, WallPanel.Letters, 1f, isWrapped: true);
        Ring(null);
        _ringThing.SetActive(false);
    }

    /// <summary>What the ring says will happen. May be called every frame.</summary>
    /// <param name="words">Null: the game's menu opens, as always at the table tennis.</param>
    internal static void Ring(string words)
    {
        words ??= TennisWords.Button(PanelButton.GameMenu);
        if (_ringText && _ringShown != words)
        {
            _ringText.text = _ringShown = words;
        }
    }

    private static Sprite Round(string name, float hole)
    {
        const int Size = 128;
        Texture2D texture = Made.Texture("HundoBuddyTennis" + name, Size, Size, TennisPaint.Disc(Size, hole), TextureWrapMode.Clamp);
        return Made.Keep(Sprite.Create(texture, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f)));
    }

    /// <param name="end">Your own end.</param>
    /// <param name="isOnTheLeft">On which side of you it stands: that of the hand that presses it.</param>
    public static void Place(Side end, bool isOnTheLeft)
    {
        if (!_root)
        {
            return;
        }
        TennisPanelLayout.Stand(end, isOnTheLeft, out Vector3 place, out float lean, out float turn);
        Put(place, lean, turn, isBrought: false);
    }

    /// <summary>To any place of a guest's table, leaning as it does beside the tennis table.</summary>
    /// <param name="turn">Degrees round the upright.</param>
    internal static void PlaceAt(Vector3 place, float turn)
    {
        if (_root)
        {
            Put(place, TennisPanelLayout.Leaning, turn, isBrought: false);
        }
    }

    /// <summary>Before somebody who can't reach it or see it where it is. Stays there as long as he can.</summary>
    /// <param name="eyes">In the axes of the table, as the heading.</param>
    /// <param name="aside">This and the next one are a guest's: see TennisPanelLayout.Bring.</param>
    /// <returns>Whether it had to be moved.</returns>
    public static bool Bring(Vector3 eyes, float heading, float aside = 0f, float lowest = float.MinValue)
    {
        if (!IsFar(eyes, heading))
        {
            return false;
        }
        TennisPanelLayout.Bring(eyes, heading, out Vector3 place, out float lean, out float turn, aside, lowest);
        Put(place, lean, turn, isBrought: true);
        return true;
    }

    /// <summary>He can't reach it or see it where it is. False when there is no panel.</summary>
    internal static bool IsFar(Vector3 eyes, float heading) => _root && TennisPanelLayout.IsOutOfReach(eyes, heading, _root.localPosition);

    /// <summary>Its middle, in the axes of the table. False when there is no panel.</summary>
    public static bool TryAt(out Vector3 place)
    {
        place = _root ? _root.localPosition : default;
        return _root;
    }

    /// <summary>A place in the plane of the panel: so many metres above its middle, whichever way it leans.</summary>
    public static bool TryAbove(float up, out Vector3 place, out Quaternion turn)
    {
        turn = _root ? _root.localRotation : Quaternion.identity;
        place = _root ? _root.localPosition + turn * Vector3.up * up : default;
        return _root;
    }

    private static void Put(Vector3 place, float lean, float turn, bool isBrought)
    {
        _root.localPosition = place;
        _root.localRotation = Quaternion.Euler(lean, turn, 0f);
        TennisLectern.Put(place, lean, turn, isBrought);
        Press.Lost(); // It moved, not the finger.
    }

    /// <summary>
    /// Another title or other buttons. May be called as often as you like. Without any button the panel is gone.
    /// NextPage and Back become the two corners at the top. When there are too many buttons, they get pages by themselves.
    /// </summary>
    public static void Show(string title, params PanelButton[] buttons)
    {
        if (!_root)
        {
            return;
        }
        if (title == _titleShown && IsSame(buttons))
        {
            return;
        }
        Patience.Changed(_at);
        if (title != _titleShown)
        {
            _titleShown = title;
            _title.text = title ?? "";
            Press.Lost(); // Two questions have the same buttons. A finger on its way to one must not answer the other.
        }
        if (IsSame(buttons))
        {
            return;
        }
        _buttons = (PanelButton[])buttons.Clone();
        _page = 0;
        Layout.Set(_buttons);
        Write();
        _root.gameObject.SetActive(buttons.Length > 0);
        TennisLectern.Show(buttons.Length > 0);
    }

    /// <summary>
    /// One or two buttons on the strip below the panel, whatever page it shows. They come and go with the panel, and are as
    /// dead as it is during a rally. May be called every frame.
    /// </summary>
    /// <param name="right">None: the left one gets the whole strip.</param>
    public static void ShowBelow(PanelButton left, PanelButton right = PanelButton.None)
    {
        if (!_root)
        {
            return;
        }
        string words = left == PanelButton.None ? null : WordsOn(left), others = right == PanelButton.None ? null : WordsOn(right);
        if (left == _belowLeft && right == _belowRight && words == _leftWords && others == _rightWords)
        {
            return;
        }
        _belowLeft = left;
        _belowRight = right;
        _leftWords = words;
        _rightWords = others;
        Layout.Below = left == PanelButton.None ? 0 : right == PanelButton.None ? 1 : 2;
        Write(Plates[TennisPanelLayout.BelowLeft], Layout.BelowSpot(TennisPanelLayout.BelowLeft), words);
        Write(Plates[TennisPanelLayout.BelowRight], Layout.BelowSpot(TennisPanelLayout.BelowRight), Layout.Below < 2 ? null : others);
        _strip.SetActive(Layout.Below > 0);
        Press.Lost(); // Whoever keeps his finger there presses it once, and not through all that there is.
    }

    private static string WordsOn(PanelButton button) => _words?.Invoke(button) ?? TennisWords.Button(button, _buttons);

    private static bool IsSame(PanelButton[] buttons)
    {
        if (buttons.Length != _buttons.Length)
        {
            return false;
        }
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] != _buttons[i])
            {
                return false;
            }
        }
        return true;
    }

    private static void Write()
    {
        for (int place = 0; place < TennisPanelLayout.Places; place++)
        {
            PanelButton button = Layout.At(_page, place);
            Write(Plates[place], Layout.SpotOf(_page, place), button == PanelButton.None ? null : WordsOn(button));
        }
        Write(Plates[TennisPanelLayout.Arrow], TennisPanelLayout.BackSpot, Layout.HasBack ? WordsOn(PanelButton.Back) : null);
        Write(Plates[TennisPanelLayout.More], TennisPanelLayout.MoreSpot, Layout.HasMore ? WordsOn(PanelButton.NextPage) : null);
        TennisBoard.Put(_title.rectTransform, Layout.TitleSpot(_page));
        Press.Lost(); // A finger that has just pressed something has to come out again before it presses the next thing.
    }

    private static void Write(Plate plate, TennisBoardLayout.Spot at, string words)
    {
        plate.LitUntil = 0f; // It was another button that was pressed.
        plate.Text.text = words ?? "";
        TennisBoard.Put(plate.Box.rectTransform, at);
        TennisBoard.Put(plate.Text.rectTransform, Within(at));
        plate.Box.gameObject.SetActive(words != null);
    }

    private static TennisBoardLayout.Spot Within(TennisBoardLayout.Spot at) => new(0f, 0f, at.Width - 10f, at.Height - 4f, at.Letters);

    /// <summary>During a rally it is nearly gone and does nothing.</summary>
    public static void Dim(bool isRally)
    {
        if (_isDim != isRally)
        {
            _isDim = isRally;
            Press.Lost();
        }
    }

    /// <summary>How well it can be seen: 1, and <see cref="DimTo"/> in a rally. 1 also when there is none.</summary>
    internal static float Seen => _light;

    /// <summary>There are buttons on the strip below it.</summary>
    internal static bool HasStrip => Layout.Below > 0;

    /// <summary>It belongs to a guest of the hall.</summary>
    internal static bool IsGuests => _isLeftPressing != null;

    /// <summary>A finger is on its way to a button. As of the last <see cref="TryPressed"/>.</summary>
    public static bool IsReached { get; private set; }

    /// <summary>Every frame, also in a rally: it moves the ring and the lights, too.</summary>
    /// <param name="point">What presses, in the axes of the table (TennisHands.PressPoint).</param>
    /// <param name="canPress">False while it only comes by.</param>
    public static bool TryPressed(Vector3 point, bool canPress, float now, out PanelButton button)
    {
        button = PanelButton.None;
        IsReached = false;
        float seconds = Mathf.Clamp(now - _at, 0f, 0.1f);
        _at = now;
        if (!_root || !_root.gameObject.activeSelf || !Guard.On)
        {
            return false;
        }
        try
        {
            _light = Mathf.MoveTowards(_light, _isDim ? DimTo : 1f, seconds * DimSpeed);
            float seen = _light * Patience.Clear(now);
            if (_alpha != seen)
            {
                _group.alpha = _alpha = seen;
            }
            DrawRing();
            int under = -1;
            if (!canPress || !Patience.Takes(now))
            {
                Press.Lost();
            }
            else if (!_isDim)
            {
                // Millimetres on the panel, and behind it.
                Vector3 at = _root.InverseTransformPoint(_root.parent.TransformPoint(point));
                under = Layout.Hit(_page, at.x, at.y);
                IsReached = under >= 0 && at.z < 0f && at.z > -ReachFrom;
                bool isPressed = Press.Step(now, at.z * 0.001f);
                if (isPressed && under >= 0)
                {
                    button = Pressed(under, now);
                }
                under = Press.Near ? under : -1;
            }
            Light(under, now);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
        return button != PanelButton.None;
    }

    private static PanelButton Pressed(int place, float now)
    {
        Plates[place].LitUntil = now + LitFor;
        Patience.Pressed(now);
        bool isLeft = _isLeftPressing?.Invoke() ?? TennisHands.IsLeft == TennisHands.DoesBatPress;
        Haptics.Now(isLeft ? Haptics.Hand.Left : Haptics.Hand.Right, 0.03f, 140f, 0.6f);
        WallPanel.PlayClick(Plates[place].Box.transform.position);
        if (place == TennisPanelLayout.More)
        {
            int next = Layout.After(_page);
            if (next < 0)
            {
                return PanelButton.NextPage;
            }
            _page = next;
            Write();
            Patience.Changed(now);
            return PanelButton.None;
        }
        return place == TennisPanelLayout.Arrow ? PanelButton.Back : place == TennisPanelLayout.BelowLeft ? _belowLeft
            : place == TennisPanelLayout.BelowRight ? _belowRight : Layout.At(_page, place);
    }

    private static void Light(int under, float now)
    {
        for (int i = 0; i < Plates.Length; i++)
        {
            Plate plate = Plates[i];
            Color color = now < plate.LitUntil ? WallPanel.Lit : i == under ? WallPanel.Chosen : WallPanel.Rest;
            if (plate.Color != color)
            {
                plate.Color = color;
                plate.Box.color = color;
            }
        }
    }

    private static void DrawRing()
    {
        float held = TennisHands.MenuHeld;
        bool isHeld = held > 0.05f; // Not for every short press.
        if (_ringThing.activeSelf != isHeld)
        {
            _ringThing.SetActive(isHeld);
        }
        if (isHeld)
        {
            _ring.fillAmount = Mathf.Clamp01(held);
        }
    }

    public static void Clear()
    {
        TennisLectern.Clear();
        Made.Drop();
        _root = null;
        _group = null;
        _title = null;
        _ring = null;
        _ringThing = null;
        _ringText = null;
        _titleShown = _ringShown = null;
        _buttons = Array.Empty<PanelButton>();
        _words = null;
        _isLeftPressing = null;
        _strip = null;
        _belowLeft = _belowRight = PanelButton.None;
        _leftWords = _rightWords = null;
        Layout.Below = 0;
        Layout.Pairs = null;
        _isDim = false;
        _light = _alpha = 1f;
        Array.Clear(Plates, 0, Plates.Length);
        Press.Lost();
    }
}
