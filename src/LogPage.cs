using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// The ship's log to read: as a page in a picture frame, where everyone aboard can stand in front of it, and in the
/// PDA's Photo Manager. When you opened that from a frame, you can hang the log there, or empty the frame. PhotoWall
/// tells the others, as it does with a picture.
///
/// The page lies in front of the frame's glass and is only something to look at. It has nothing that a hand, the laser
/// or a knock on the wall could hit, so the frame behind it works as before.
/// </summary>
internal static class LogPage
{
    private const string ButtonName = "HundoBuddyLogButton", PageName = "HundoBuddyLogPage";
    private const string Close = "Close", Newer = "Newer", Older = "Older", HangHere = "Hang it here", TakeDown = "Empty the frame";

    // A page is as large as the glass, 1.275 x 0.685 m, with one unit for a millimetre.
    private const float Unit = 0.001f, Margin = 40f, InFront = 0.004f, LetterSize = 32f;
    private const int PageLines = 12, PageLetters = 62;
    private const float WriteEvery = 5f;

    // What the game's dialog in the PDA has room for: 600 units wide, with letters of 30, on a screen 970 high.
    private const int SheetLines = 20, SheetLetters = 34;

    private sealed class Page
    {
        public PictureFrame Frame;
        public GameObject Root;
        public TextMeshProUGUI Text;
        public string Written;
        public float WriteAt;
    }

    private static readonly List<Page> Pages = new();
    private static readonly List<int> Starts = new(); // Of the sheets you turned over in the PDA.
    private static readonly List<string> Choices = new();
    private static AccessTools.FieldRef<uGUI_GalleryTab, uGUI_GalleryTab.ImageSelectListener> _whoAsks;
    private static PictureFrame _frame; // The one the Photo Manager was opened from, if any.
    private static int _nextStart;

    // ---------- In a frame ----------

    /// <summary>Makes the page if there is none, and keeps it up to date. Called about once a second.</summary>
    public static void Show(PictureFrame frame)
    {
        if (!ShipsLog.IsOn || !frame.imageRenderer)
        {
            Hide(frame);
            return;
        }
        Page page = Pages.Find(one => ReferenceEquals(one.Frame, frame));
        if (page == null)
        {
            Pages.RemoveAll(one => !one.Frame); // Taken apart, or lost with its ship. Their pages went with them.
            page = Make(frame);
            Pages.Add(page);
        }
        if (Time.unscaledTime < page.WriteAt)
        {
            return;
        }
        page.WriteAt = Time.unscaledTime + WriteEvery;
        LogBook book = ShipsLog.BookFor(frame);
        string text = book == null ? "Nothing is written in this log yet."
            : LogWords.Page(book, PhotoWall.Day(), PageLines, PageLetters);
        if (text != page.Written)
        {
            page.Written = text;
            page.Text.text = text;
        }
    }

    public static void Hide(PictureFrame frame)
    {
        int i = Pages.FindIndex(page => ReferenceEquals(page.Frame, frame));
        if (i >= 0)
        {
            Remove(Pages[i]);
            Pages.RemoveAt(i);
        }
    }

    public static void Reset()
    {
        Pages.ForEach(Remove);
        Pages.Clear();
        _frame = null;
    }

    private static void Remove(Page page)
    {
        if (page.Root)
        {
            UnityEngine.Object.Destroy(page.Root);
        }
    }

    private static Page Make(PictureFrame frame)
    {
        Transform glass = frame.imageRenderer.transform;
        var root = new GameObject(PageName, typeof(RectTransform), typeof(Canvas));
        root.layer = glass.gameObject.layer;
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)root.transform;
        rect.SetParent(glass.parent, false);
        rect.sizeDelta = new Vector2(glass.localScale.x, glass.localScale.y) / Unit;
        rect.localScale = Vector3.one * Unit;
        rect.localRotation = glass.localRotation; // Both are read from the side their z points away from.
        rect.localPosition = glass.localPosition + glass.localRotation * new Vector3(0f, 0f, -InFront);

        Image paper = Fill<Image>("Paper", rect, 0f);
        paper.color = new Color(0.01f, 0.05f, 0.08f, 0.96f);
        TextMeshProUGUI text = Fill<TextMeshProUGUI>("Text", rect, Margin);
        text.font = HandReticle.main.compTextHand.font;
        text.fontSize = LetterSize;
        text.color = new Color(0.86f, 0.93f, 0.95f);
        text.alignment = TextAlignmentOptions.TopLeft;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Truncate;
        return new Page { Frame = frame, Root = root, Text = text };
    }

    private static T Fill<T>(string name, Transform parent, float margin) where T : Graphic
    {
        var made = new GameObject(name, typeof(RectTransform));
        made.layer = parent.gameObject.layer;
        var rect = (RectTransform)made.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * margin;
        rect.offsetMax = Vector2.one * -margin;
        T graphic = made.AddComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    // ---------- In the PDA ----------

    /// <summary>Called by TakePicture, once for each PDA.</summary>
    public static void AddButton(uGUI_GalleryTab tab)
    {
        try
        {
            if (ShipsLog.IsOn)
            {
                PdaButton.Add(tab, ButtonName, "Ship's log", new Vector2(-410f, 330f), () => Pressed(tab)); // Left of the title.
            }
        }
        catch (Exception e)
        {
            Report("log-button", "Couldn't add the button for the ship's log to the PDA.", e);
        }
    }

    private static void Pressed(uGUI_GalleryTab tab)
    {
        try
        {
            if (!ShipsLog.IsOn || !ShipHome.InSession || !uGUI_PDA.main || uGUI_PDA.main.dialog.open)
            {
                return;
            }
            // The game notes there whom to tell which picture you chose. For a frame, that is the frame itself.
            _whoAsks ??= AccessTools.FieldRefAccess<uGUI_GalleryTab, uGUI_GalleryTab.ImageSelectListener>("selectListener");
            _frame = _whoAsks(tab)?.Target as PictureFrame;
            Starts.Clear();
            Open(0);
        }
        catch (Exception e)
        {
            Report("log-open", "Couldn't open the ship's log.", e);
        }
    }

    private static void Open(int skip)
    {
        LogBook book = ShipsLog.BookFor(_frame);
        Choices.Clear();
        Choices.Add(Close); // The first one is on the right.
        string text = "Nothing is written yet. The log begins when you are aboard a Cyclops.";
        if (book != null && !book.IsEmpty)
        {
            text = LogWords.Sheet(book, PhotoWall.Day(), skip, SheetLines, SheetLetters, out int count);
            _nextStart = skip + count;
            Add(Newer, Starts.Count > 0);
            Add(Older, _nextStart < book.Shown.Count);
        }
        bool hangs = _frame && PhotoWall.HasLog(_frame);
        Add(HangHere, _frame && !hangs);
        Add(TakeDown, _frame && (hangs || PhotoWall.HasPicture(_frame)));
        Starts.Add(skip);
        uGUI_Dialog dialog = uGUI_PDA.main.dialog;
        dialog.Show(text, Chosen, VrChat.CloseWithPda(dialog), 0, Choices.ToArray());
    }

    private static void Add(string choice, bool isPossible)
    {
        if (isPossible)
        {
            Choices.Add(choice);
        }
    }

    // -1 means that the dialog was closed in another way, for example together with the PDA.
    private static void Chosen(int choice)
    {
        try
        {
            switch (choice < 0 ? Close : Choices[choice])
            {
                case Older:
                    Open(_nextStart);
                    break;
                case Newer:
                    Starts.RemoveAt(Starts.Count - 1);
                    int back = Starts[Starts.Count - 1];
                    Starts.RemoveAt(Starts.Count - 1);
                    Open(back);
                    break;
                case HangHere:
                    Hang(true);
                    break;
                case TakeDown:
                    Hang(false);
                    break;
            }
        }
        catch (Exception e)
        {
            Report("log-chosen", "Couldn't do that with the ship's log.", e);
        }
    }

    private static void Hang(bool log)
    {
        if (_frame)
        {
            PhotoWall.HangLog(_frame, log);
        }
        PDA pda = Player.main ? Player.main.GetPDA() : null;
        if (pda && pda.isInUse)
        {
            pda.Close();
        }
    }

    private static void Report(string key, string what, Exception e) => Plugin.LogOnce(key, $"{what} {PeerMail.Safe(e)}");
}
