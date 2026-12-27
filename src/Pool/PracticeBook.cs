namespace HundoBuddy.Pool;

/// <summary>
/// The practice table remembers how the balls lay: undo and redo, fifty steps each, and "the same shot again". One step
/// is a shot, a ball that was moved, or a new rack.
/// </summary>
internal sealed class PracticeBook
{
    internal const int Steps = 50;

    /// <summary>The oldest is written over when there are more than fifty.</summary>
    private sealed class Pile
    {
        private readonly PoolLayout[] _layouts = new PoolLayout[Steps];
        private int _next;

        public Pile()
        {
            for (int i = 0; i < Steps; i++)
            {
                _layouts[i] = new PoolLayout();
            }
        }

        public int Count { get; private set; }

        public void Push(PoolLayout layout)
        {
            _layouts[_next].CopyFrom(layout);
            _next = (_next + 1) % Steps;
            Count = Count < Steps ? Count + 1 : Steps;
        }

        public void Pop(PoolLayout to)
        {
            _next = (_next + Steps - 1) % Steps;
            Count--;
            to.CopyFrom(_layouts[_next]);
        }

        public void Clear() => Count = 0;
    }

    private readonly Pile _past = new(), _future = new();
    private readonly PoolLayout _shot = new(), _now = new();

    public bool CanUndo => _past.Count > 0;

    public bool CanRedo => _future.Count > 0;

    public bool HasShot { get; private set; }

    /// <summary>Before anything changes on the table. Whatever could be done again is forgotten.</summary>
    public void Keep(PoolLayout now)
    {
        _past.Push(now);
        _future.Clear();
    }

    /// <summary>The same, and from here "the same shot again" goes on.</summary>
    public void KeepShot(PoolLayout now)
    {
        Keep(now);
        _shot.CopyFrom(now);
        HasShot = true;
    }

    public bool TryUndo(PoolLayout now, PoolLayout to) => TryStep(_past, _future, now, to);

    public bool TryRedo(PoolLayout now, PoolLayout to) => TryStep(_future, _past, now, to);

    private bool TryStep(Pile from, Pile back, PoolLayout now, PoolLayout to)
    {
        if (from.Count == 0)
        {
            return false;
        }
        _now.CopyFrom(now); // Both may be the same layout.
        from.Pop(to);
        back.Push(_now);
        return true;
    }

    /// <summary>The balls as they lay before the last shot. That is a step of its own and can be undone.</summary>
    public bool TrySame(PoolLayout now, PoolLayout to)
    {
        if (!HasShot)
        {
            return false;
        }
        Keep(now);
        to.CopyFrom(_shot);
        return true;
    }

    public void Clear()
    {
        _past.Clear();
        _future.Clear();
        HasShot = false;
    }
}
