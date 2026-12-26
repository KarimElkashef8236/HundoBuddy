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
}

/// <summary>
/// The small board with big buttons beside you. The laser is off while you play, so a finger presses them, or the end of
/// the bat's handle when the other controller is away. During a rally it can hardly be seen and does nothing.
///
/// A ring fills up on it while Y or B is held for the game's menu. That works in a rally, too, so the ring stays bright.
/// </summary>
internal static class TennisPanel
{
    private const float LitFor = 0.18f, DimTo = 0.15f, DimSpeed = 5f;

    private static readonly HookGuard Guard = new("the panel at the tennis table");
    private static readonly TennisMade Made = new();
    private static readonly TennisPanelLayout Layout = new();
    private static readonly FingerPress Press = new();
    private const float ReachFrom = 200f; // Millimetres in front of a button.

    private sealed class Plate
    {
        public Image Box;
        public TextMeshProUGUI Text;
        public float LitUntil;
        public Color Color;
    }

    // The six places, and the two corners at the top.
    private static readonly Plate[] Plates = new Plate[TennisPanelLayout.More + 1];

    private static Transform _root;
    private static CanvasGroup _group;
    private static TextMeshProUGUI _title;
    private static Image _ring;
    private static GameObject _ringThing;
    private static string _titleShown;
    private static PanelButton[] _buttons = Array.Empty<PanelButton>();
    private static int _page;
    private static bool _isDim;
    private static float _at, _light = 1f; // How well it can be seen right now.

    public static void Build(Transform tableRoot)
    {
        if (_root && _root.parent == tableRoot)
        {
            return;
        }
        Clear();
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
        const float Width = TennisPanelLayout.Width, Height = TennisPanelLayout.Height;
        OutsideScreen.Add<Image>("Paper", sheet, Vector2.zero, new Vector2(Width, Height)).color = WallPanel.Paper;
        foreach (int side in new[] { -1, 1 })
        {
            OutsideScreen.Add<Image>("Edge", sheet, new Vector2(0f, side * Height / 2f), new Vector2(Width + 1.5f, 1.5f)).color = WallPanel.Edge;
            OutsideScreen.Add<Image>("Edge", sheet, new Vector2(side * Width / 2f, 0f), new Vector2(1.5f, Height)).color = WallPanel.Edge;
        }
        _title = TennisBoard.Text("Title", sheet, Layout.TitleSpot(0), like, WallPanel.Letters, 1f, isWrapped: true);
        _title.fontSizeMin = 9f; // A long question.
        for (int i = 0; i < Plates.Length; i++)
        {
            Plates[i] = AddPlate(sheet, like, i == TennisPanelLayout.Arrow ? TennisPanelLayout.BackSpot
                : i == TennisPanelLayout.More ? TennisPanelLayout.MoreSpot : Layout.SpotOf(0, i));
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
        TennisBoard.Text("Words", back.transform, middle, like, WallPanel.Letters, 1f, isWrapped: true).text = TennisWords.Button(PanelButton.GameMenu);
        _ringThing.SetActive(false);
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
        Put(place, lean, turn);
    }

    /// <summary>Before somebody who can't reach it or see it where it is. Stays there as long as he can.</summary>
    /// <param name="eyes">In the axes of the table, as the heading.</param>
    /// <returns>Whether it had to be moved.</returns>
    public static bool Bring(Vector3 eyes, float heading)
    {
        if (!_root || !TennisPanelLayout.IsOutOfReach(eyes, heading, _root.localPosition))
        {
            return false;
        }
        TennisPanelLayout.Bring(eyes, heading, out Vector3 place, out float lean, out float turn);
        Put(place, lean, turn);
        return true;
    }

    /// <summary>Its middle, in the axes of the table. False when there is no panel.</summary>
    public static bool TryAt(out Vector3 place)
    {
        place = _root ? _root.localPosition : default;
        return _root;
    }

    private static void Put(Vector3 place, float lean, float turn)
    {
        _root.localPosition = place;
        _root.localRotation = Quaternion.Euler(lean, turn, 0f);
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
    }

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
            Write(Plates[place], Layout.SpotOf(_page, place), button == PanelButton.None ? null : TennisWords.Button(button, _buttons));
        }
        Write(Plates[TennisPanelLayout.Arrow], TennisPanelLayout.BackSpot, Layout.HasBack ? TennisWords.Button(PanelButton.Back) : null);
        Write(Plates[TennisPanelLayout.More], TennisPanelLayout.MoreSpot, Layout.HasMore ? TennisWords.Button(PanelButton.NextPage) : null);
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

    /// <summary>A finger is on its way to a button. As of the last <see cref="TryPressed"/>.</summary>
    public static bool IsReached { get; private set; }

    /// <summary>Every frame, also in a rally: it moves the ring and the lights, too.</summary>
    /// <param name="point">What presses, in the axes of the table (TennisHands.PressPoint).</param>
    /// <param name="canPress">False while it only comes by.</param>
    public static bool TryPressed(Vector3 point, bool canPress, float now, out PanelButton button)
    {
        button = PanelButton.None;
        IsReached = false;
        if (!_root || !_root.gameObject.activeSelf || !Guard.On)
        {
            return false;
        }
        try
        {
            float seconds = Mathf.Clamp(now - _at, 0f, 0.1f);
            _at = now;
            float light = _isDim ? DimTo : 1f;
            if (_light != light)
            {
                _group.alpha = _light = Mathf.MoveTowards(_light, light, seconds * DimSpeed);
            }
            DrawRing();
            int under = -1;
            if (!canPress)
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
        bool isLeft = TennisHands.IsLeft == TennisHands.DoesBatPress;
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
            return PanelButton.None;
        }
        return place == TennisPanelLayout.Arrow ? PanelButton.Back : Layout.At(_page, place);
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
        Made.Drop();
        _root = null;
        _group = null;
        _title = null;
        _ring = null;
        _ringThing = null;
        _titleShown = null;
        _buttons = Array.Empty<PanelButton>();
        _isDim = false;
        _light = 1f;
        Array.Clear(Plates, 0, Plates.Length);
        Press.Lost();
    }
}
