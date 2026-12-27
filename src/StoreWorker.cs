using System;
using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>What may be done with a store.</summary>
internal enum StoreUse
{
    /// <summary>A locker. Things go in and out.</summary>
    Open,

    /// <summary>A carry-all that stands aboard. Empty ones are left alone, because a friend can pick those up any time.</summary>
    CarryAll,

    /// <summary>A docked vehicle. What is in it is shown and never moved.</summary>
    Vehicle,

    /// <summary>A wall locker that works as a machine, or is about to. The same.</summary>
    Machine,

    /// <summary>Its label says to leave it alone. What is in it isn't even listed.</summary>
    Private,
}

/// <summary>One single thing in a store or in the bag, as it was when somebody looked.</summary>
internal struct Piece
{
    /// <summary>The thing itself. Only what holds the stores knows what it really is.</summary>
    public object Thing;
    public TechType Type;

    /// <summary>The charge of a battery, or how much good a food still does. The same for things that are all as good.</summary>
    public float Worth;

    /// <summary>The same in both games, for telling apart things that are all as good.</summary>
    public ulong Order;

    /// <summary>In a hand or in a quick slot.</summary>
    public bool InUse;
    public bool IsTool;
}

/// <summary>A store as the rules see it, or the bag. What it really is, only its own class knows.</summary>
internal abstract class Shelf
{
    private readonly Dictionary<TechType, int> _inside = new();
    private int _used, _total;

    public virtual StoreUse Use { get; set; }

    /// <summary>What is written on it, or null when that is nothing of your own.</summary>
    public string Label { get; private set; }

    /// <summary>The words of the label, see StockRules.WordsOf, and the kinds of things it names, see KindsIn.</summary>
    public string[] Words { get; private set; }
    public int KindsNamed { get; private set; }

    /// <summary>Whether the parts of a machine would make it one. Only wall lockers do that.</summary>
    public bool CanBeMachine;

    /// <summary>Something went in or out, so it has to be counted again.</summary>
    public bool IsStale = true;

    /// <summary>Cells that are left free, because a friend puts things in here right now.</summary>
    public virtual int Spare => 0;

    public abstract int Cells { get; }

    /// <summary>False once it is being taken apart, or gone.</summary>
    public abstract bool IsThere { get; }

    /// <summary>More is in it than fits. That happens when two of you use the last free cell at the same time.</summary>
    public abstract bool IsOverfull { get; }

    /// <summary>Asks for the real room, so also whether the free cells lie together.</summary>
    public abstract bool HasRoomFor(TechType type);

    public abstract bool Has(object thing);

    /// <summary>Adds everything of this kind that can be moved.</summary>
    public abstract void List(TechType type, List<Piece> into);

    /// <summary>Counts what is inside by kind.</summary>
    /// <returns>How many cells are taken.</returns>
    protected abstract int CountInto(Dictionary<TechType, int> inside);

    /// <summary>What is inside, by kind.</summary>
    public Dictionary<TechType, int> Inside
    {
        get
        {
            if (IsStale)
            {
                IsStale = false;
                _inside.Clear();
                _used = CountInto(_inside);
                _total = 0;
                foreach (KeyValuePair<TechType, int> kind in _inside)
                {
                    _total += kind.Value;
                }
            }
            return _inside;
        }
    }

    public int Count(TechType type) => Inside.TryGetValue(type, out int count) ? count : 0;

    /// <summary>How many things are inside.</summary>
    public int Total => Inside.Count == 0 ? 0 : _total;

    public int UsedCells => Inside.Count == 0 ? 0 : _used;

    public int FreeCells => Math.Max(0, Cells - UsedCells);

    /// <summary>Whether things can be taken out of it with a button.</summary>
    public bool Gives => IsThere && Use is StoreUse.Open or StoreUse.CarryAll;

    /// <summary>Whether things can be put into it with a button.</summary>
    public bool Takes => IsThere && (Use == StoreUse.Open || (Use == StoreUse.CarryAll && Total > 0));

    /// <param name="own">Null or empty when nobody has named it.</param>
    public void SetLabel(string own)
    {
        own = string.IsNullOrWhiteSpace(own) ? null : own;
        if (own != Label)
        {
            Label = own;
            Words = StockRules.WordsOf(own);
            KindsNamed = StockRules.KindsIn(Words);
        }
    }
}

/// <summary>What the worker needs from the game. The tests have one of their own, with a slow line to a second player.</summary>
internal interface IStoreWorld
{
    /// <summary>All stores of the ship you are in. Empty when you are in none.</summary>
    IReadOnlyList<Shelf> Shelves { get; }

    Shelf Bag { get; }

    /// <summary>Whether you still are where you can move things: aboard and alive.</summary>
    bool IsAboard { get; }

    /// <summary>Whether everyone else would hear of a move right now.</summary>
    bool WouldShare { get; }

    /// <summary>
    /// How many players come before this one, so a different number for each of you. The first one takes from the front
    /// when things are all as good, and the others from the back.
    /// </summary>
    int Before { get; }

    string NameOf(TechType type);

    StoreKind KindOf(TechType type);

    /// <summary>The words of its name, see StockRules.WordsOf.</summary>
    string[] WordsOf(TechType type);

    int CellsOf(TechType type);

    /// <summary>Whether you said that this kind stays with you.</summary>
    bool IsKept(TechType type);

    /// <summary>Whether a wall locker with exactly this inside becomes a machine.</summary>
    bool MakesMachine(Dictionary<TechType, int> inside);

    /// <summary>Moves one thing at once and tells everyone. False when it can't be, and then nothing has changed.</summary>
    /// <param name="force">Also when there is no room.</param>
    bool Move(object thing, Shelf from, Shelf to, bool force);

    /// <summary>Uses up one thing where it lies and tells everyone. False when it can't be, and then nothing has changed.</summary>
    bool UseUp(object thing, Shelf from);
}

internal enum OrderKind
{
    Take,
    Put,
    PutAll,
    Undo,
    Fetch,
}

/// <summary>Something the worker does, and what came of it. Ask IsDone, or listen to StoreNet.Finished.</summary>
internal sealed class StoreOrder
{
    public OrderKind Kind;

    /// <summary>The kind of thing, for Take and Put.</summary>
    public TechType Type;

    /// <summary>How many things it was to move.</summary>
    public int Wanted;

    /// <summary>How many it has moved so far.</summary>
    public int Moved;

    /// <summary>The thing that it moved last. Who takes something out by hand wants this very one in the hand.</summary>
    public object Last;

    /// <summary>How many of those that moved the terminal has told you of.</summary>
    public int Told;

    /// <summary>For PutAll: how many are left in your bag at the end.</summary>
    public int Stays;

    /// <summary>For Fetch: how many parts aren't in the lockers. For Undo: how many somebody else has by now.</summary>
    public int Short;

    /// <summary>Why it did less than it was asked for.</summary>
    public StopWhy Why;
    public bool IsDone;

    /// <summary>What to show, see StockRules.Say. Null while it is still at work.</summary>
    public string Text;

    // Where the worker is with it.
    internal readonly List<KeyValuePair<TechType, int>> Wants = new(); // For what comes out of the stores.
    internal readonly List<Found> Finds = new();
    internal readonly HashSet<TechType> NoRoom = new();
    internal int At, Next, MovedWhenLooked = -1;
    internal bool HasLooked;
    internal float Waited;

    internal struct Found
    {
        public Piece Piece;
        public Shelf From;
    }
}

/// <summary>
/// Moves things between the stores and the bag, one after another, about 15 a second.
///
/// Every thing that moves is one message to the friend, so a whole bag at once would be a burst of them. The first one of
/// an order goes at once, so taking a single thing feels like taking it. Each move is whole in itself: whatever stops an
/// order in the middle, everything is in the bag or in a locker.
///
/// Nothing is remembered about what is where. Before every move it looks again, because a friend, a hand in the PDA or a
/// machine can have been there in between.
///
/// It also puts right what only happens with two players. When both of you put something into the last free cell of a
/// locker, it holds more than fits, and one can't see all of it any more. Then the last one is taken out again. And when a
/// friend takes a locker apart, it was empty in their game, or theirs would have refused. So whatever this game still sees
/// in it is there by a move that crossed with one of theirs, and would be gone with the locker. It is saved at once.
/// </summary>
internal sealed class StoreWorker
{
    // Seconds.
    internal const float Every = 1f / 15f, UndoFor = 60f, MendFor = 10f;
    private const float WaitsFor = 3f, MendEvery = 0.5f, SettleFor = 1.5f;

    // For each player before this one. When two games took their things out of a full locker in the same moment, both chose
    // the same next one, which was too full then, and so on. Now the first one does it, and mostly that is enough.
    private const float LetsOthersGoFirst = 1.5f;

    // After a pause this long, messages have piled up. A locker may have been taken apart meanwhile, and this game only
    // hears of it in the next moments.
    private const float Pause = 0.5f, CatchesUpFor = 0.3f;

    private const int MostOrders = 8;

    /// <summary>Something that was put into a store just now, or that a message put into the bag.</summary>
    private sealed class Fresh
    {
        public object Thing;
        public TechType Type;
        public Shelf Where;
        public float Age;
    }

    private struct Away
    {
        public Piece Piece;
        public Shelf To;
    }

    private readonly IStoreWorld _world;
    private readonly List<StoreOrder> _orders = new(), _finished = new();
    private readonly List<Fresh> _fresh = new();
    private readonly List<Away> _away = new(); // What Undo takes back.
    private readonly List<Piece> _pieces = new();
    private readonly List<KeyValuePair<long, Shelf>> _suited = new();
    private readonly Dictionary<TechType, int> _after = new();
    private StoreOrder _awayBy, _uses;
    private float _wait, _mendWait, _awayAge;

    public StoreWorker(IStoreWorld world) => _world = world;

    /// <summary>What it works on now, or null.</summary>
    public StoreOrder Current => _orders.Count > 0 ? _orders[0] : null;

    /// <summary>How many things Undo would take back. 0 a minute after they were put away.</summary>
    public int CanUndo => _away.Count;

    // ---------- Orders ----------

    /// <param name="count">0 for all there are.</param>
    public StoreOrder Take(TechType type, int count)
    {
        int all = CountStores(type);
        var order = new StoreOrder { Kind = OrderKind.Take, Type = type, Wanted = count > 0 && all > 0 ? count : all };
        order.Wants.Add(new KeyValuePair<TechType, int>(type, order.Wanted));
        return Begin(order);
    }

    /// <summary>Takes from the stores what the bag doesn't have yet of all this.</summary>
    public StoreOrder Fetch(IEnumerable<KeyValuePair<TechType, int>> parts)
    {
        var order = new StoreOrder { Kind = OrderKind.Fetch };
        var all = new Dictionary<TechType, int>(); // The same part can be in two recipes, and the bag has it only once.
        foreach (KeyValuePair<TechType, int> part in parts)
        {
            all[part.Key] = (all.TryGetValue(part.Key, out int before) ? before : 0) + part.Value;
        }
        foreach (KeyValuePair<TechType, int> part in all)
        {
            int missing = part.Value - _world.Bag.Count(part.Key);
            if (missing > 0)
            {
                order.Wants.Add(new KeyValuePair<TechType, int>(part.Key, missing));
                order.Wanted += missing;
            }
        }
        return Begin(order);
    }

    /// <param name="count">0 for all there are, also what you hold or have in a quick slot.</param>
    public StoreOrder Put(TechType type, int count)
    {
        var order = new StoreOrder { Kind = OrderKind.Put, Type = type };
        _pieces.Clear();
        _world.Bag.List(type, _pieces);
        _pieces.Sort(StockRules.WorstFirst);
        order.Wanted = count > 0 ? count : _pieces.Count;
        for (int i = 0; i < _pieces.Count && i < order.Wanted; i++)
        {
            order.Finds.Add(new StoreOrder.Found { Piece = _pieces[i], From = _world.Bag });
        }
        return Begin(order);
    }

    /// <summary>Puts this very thing away, and not another one of its kind, because it is the one in your hand.</summary>
    public StoreOrder PutThis(object thing, TechType type)
    {
        var order = new StoreOrder { Kind = OrderKind.Put, Type = type };
        _pieces.Clear();
        _world.Bag.List(type, _pieces);
        foreach (Piece piece in _pieces)
        {
            if (ReferenceEquals(piece.Thing, thing))
            {
                order.Wanted = 1;
                order.Finds.Add(new StoreOrder.Found { Piece = piece, From = _world.Bag });
            }
        }
        return Begin(order);
    }

    /// <summary>Puts the whole bag away, but for what stays with you: see StockRules.LeaveWhatStays.</summary>
    public StoreOrder PutAllAway()
    {
        var order = new StoreOrder { Kind = OrderKind.PutAll };
        _pieces.Clear();
        foreach (TechType type in _world.Bag.Inside.Keys)
        {
            _world.Bag.List(type, _pieces);
        }
        StockRules.LeaveWhatStays(_pieces, _world.KindOf, _world.IsKept);
        order.Wanted = _pieces.Count;
        foreach (Piece piece in _pieces)
        {
            order.Finds.Add(new StoreOrder.Found { Piece = piece, From = _world.Bag });
        }
        return Begin(order);
    }

    /// <summary>
    /// Takes back what was put away last, by Put or PutAllAway, wherever nobody has moved it since. Also in the middle of
    /// it, which stops it.
    /// </summary>
    public StoreOrder Undo()
    {
        for (int i = _orders.Count - 1; i >= 0; i--)
        {
            if (_orders[i].Kind is OrderKind.Put or OrderKind.PutAll)
            {
                End(_orders[i], StopWhy.Stopped);
            }
        }
        var order = new StoreOrder { Kind = OrderKind.Undo };
        for (int i = _away.Count - 1; i >= 0; i--)
        {
            Away away = _away[i];
            if (away.To.Has(away.Piece.Thing))
            {
                order.Finds.Add(new StoreOrder.Found { Piece = away.Piece, From = away.To });
            }
            else if (!_world.Bag.Has(away.Piece.Thing)) // Otherwise you took it back yourself.
            {
                order.Short++;
            }
        }
        order.Wanted = order.Finds.Count;
        _away.Clear();
        _awayBy = null;
        return Begin(order);
    }

    /// <summary>Ends whatever is being done. What has moved stays where it is.</summary>
    public void Stop(StopWhy why)
    {
        while (_orders.Count > 0)
        {
            End(_orders[_orders.Count - 1], why);
        }
    }

    /// <summary>You left the ship, or the session ended.</summary>
    public void Reset()
    {
        Stop(StopWhy.Left);
        _fresh.Clear();
        _away.Clear();
        _awayBy = null;
        _uses = null;
        _wait = 0f;
    }

    /// <summary>The orders that ended since the last call.</summary>
    public void TakeFinished(List<StoreOrder> into)
    {
        into.AddRange(_finished);
        _finished.Clear();
    }

    private StoreOrder Begin(StoreOrder order)
    {
        if (order.Wanted == 0 || _orders.Count >= MostOrders)
        {
            End(order, order.Wanted > 0 ? StopWhy.NotNow
                : order.Kind is OrderKind.Take or OrderKind.Put ? StopWhy.NoMore : StopWhy.None);
            return order;
        }
        // Whoever takes a single thing doesn't wait until the whole bag is put away.
        int at = _orders.Count;
        while (order.Kind != OrderKind.PutAll && at > 0 && _orders[at - 1].Kind == OrderKind.PutAll)
        {
            at--;
        }
        _orders.Insert(at, order);
        if (at == 0 && _wait <= 0f)
        {
            Work(0f);
        }
        return order;
    }

    private void End(StoreOrder order, StopWhy why)
    {
        order.Why = why;
        order.IsDone = true;
        order.Stays = _world.Bag?.Total ?? 0; // None when the game itself ends.
        order.Text = StockRules.Say(order, order.Type == TechType.None ? null : _world.NameOf(order.Type));
        _orders.Remove(order);
        _finished.Add(order);
    }

    private int CountStores(TechType type)
    {
        int count = 0;
        foreach (Shelf shelf in _world.Shelves)
        {
            count += shelf.Gives ? shelf.Count(type) : 0;
        }
        return count;
    }

    // ---------- Work ----------

    /// <summary>Called every frame.</summary>
    public void Tick(float seconds)
    {
        _uses = null;
        _wait = seconds > Pause ? Math.Max(_wait, CatchesUpFor) : _wait - seconds;
        _awayAge += seconds;
        if (_awayAge > UndoFor && _away.Count > 0 && !_orders.Contains(_awayBy))
        {
            _away.Clear();
        }
        Mend(seconds);
        if (_orders.Count > 0 && _wait <= 0f)
        {
            Work(seconds);
        }
    }

    private void Work(float seconds)
    {
        StoreOrder order = _orders[0];
        if (!_world.IsAboard)
        {
            Stop(StopWhy.Left);
            return;
        }
        if (!_world.WouldShare)
        {
            order.Waited += seconds;
            if (order.Waited > WaitsFor)
            {
                End(order, StopWhy.NotNow);
            }
            return;
        }
        order.Waited = 0f;
        bool isAway = order.Kind is OrderKind.Put or OrderKind.PutAll;
        bool moved = isAway ? PutNext(order) : order.Kind == OrderKind.Undo ? BringBackNext(order) : TakeNext(order);
        if (moved)
        {
            _wait = Every;
        }
        if (IsThrough(order))
        {
            StopWhy why = order.Why == StopWhy.None && order.Moved < order.Wanted ? StopWhy.NoMore : order.Why;
            End(order, order.Kind == OrderKind.PutAll && why == StopWhy.NoMore ? StopWhy.None : why);
        }
    }

    private static bool IsThrough(StoreOrder order) =>
        order.Moved >= order.Wanted
        || (order.Kind is OrderKind.Take or OrderKind.Fetch ? order.At >= order.Wants.Count : order.Next >= order.Finds.Count);

    // ---------- Out of the stores ----------

    private bool TakeNext(StoreOrder order)
    {
        while (order.At < order.Wants.Count)
        {
            KeyValuePair<TechType, int> want = order.Wants[order.At];
            StopWhy why = want.Value > 0 ? TakeOne(order, want.Key) : StopWhy.None;
            if (why == StopWhy.None && want.Value > 0)
            {
                order.Moved++;
                order.Wants[order.At] = new KeyValuePair<TechType, int>(want.Key, want.Value - 1);
                return true;
            }
            if (why != StopWhy.None)
            {
                order.Why = order.Why == StopWhy.BagFull ? order.Why : why;
                order.Short += why == StopWhy.NoMore ? want.Value : 0;
            }
            order.At++; // On with the next part of a recipe. A smaller one may still fit.
            order.Finds.Clear();
            order.HasLooked = false;
        }
        return false;
    }

    private StopWhy TakeOne(StoreOrder order, TechType type)
    {
        if (!_world.Bag.HasRoomFor(type))
        {
            return StopWhy.BagFull;
        }
        bool isBlocked = false;
        while (NextFound(order, type, out StoreOrder.Found found))
        {
            if (!KeepsLocker(found.From, type))
            {
                isBlocked = true;
            }
            else if (_world.Move(found.Piece.Thing, found.From, _world.Bag, false))
            {
                order.Last = found.Piece.Thing;
                return StopWhy.None;
            }
        }
        return isBlocked ? StopWhy.Blocked : StopWhy.NoMore;
    }

    private bool NextFound(StoreOrder order, TechType type, out StoreOrder.Found found)
    {
        while (true)
        {
            while (order.HasLooked && order.Next < order.Finds.Count)
            {
                found = order.Finds[order.Next++];
                if (found.From.Gives && found.From.Has(found.Piece.Thing))
                {
                    return true;
                }
            }
            // Someone may have put in more since the last look. Without a move in between, looking again finds the same.
            if (order.HasLooked && order.MovedWhenLooked == order.Moved)
            {
                found = default;
                return false;
            }
            order.HasLooked = true;
            order.MovedWhenLooked = order.Moved;
            Look(order, type);
        }
    }

    private void Look(StoreOrder order, TechType type)
    {
        order.Finds.Clear();
        order.Next = 0;
        foreach (Shelf shelf in _world.Shelves)
        {
            if (!shelf.Gives || shelf.Count(type) == 0)
            {
                continue;
            }
            _pieces.Clear();
            shelf.List(type, _pieces);
            foreach (Piece piece in _pieces)
            {
                order.Finds.Add(new StoreOrder.Found { Piece = piece, From = shelf });
            }
        }
        bool front = _world.Before == 0;
        if (order == _uses)
        {
            order.Finds.Sort((a, b) => StockRules.BestFirst(b.Piece, a.Piece, !front)); // The worst first, from the same end.
            return;
        }
        order.Finds.Sort((a, b) => StockRules.BestFirst(a.Piece, b.Piece, front));
    }

    /// <summary>
    /// Whether a thing can be taken out without making a machine of its locker. When all that would be left are the exact
    /// parts of one, a part of it goes to another locker first.
    /// </summary>
    /// <param name="orBag">When no other locker has room, the part may go into the bag.</param>
    private bool KeepsLocker(Shelf shelf, TechType type, bool orBag = false)
    {
        if (!WouldBeMachine(shelf, type, -1))
        {
            return true;
        }
        foreach (TechType part in new List<TechType>(shelf.Inside.Keys))
        {
            Shelf other = part == type ? null : Best(part, shelf) ?? (orBag && _world.Bag.HasRoomFor(part) ? _world.Bag : null);
            if (other == null)
            {
                continue;
            }
            _pieces.Clear();
            shelf.List(part, _pieces);
            if (_pieces.Count > 0 && _world.Move(_pieces[0].Thing, shelf, other, false))
            {
                return true;
            }
        }
        return false;
    }

    // ---------- Used up where it lies ----------

    /// <summary>
    /// Uses up one of these in its locker, for somebody who crafts or builds: the emptiest battery first, as the game does
    /// with your bag. Of things that are all as good, one player uses the first and the other one the last. So when both of
    /// you craft in the same moment, you use different ones, unless there is only one left.
    ///
    /// Whoever crafts has seen that there are enough, so this uses whatever Gives. When a wall locker would be left with
    /// exactly the parts of a machine, one of them goes to another locker, or into the bag. Only when everything is full, the
    /// locker is left like that. That harms nothing in it, and the machine stops when a part is taken out.
    /// </summary>
    /// <returns>Where it was, or null when there is none that can be used.</returns>
    public Shelf UseUp(TechType type)
    {
        if (!_world.IsAboard)
        {
            return null;
        }
        if (_uses == null || _uses.Type != type)
        {
            // One look is enough for all that a recipe needs of a kind. Whatever is found is asked again before it is used.
            _uses = new StoreOrder { Kind = OrderKind.Take, Type = type };
        }
        StoreOrder.Found left = default;
        while (NextFound(_uses, type, out StoreOrder.Found found))
        {
            bool isKept = !WouldBeMachine(found.From, type, -1) || (_world.WouldShare && KeepsLocker(found.From, type, true));
            if (!isKept)
            {
                left = left.From == null ? found : left;
            }
            else if (IsUsedUp(found))
            {
                return found.From;
            }
        }
        return left.From != null && IsUsedUp(left) ? left.From : null;
    }

    private bool IsUsedUp(StoreOrder.Found found)
    {
        bool isUsed = _world.UseUp(found.Piece.Thing, found.From);
        _uses.Moved += isUsed ? 1 : 0;
        return isUsed;
    }

    // ---------- Into the stores ----------

    private bool PutNext(StoreOrder order)
    {
        while (order.Next < order.Finds.Count)
        {
            Piece piece = order.Finds[order.Next++].Piece;
            if (!_world.Bag.Has(piece.Thing) || order.NoRoom.Contains(piece.Type) || (order.Kind == OrderKind.PutAll && IsInUse(piece)))
            {
                continue;
            }
            Shelf to = Best(piece.Type, null);
            if (to == null)
            {
                order.NoRoom.Add(piece.Type); // Something smaller may still fit.
                order.Why = StopWhy.StoresFull;
            }
            else if (_world.Move(piece.Thing, _world.Bag, to, false))
            {
                order.Moved++;
                order.Last = piece.Thing;
                if (_awayBy != order)
                {
                    _awayBy = order;
                    _away.Clear();
                }
                _awayAge = 0f;
                _away.Add(new Away { Piece = piece, To = to });
                return true;
            }
        }
        return false;
    }

    /// <summary>A whole bag takes a few seconds, and by now this may be in your hand or in a quick slot.</summary>
    private bool IsInUse(Piece piece)
    {
        _pieces.Clear();
        _world.Bag.List(piece.Type, _pieces);
        return _pieces.Exists(now => now.InUse && ReferenceEquals(now.Thing, piece.Thing));
    }

    private bool BringBackNext(StoreOrder order)
    {
        while (order.Next < order.Finds.Count)
        {
            StoreOrder.Found found = order.Finds[order.Next++];
            if (!found.From.Gives || !found.From.Has(found.Piece.Thing))
            {
                order.Short++; // Somebody was faster.
            }
            else if (!_world.Bag.HasRoomFor(found.Piece.Type))
            {
                order.Why = StopWhy.BagFull;
            }
            else if (!KeepsLocker(found.From, found.Piece.Type))
            {
                order.Why = StopWhy.Blocked;
            }
            else if (_world.Move(found.Piece.Thing, found.From, _world.Bag, false))
            {
                order.Moved++;
                order.Last = found.Piece.Thing;
                return true;
            }
        }
        return false;
    }

    /// <summary>The locker that suits a thing best and has room for it, or null. See StockRules.Suits.</summary>
    internal Shelf Best(TechType type, Shelf butNot)
    {
        StoreKind kind = _world.KindOf(type);
        string[] words = _world.WordsOf(type);
        int cells = _world.CellsOf(type);
        _suited.Clear();
        foreach (Shelf shelf in _world.Shelves)
        {
            int free = shelf.FreeCells - shelf.Spare;
            if (free < cells || !shelf.Takes || ReferenceEquals(shelf, butNot))
            {
                continue;
            }
            int sameKind = 0;
            foreach (KeyValuePair<TechType, int> thing in shelf.Inside)
            {
                sameKind += _world.KindOf(thing.Key) == kind ? thing.Value : 0;
            }
            long suits = StockRules.Suits(StockRules.Names(shelf.Words, words), shelf.KindsNamed, kind, shelf.Words != null,
                shelf.Count(type), sameKind, free);
            _suited.Add(new KeyValuePair<long, Shelf>(suits, shelf));
        }
        // Asking for room makes the locker sort itself, so only the best few are asked.
        while (_suited.Count > 0)
        {
            int best = 0;
            for (int i = 1; i < _suited.Count; i++)
            {
                best = _suited[i].Key > _suited[best].Key ? i : best;
            }
            Shelf shelf = _suited[best].Value;
            if (shelf.HasRoomFor(type) && !WouldBeMachine(shelf, type, 1))
            {
                return shelf;
            }
            _suited.RemoveAt(best);
        }
        return null;
    }

    /// <summary>Whether a wall locker would become a machine with one more, or one less, of something.</summary>
    internal bool WouldBeMachine(Shelf shelf, TechType type, int by)
    {
        if (!shelf.CanBeMachine)
        {
            return false;
        }
        _after.Clear();
        foreach (KeyValuePair<TechType, int> thing in shelf.Inside)
        {
            _after[thing.Key] = thing.Value;
        }
        int left = shelf.Count(type) + by;
        _after[type] = left;
        if (left <= 0)
        {
            _after.Remove(type);
        }
        return _world.MakesMachine(_after);
    }

    // ---------- What goes wrong with two players ----------

    /// <summary>
    /// You put this into a store, with a button or by hand. Or this game had to say that it lies there, see Crossings, and
    /// then it also sees to it that it fits.
    /// </summary>
    public void NotePut(object thing, TechType type, Shelf where) => Note(thing, type, where);

    /// <summary>A message put this into your bag, whether there was room or not.</summary>
    public void NoteGiven(object thing, TechType type) => Note(thing, type, _world.Bag);

    private void Note(object thing, TechType type, Shelf where)
    {
        _fresh.RemoveAll(one => ReferenceEquals(one.Thing, thing));
        _fresh.Add(new Fresh { Thing = thing, Type = type, Where = where });
    }

    /// <summary>
    /// A friend leaves, and in this game something lies in their bag that was yours in theirs, see Crossings.Unsettled. It
    /// goes back to where you had it. When that is your bag and it is full by now, it goes on into a locker, see Mend.
    /// </summary>
    public void TakeBack(object thing, TechType type, Shelf from, Shelf mine)
    {
        Shelf to = mine != null && mine.Takes && !WouldBeMachine(mine, type, 1) ? mine : _world.Bag;
        if (_world.Move(thing, from, to, true))
        {
            Note(thing, type, to);
        }
    }

    /// <returns>True when it has moved something.</returns>
    private bool SaveFromUnfinished()
    {
        for (int i = 0; i < _world.Shelves.Count; i++) // Every frame, so without anything to clean up after.
        {
            Shelf shelf = _world.Shelves[i];
            // What is in a machine or a carry-all has rules of its own.
            if (shelf.IsThere || shelf.Use is not (StoreUse.Open or StoreUse.Private) || shelf.Total == 0 || !_world.WouldShare)
            {
                continue;
            }
            _pieces.Clear();
            foreach (TechType type in shelf.Inside.Keys)
            {
                shelf.List(type, _pieces);
            }
            foreach (Piece piece in _pieces)
            {
                if (_world.Move(piece.Thing, shelf, Best(piece.Type, shelf) ?? _world.Bag, true))
                {
                    return true; // One a frame is quick enough.
                }
            }
        }
        return false;
    }

    private void Mend(float seconds)
    {
        if (SaveFromUnfinished())
        {
            return;
        }
        _mendWait -= seconds;
        bool looksForRoom = _mendWait <= 0f;
        _mendWait = looksForRoom ? MendEvery : _mendWait;
        for (int i = _fresh.Count - 1; i >= 0; i--)
        {
            Fresh one = _fresh[i];
            one.Age += seconds;
            if (one.Age > MendFor || !one.Where.Has(one.Thing))
            {
                _fresh.RemoveAt(i);
                continue;
            }
            bool isTakenApart = !one.Where.IsThere;
            // The last one in is the first one out. The friend's game does the same with what is theirs.
            bool isTooMany = !isTakenApart && looksForRoom && one.Age > SettleFor + LetsOthersGoFirst * _world.Before
                && one.Where.IsOverfull;
            if ((!isTakenApart && !isTooMany) || !_world.WouldShare)
            {
                continue;
            }
            if (isTooMany && !KeepsLocker(one.Where, one.Type))
            {
                continue;
            }
            Shelf to = Best(one.Type, one.Where);
            bool isMoved = to != null ? _world.Move(one.Thing, one.Where, to, false)
                : !ReferenceEquals(one.Where, _world.Bag) && (isTakenApart || _world.Bag.HasRoomFor(one.Type))
                    && _world.Move(one.Thing, one.Where, _world.Bag, isTakenApart);
            if (isMoved)
            {
                return; // The list may have changed. One a frame is quick enough.
            }
        }
    }
}
