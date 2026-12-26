using System;
using System.Collections.Generic;

namespace HundoBuddy.Tennis;

/// <summary>
/// Two matches in one PC, without delay. For playing alone.
///
/// A message is handed to the other match at once, as the real wire does with one that arrives. But an answer that this
/// match gives while it is told something waits until its own next message, one frame later: the one who asked is still in
/// the middle of its own work then, and no match may be called while it is busy.
/// </summary>
internal sealed class DirectLink : ITennisLink
{
    private struct Message
    {
        public byte Type, Data;
        public Seven Floats;
        public string Sheet; // Or null.
    }

    [ThreadStatic] private static int _depth; // More than 0: some match is being told something right now.

    private readonly Func<TennisMatch> _other;
    private readonly Func<double> _now;
    private readonly Queue<Message> _waiting = new();

    /// <param name="other">Null while there is no other match. What is sent then is lost.</param>
    /// <param name="now">The clock of both, without the time that a picture is ahead.</param>
    public DirectLink(Func<TennisMatch> other, Func<double> now)
    {
        _other = other;
        _now = now;
    }

    public void Event(byte type, byte data, in Seven floats, bool isUrgent) => Send(new Message { Type = type, Data = data, Floats = floats });

    public void Sheet(string text) => Send(new Message { Sheet = text });

    public void Stream(double head, in Seven bat, bool hasCopy, in Seven copy, bool hasHand, in Seven hand)
    {
        if (_depth > 0)
        {
            return; // The next picture brings the next one.
        }
        Empty();
        TennisMatch match = _other();
        if (match == null)
        {
            return;
        }
        // Both have the same clock, so the picture that is shown now is the one that this pose was taken for.
        double now = _now(), shown = StreamHead.TryRead(head, out StreamHead read) ? now + Codec.Since(read.Stamp, Codec.StampOf(now)) : now;
        _depth++;
        try
        {
            match.OnStream(head, true, bat, hasCopy, copy, hasHand, hand, shown);
        }
        finally
        {
            _depth--;
        }
    }

    private void Send(in Message message)
    {
        _waiting.Enqueue(message);
        if (_depth == 0)
        {
            Empty();
        }
    }

    private void Empty()
    {
        while (_waiting.Count > 0)
        {
            Message message = _waiting.Dequeue();
            TennisMatch match = _other();
            if (match == null)
            {
                continue;
            }
            _depth++;
            try
            {
                if (message.Sheet != null)
                {
                    match.OnSheet(message.Sheet, _now());
                }
                else
                {
                    match.OnEvent(message.Type, message.Data, message.Floats, _now());
                }
            }
            finally
            {
                _depth--;
            }
        }
    }
}
