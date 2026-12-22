using System;
using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>
/// Decides when a "player drew or put away an item" message can be applied. Pure logic, no Unity or Nitrox,
/// so it can be tested on its own. See HeldItemFix for why draws sometimes have to wait.
///
/// A player holds one item at a time, so at most one draw per player ever waits:
///   - a newer draw replaces it,
///   - putting the same item away cancels it, and neither message is applied,
///   - it is dropped if the item never turns up.
/// </summary>
internal sealed class HeldItemQueue
{
    private sealed class Waiting
    {
        public Guid Item;
        public object Message;
        public float Deadline;
    }

    private readonly Dictionary<ushort, Waiting> _waiting = new();
    private readonly List<ushort> _scratch = new();
    private readonly float _patience;

    public HeldItemQueue(float patienceSeconds)
    {
        _patience = patienceSeconds;
    }

    public int Count => _waiting.Count;

    /// <summary>Takes a new message. True means apply it now; false means it waits or has been cancelled.</summary>
    public bool Offer(ushort player, Guid item, bool isDraw, object message, Func<object, bool> ready, float now)
    {
        if (!isDraw)
        {
            if (_waiting.TryGetValue(player, out Waiting waiting) && waiting.Item == item)
            {
                _waiting.Remove(player); // Drawn and put away before it ever appeared: nothing to show.
                return false;
            }
            return true;
        }

        _waiting.Remove(player);
        if (ready(message))
        {
            return true;
        }
        _waiting[player] = new Waiting { Item = item, Message = message, Deadline = now + _patience };
        return false;
    }

    /// <summary>Applies every waiting draw whose item has turned up, and drops the ones that waited too long.</summary>
    public void Tick(float now, Func<object, bool> ready, Action<object> apply, Action<ushort> gaveUp)
    {
        if (_waiting.Count == 0)
        {
            return;
        }
        _scratch.Clear();
        _scratch.AddRange(_waiting.Keys);
        foreach (ushort player in _scratch)
        {
            if (!_waiting.TryGetValue(player, out Waiting waiting))
            {
                continue;
            }
            if (ready(waiting.Message))
            {
                _waiting.Remove(player); // First, so a failure while applying can't repeat every frame.
                apply(waiting.Message);
            }
            else if (now >= waiting.Deadline)
            {
                _waiting.Remove(player);
                gaveUp(player);
            }
        }
    }

    public void Clear() => _waiting.Clear();
}
