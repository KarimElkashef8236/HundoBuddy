using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Spot = HundoBuddy.HelmPadLayout.Spot;

namespace HundoBuddy;

/// <summary>
/// What is on the screen of the terminal you stand at: a picture of every thing in the lockers, what there is to know about
/// the one you touched, and the buttons that move things. A fingertip, the laser and the crosshair all press the same ones.
///
/// There is only one page. It is made while you walk about the ship, a little in each frame, and hangs itself on whichever
/// terminal is awake. Nothing on it changes its place under your finger, see PageOrder.
/// </summary>
internal static class StorePage
{
    // Seconds.
    private static float _fades = 0.2f, _saysFor = 6f, _remembers = 30f, _tickEvery = 0.125f, _partsEvery = 1f;

    private sealed class Tile
    {
        public WallButton Button;
        public Image Icon;
        public TextMeshProUGUI Name, Count;
        public StockRow Row; // Null when there is nothing on it.
        public TechType Drawn;
        public string Hint;
    }

    private static readonly WallPanel Panel = new("HundoBuddyStores");
    private static readonly Queue<Action> ToMake = new();
    private static readonly List<Tile> Tiles = new();
    private static readonly List<WallButton> TabKeys = new();
    private static readonly List<StockRow> Bag = new();
    private static readonly List<StoreOrder> Orders = new(); // Those that began here and aren't over.
    private static readonly PageOrder Order = new();

    private static SubRoot _ship;
    private static StoreTerminal _host; // Where it hangs. Null while it is hidden.
    private static TerminalPlace _leftPlace;
    private static CanvasGroup _group;
    private static TextMeshProUGUI _title, _detail, _foot, _nothing;
    private static WallButton _takeOne, _takeFive, _putBack, _keep, _where, _undo, _parts, _before, _next, _putAll;
    private static int _tab, _page, _version = -1, _canUndo, _pinned, _missing;
    private static TechType _chosen, _lit; // Touched, and what the lockers light up for.
    private static string _nearest, _said;
    private static Color _saidColour;
    private static bool _dirty, _isBehind; // Something has to be written, or listed first.
    private static float _shown, _saidUntil, _nextTick, _partsAt, _leftAt = float.NegativeInfinity;

    /// <summary>The terminal it hangs on, or null.</summary>
    public static StoreTerminal Host => _host;

    /// <summary>What you touched last. The alcove shows it.</summary>
    public static TechType Chosen => _chosen;

    /// <summary>How much of it is there, from 0 to 1, for a terminal.</summary>
    public static float On(StoreTerminal terminal) => ReferenceEquals(terminal, _host) ? _shown : 0f;

    /// <summary>How far a fingertip has the big button in.</summary>
    public static float Pushed(float now) => _putAll && _putAll.Plate.TouchedAt == now ? TerminalRules.Pushed(_putAll.Plate.Through) : 0f;

    // ---------- Every frame ----------

    /// <summary>Every frame while you are aboard.</summary>
    /// <param name="awake">The terminal you stand at, or null.</param>
    /// <param name="near">Whether you are close enough to touch it.</param>
    public static void Tick(SubRoot ship, StoreTerminal awake, bool near, float now, float seconds)
    {
        if (!ReferenceEquals(ship, _ship))
        {
            Reset();
            _ship = ship;
            PlanToMake();
        }
        if (ToMake.Count > 0)
        {
            ToMake.Dequeue()();
            return;
        }
        FollowOrders(now);
        LockerGlow.Tick(now);
        bool isNew = _version != StoreNet.Version;
        _version = StoreNet.Version;
        if (isNew)
        {
            _isBehind = true;
            FindAgain();
        }
        if (_host != null && !ReferenceEquals(_host, awake))
        {
            _shown = _host.Exists && _host.IsShown ? Mathf.MoveTowards(_shown, 0f, seconds / _fades) : 0f;
            _group.alpha = _shown;
            Panel.Tick(now, near: false);
            if (_shown <= 0f)
            {
                Hide(now);
            }
            return;
        }
        if (awake == null)
        {
            return;
        }
        if (_host == null)
        {
            WakeUp(awake, now);
        }
        else if (_isBehind)
        {
            FollowStores();
        }
        if (_shown < 1f)
        {
            _shown = Mathf.MoveTowards(_shown, 1f, seconds / _fades);
            _group.alpha = _shown;
        }
        Look(now);
        if (_dirty)
        {
            _dirty = false;
            Write();
        }
        Panel.Tick(now, near && _shown > 0.5f);
    }

    /// <summary>You left the ship, or the session ended.</summary>
    public static void Reset()
    {
        LockerGlow.Remove();
        Panel.Remove();
        ToMake.Clear();
        Tiles.Clear();
        TabKeys.Clear();
        Orders.Clear();
        _ship = null;
        _host = null;
        _shown = 0f;
        _version = -1;
        _leftAt = float.NegativeInfinity;
        _lit = TechType.None;
        _said = _nearest = null;
        _putAll = null;
    }

    private static void WakeUp(StoreTerminal terminal, float now)
    {
        _host = terminal;
        Panel.MoveTo(terminal.Place.Middle, terminal.Place.Turn);
        _group.alpha = _shown = 0f;
        Panel.Show(true);
        // Who only turned round finds everything as it was.
        if (now - _leftAt > _remembers || terminal.Place.Middle != _leftPlace.Middle)
        {
            _chosen = TechType.None;
            _tab = _page = 0;
            Sort();
        }
        else
        {
            FollowStores();
        }
        _partsAt = 0f;
        _dirty = true;
    }

    private static void Hide(float now)
    {
        Panel.Show(false);
        _leftAt = now;
        _leftPlace = _host.Place;
        _host = null;
    }

    /// <summary>What nobody says when it changes.</summary>
    private static void Look(float now)
    {
        if (_canUndo != StoreNet.CanUndo)
        {
            _canUndo = StoreNet.CanUndo;
            _dirty = true;
        }
        if (now >= _partsAt)
        {
            _partsAt = now + _partsEvery;
            int missing = StoreNet.MissingParts(out int pinned);
            _dirty |= missing != _missing || pinned != _pinned;
            _missing = missing;
            _pinned = pinned;
        }
        if (_said != null && now >= _saidUntil)
        {
            _said = null;
            _dirty = true;
        }
        if (_lit != TechType.None && !LockerGlow.Shows)
        {
            _lit = TechType.None;
            _nearest = null;
            _dirty = true;
        }
    }

    // ---------- What is listed ----------

    private static void Sort()
    {
        Order.Open(_tab, RowsNow());
        _isBehind = false;
        _dirty = true;
    }

    private static void FollowStores()
    {
        Order.Follow(RowsNow());
        _isBehind = false;
        _partsAt = 0f;
        _dirty = true;
    }

    private static IReadOnlyList<StockRow> RowsNow()
    {
        if (_tab != TerminalRules.BagTab)
        {
            return StoreNet.Rows;
        }
        StoreNet.ListBag(Bag);
        return Bag;
    }

    // ---------- What is written ----------

    private static void Write()
    {
        int pages = StoreRules.Pages(Order.Rows.Count, TerminalRules.PerPage);
        _page = Mathf.Min(_page, pages - 1);
        for (int i = 0; i < Tiles.Count; i++)
        {
            int at = _page * TerminalRules.PerPage + i;
            Fill(Tiles[i], at < Order.Rows.Count ? Order.Rows[at] : null);
        }
        for (int i = 0; i < TabKeys.Count; i++)
        {
            TabKeys[i].IsChosen = i == _tab;
        }
        Set(_nothing, Order.Rows.Count > 0 ? "" : _tab == TerminalRules.BagTab ? "Your bag is empty" : _tab == 0 ? "The lockers are empty" : "Nothing of this kind");
        WriteDetail();
        if (_said != null)
        {
            Say(_foot, _said, _saidColour);
        }
        else
        {
            string fill = StockRules.FillText(StoreNet.Fill);
            Say(_foot, pages > 1 ? $"{fill}\nPage {_page + 1} of {pages}" : fill,
                StoreNet.Fill >= StockRules.NearlyFull ? TerminalRules.Warning(StoreNet.Fill) : WallPanel.Faint);
        }
    }

    private static void Fill(Tile tile, StockRow row)
    {
        tile.Row = row;
        GameObject root = tile.Button.Plate.Copy.gameObject;
        if (root.activeSelf != (row != null))
        {
            root.SetActive(row != null);
        }
        if (row == null)
        {
            tile.Hint = null;
            return;
        }
        if (tile.Drawn != row.Type)
        {
            tile.Drawn = row.Type;
            tile.Hint = row.Name;
            tile.Icon.sprite = SpriteManager.Get(row.Type);
            bool isLong = tile.Name.GetPreferredValues(row.Name, TerminalRules.Name.Width, 1000f).y > TerminalRules.Smallest * 2.8f;
            Put(tile.Name.rectTransform, isLong ? TerminalRules.LongName : TerminalRules.Name);
            Put(tile.Icon.rectTransform, isLong ? TerminalRules.SmallIcon : TerminalRules.Icon);
            tile.Name.text = row.Name;
        }
        bool isGone = row.Count <= 0;
        Set(tile.Count, TerminalRules.CountText(row.Count, row.IsFew));
        tile.Count.color = row.IsFew ? TerminalRules.Amber : isGone ? WallPanel.Faint : WallPanel.Letters;
        tile.Name.color = isGone ? WallPanel.Faint : WallPanel.Letters;
        tile.Icon.color = isGone ? new Color(1f, 1f, 1f, 0.35f) : Color.white;
        tile.Button.IsChosen = row.Type == _chosen;
        tile.Button.IsOff = isGone;
    }

    private static void WriteDetail()
    {
        StockRow row = StoreNet.Row(_chosen);
        int count = row?.Count ?? 0, mine = StoreNet.InBag(_chosen);
        bool hasOne = _chosen != TechType.None, isKept = hasOne && StoreNet.IsKept(_chosen);
        if (hasOne)
        {
            Set(_title, Language.main.Get(_chosen));
            Set(_detail, TerminalRules.About(row, mine, isKept, _lit == _chosen ? _nearest : null, count > 0 ? MostIn(_chosen) : null));
        }
        else
        {
            CountAll(out int things, out int lockers);
            Set(_title, TerminalRules.InAll(things));
            Set(_detail, TerminalRules.Overview(lockers, StoreNet.Few));
        }
        Allow(_takeOne, count > 0);
        Allow(_takeFive, count > 0);
        Allow(_putBack, mine > 0);
        Allow(_keep, hasOne);
        _keep.IsChosen = isKept;
        Allow(_where, count > 0 || row?.Elsewhere > 0);
        Allow(_undo, _canUndo > 0);
        Allow(_parts, _missing > 0);
        Set(_parts.Label, TerminalRules.PartsText(_pinned, _missing));
        Allow(_before, HasPages);
        Allow(_next, HasPages);
    }

    /// <summary>What is written on the locker with the most of something. Null when nothing is.</summary>
    private static string MostIn(TechType type)
    {
        Store best = null;
        foreach (Store store in StoreNet.Stores)
        {
            if (store.Gives && store.Count(type) > (best?.Count(type) ?? 0))
            {
                best = store;
            }
        }
        return Named(best);
    }

    private static string Named(Store store) => string.IsNullOrEmpty(store?.Label) ? null : $"\"{ChatText.Literal(ChatText.Clean(store.Label))}\"";

    private static void CountAll(out int things, out int lockers)
    {
        things = lockers = 0;
        foreach (Store store in StoreNet.Stores)
        {
            int inside = store.Gives ? store.Total : 0;
            things += inside;
            lockers += inside > 0 ? 1 : 0;
        }
    }

    /// <summary>A button that would do nothing now is dark. Pressing it still says why.</summary>
    private static void Allow(WallButton button, bool isUseful)
    {
        button.IsOff = !isUseful;
        button.Label.color = isUseful ? WallPanel.Letters : WallPanel.Faint;
        button.Plate.Sound = isUseful ? SoundStock.Button : SoundStock.Refuse;
    }

    /// <summary>TextMeshPro lays a text out anew each time it is set, also when it is the same.</summary>
    private static void Set(TextMeshProUGUI label, string text)
    {
        if (label.text != text)
        {
            label.text = text;
        }
    }

    private static void Say(TextMeshProUGUI label, string text, Color colour)
    {
        Set(label, text);
        label.color = colour;
    }

    /// <summary>In the foot of the page, for a few seconds.</summary>
    private static void Tell(string text, Color colour)
    {
        _said = text;
        _saidColour = colour;
        _saidUntil = Time.unscaledTime + _saysFor;
        _dirty = true;
    }

    // ---------- Orders ----------

    /// <summary>Something is being moved. The page says how far it is and what came of it.</summary>
    public static void Begin(StoreOrder order)
    {
        Orders.Add(order);
        FollowOrders(Time.unscaledTime);
    }

    /// <summary>Chooses a thing as if you had touched it.</summary>
    public static void Choose(TechType type)
    {
        _chosen = type;
        _dirty = true;
    }

    private static void FollowOrders(float now)
    {
        for (int i = 0; i < Orders.Count; i++)
        {
            StoreOrder order = Orders[i];
            if (order.Moved != order.Told)
            {
                order.Told = order.Moved;
                if (now >= _nextTick)
                {
                    _nextTick = now + _tickEvery;
                    SoundStock.Play(SoundStock.Tick, SoundPlace());
                }
                if (TerminalRules.Progress(order) is string far)
                {
                    Tell(far, WallPanel.Letters);
                }
            }
            if (!order.IsDone)
            {
                continue;
            }
            Orders.RemoveAt(i--);
            bool isNothing = order.Moved == 0;
            Tell(order.Text, order.Why == StopWhy.None && !isNothing ? WallPanel.Letters : TerminalRules.Amber);
            if (isNothing)
            {
                SoundStock.Play(SoundStock.Refuse, SoundPlace());
            }
            else if (order.Kind == OrderKind.PutAll)
            {
                SoundStock.Play(SoundStock.Thump, SoundPlace());
            }
        }
    }

    // By then you may have walked on. What is still being moved is heard where it was asked for.
    private static Vector3 SoundPlace() => Panel.Root ? Panel.Root.position : Vector3.zero;

    // ---------- What the buttons do ----------

    private static void PressTile(Tile tile)
    {
        if (tile.Row != null)
        {
            Choose(tile.Row.Type);
        }
    }

    private static void PressTab(int tab)
    {
        _tab = tab;
        _page = 0;
        Sort();
    }

    private static void TurnPage(int by)
    {
        _page = StoreRules.Turn(_page, by, StoreRules.Pages(Order.Rows.Count, TerminalRules.PerPage));
        _dirty = true;
    }

    /// <summary>Does it, or says why not.</summary>
    private static void Try(string whyNot, Func<StoreOrder> order)
    {
        if (whyNot != null)
        {
            Tell(whyNot, TerminalRules.Amber);
        }
        else
        {
            Begin(order());
        }
    }

    private static string WhyNoTake() => _chosen == TechType.None ? "Touch a thing first"
        : StoreNet.Count(_chosen) > 0 ? null : StoreNet.Row(_chosen)?.Elsewhere > 0 ? "Take that out by hand" : "There is none left";

    private static string WhyNoPut() => _chosen == TechType.None ? "Touch a thing first" : StoreNet.InBag(_chosen) > 0 ? null : "None in your bag";

    private static string WhyNoFind() => _chosen == TechType.None ? "Touch a thing first"
        : StoreNet.Count(_chosen) > 0 || StoreNet.Row(_chosen)?.Elsewhere > 0 ? null : "There is none left";

    private static string WhyNoParts() => _pinned == 0 ? "Pin a recipe in your PDA" : _missing == 0 ? "You have all parts" : null;

    private static void PressKeep()
    {
        if (_chosen == TechType.None)
        {
            Tell("Touch a thing first", TerminalRules.Amber);
            return;
        }
        bool stays = !StoreNet.IsKept(_chosen);
        StoreNet.Keep(_chosen, stays);
        Tell(stays ? "This now stays in your bag" : "This is put away again", WallPanel.Letters);
    }

    private static void PressPutAll()
    {
        _host?.Dip(Time.unscaledTime);
        foreach (StoreOrder order in Orders)
        {
            if (order.Kind == OrderKind.PutAll)
            {
                return; // It is at it.
            }
        }
        Begin(StoreNet.PutAllAway());
    }

    // ---------- Where is it? ----------

    private static void PressWhere()
    {
        string whyNot = WhyNoFind();
        if (whyNot != null || !LightUp(_chosen, again: false))
        {
            Tell(whyNot ?? "There is none left", TerminalRules.Amber);
        }
    }

    /// <summary>Things were moved while the lockers light up, by you or a friend, wherever you are aboard by now.</summary>
    private static void FindAgain()
    {
        if (LockerGlow.Shows && !LightUp(_lit, again: true))
        {
            LockerGlow.Remove(); // That was the last one.
        }
    }

    /// <summary>False when there is none left.</summary>
    /// <param name="again">The light goes out when it would have anyway.</param>
    private static bool LightUp(TechType type, bool again)
    {
        if (!ShipLife.EyesIn(_ship, out Vector3 eyes))
        {
            return false;
        }
        StoreNet.Find(type);
        Store nearest = null;
        float best = float.MaxValue, metres = 0f, up = 0f;
        foreach (Store store in StoreNet.Stores)
        {
            if (store.Holds <= 0)
            {
                continue;
            }
            Vector3 off = _ship.transform.InverseTransformPoint(store.Shape.TransformPoint(store.Middle)) - eyes;
            float walk = StoreRules.Walk(off.magnitude, off.y);
            if (walk < best)
            {
                best = walk;
                nearest = store;
                metres = off.magnitude;
                up = off.y;
            }
        }
        if (nearest == null)
        {
            return false;
        }
        LockerGlow.Show(_ship, StoreNet.Stores, nearest, Panel.Root.position, again);
        _lit = type;
        _nearest = TerminalRules.Nearest(metres, up, Named(nearest));
        _dirty = true;
        return true;
    }

    // ---------- Making it ----------

    /// <summary>All of it at once would be a picture lost, just when you come through a door.</summary>
    private static void PlanToMake()
    {
        ToMake.Enqueue(() =>
        {
            // Far below the ship, where nobody can point at it. It can't be switched off yet, or all of its letters would be
            // laid out at once when it comes on for the first time.
            Panel.Open(_ship, new Vector3(0f, -60f, 0f), Quaternion.identity, TerminalRules.Width, TerminalRules.Height);
            _group = Panel.Root.gameObject.AddComponent<CanvasGroup>();
            _group.alpha = 0f;
            _title = Words(Panel.Root, TerminalRules.Title, 92f, TextAlignmentOptions.BottomLeft);
            _detail = Words(Panel.Root, TerminalRules.Detail, 72f, TextAlignmentOptions.TopLeft);
            _foot = Words(Panel.Root, TerminalRules.Foot, 72f, TextAlignmentOptions.Center);
            _nothing = Words(Panel.Root, TerminalRules.Nothing, 110f, TextAlignmentOptions.Center);
            _nothing.color = WallPanel.Faint;
        });
        for (int i = 0; i < TerminalRules.Tabs; i++)
        {
            int tab = i;
            string name = TerminalRules.TabName(i), hint = tab == TerminalRules.BagTab ? "Show what is in your bag" : $"Show: {name}";
            ToMake.Enqueue(() =>
            {
                TabKeys.Add(Key(TerminalRules.Tab(tab), name, 66f, () => hint, () => PressTab(tab)));
            });
        }
        for (int i = 0; i < TerminalRules.PerPage; i++)
        {
            int at = i;
            ToMake.Enqueue(() => Tiles.Add(MakeTile(TerminalRules.Tile(at))));
        }
        ToMake.Enqueue(() =>
        {
            _takeOne = Key(TerminalRules.TakeOne, "Take 1", 84f, () => WhyNoTake() ?? "Take 1", () => Try(WhyNoTake(), () => StoreNet.Take(_chosen, 1)));
            _takeFive = Key(TerminalRules.TakeFive, "Take 5", 84f, () => WhyNoTake() ?? "Take 5", () => Try(WhyNoTake(), () => StoreNet.Take(_chosen, 5)));
            _putBack = Key(TerminalRules.PutBack, "Put back", 84f, () => WhyNoPut() ?? "Put all of these from your bag into the lockers",
                () => Try(WhyNoPut(), () => StoreNet.Put(_chosen, 0)));
        });
        ToMake.Enqueue(() =>
        {
            _keep = Key(TerminalRules.Keep, "Keep mine", 84f, () => _keep.IsChosen ? "Put these away again with the rest" : "Always leave these in your bag", PressKeep);
            _where = Key(TerminalRules.Where, "Where is it?", 84f, () => WhyNoFind() ?? "Light up the lockers that have it", PressWhere);
            _undo = Key(TerminalRules.Undo, "Undo", 84f, () => _canUndo > 0 ? $"Take back the {_canUndo} you put away" : "Nothing to undo",
                () => Try(_canUndo > 0 ? null : "Nothing to undo", StoreNet.Undo));
        });
        ToMake.Enqueue(() =>
        {
            _parts = Key(TerminalRules.Parts, "", 84f, () => WhyNoParts() ?? "Take the parts for the recipes you pinned", () => Try(WhyNoParts(), StoreNet.FetchPinned));
            _before = Key(TerminalRules.Before, "<", 150f, () => HasPages ? "Page before" : null, () => TurnPage(-1));
            _next = Key(TerminalRules.Next, ">", 150f, () => HasPages ? "Next page" : null, () => TurnPage(1));
        });
        ToMake.Enqueue(MakeOutside);
        ToMake.Enqueue(() => Panel.Show(false));
    }

    /// <summary>What is pressed beside the screen: the big button, and with laser or crosshair the thing in the alcove.</summary>
    private static void MakeOutside()
    {
        FingerPanel plane = Panel.AddPlane(new Vector3(0f, 0f, -TerminalRules.ButtonOut));
        if (ModelStock.IsReady(StoreTerminal.Model))
        {
            _putAll = Panel.Unseen(plane, TerminalRules.PutAll, () => "Put your bag away", PressPutAll);
            Panel.Unseen(null, TerminalRules.Mouth, () => _chosen == TechType.None || StoreNet.Count(_chosen) == 0 || AlcoveHands.IsHandThere ? null : $"Take 1 {Language.main.Get(_chosen)}",
                () => Try(WhyNoTake(), () => StoreNet.Take(_chosen, 1)));
        }
        else
        {
            // The housing can't be shown, so there is no big button. This one hangs where it would be.
            _putAll = Panel.Button(TerminalRules.PutAll, () => "Put your bag away", PressPutAll);
            Words(_putAll.Plate.Copy.transform, Inside(TerminalRules.PutAll), 84f, TextAlignmentOptions.Center).text = "Put all away";
        }
    }

    private static bool HasPages => Order.Rows.Count > TerminalRules.PerPage;

    private static WallButton Key(Spot spot, string text, float size, Func<string> hint, UnityAction pressed)
    {
        WallButton key = Panel.Button(spot, hint, pressed);
        key.Label = Words(key.Plate.Copy.transform, Inside(spot), size, TextAlignmentOptions.Center);
        key.Label.text = text;
        return key;
    }

    private static Tile MakeTile(Spot spot)
    {
        var tile = new Tile();
        tile.Button = Panel.Button(spot, () => tile.Hint, () => PressTile(tile));
        Transform root = tile.Button.Plate.Copy.transform;
        tile.Icon = WallPanel.Box(root, TerminalRules.Icon, Color.white);
        tile.Icon.preserveAspect = true;
        tile.Count = Words(root, TerminalRules.Count, 90f, TextAlignmentOptions.Right);
        tile.Count.enableWordWrapping = false;
        tile.Name = Words(root, TerminalRules.Name, TerminalRules.Smallest, TextAlignmentOptions.Center);
        tile.Name.enableAutoSizing = false; // It gets a third line instead of smaller letters. A fourth one is cut off.
        tile.Name.lineSpacing = -12f;
        return tile;
    }

    private static TextMeshProUGUI Words(Transform parent, Spot spot, float size, TextAlignmentOptions alignment)
    {
        TextMeshProUGUI text = WallPanel.Text(parent, spot, size, alignment);
        text.fontSizeMin = TerminalRules.Smallest;
        text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }

    /// <summary>The room for the letters on a button.</summary>
    private static Spot Inside(Spot spot) => new(0f, 0f, spot.Width - 20f, spot.Height - 10f);

    private static void Put(RectTransform what, Spot spot)
    {
        what.anchoredPosition = new Vector2(spot.X, spot.Y);
        what.sizeDelta = new Vector2(spot.Width, spot.Height);
    }
}
