using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>The whole match in a mail: for a friend who comes back, comes later, or has missed something.</summary>
internal sealed partial class PoolMatch
{
    private readonly PoolLayout _readLies = new(), _readBefore = new(), _readEnd = new();
    private readonly List<PoolTouch> _readTouches = new(8);
    private readonly List<byte> _readSay = new(8);

    /// <summary>
    /// While balls run, it is the match before the shot with the strike behind it. So the friend sees the shot, too, and
    /// its result comes as always.
    /// </summary>
    internal void Write(BitBook to)
    {
        bool isRunning = Moment is PoolMoment.Shot or PoolMoment.Waits;
        to.Put(Number, 8);
        PoolCodec.Write(to, Rules);
        to.Put(_shot, 8);
        to.Put(_number, 8);
        to.Put((uint)_author, 2);
        to.Put((uint)Layout.Check(), 16);
        to.Put((uint)Fold(_judge.Check()), 16);
        _judge.Write(to);
        to.Put((uint)Math.Min(15, _judge.Say.Count), 4);
        for (int i = 0; i < Math.Min(15, _judge.Say.Count); i++)
        {
            to.Put(_judge.Say[i], 8);
        }
        PoolSheet.Write(to, Layout, null);
        PoolSheet.Write(to, _before, Layout);
        PoolSheet.Write(to, _end, _before);
        FactsBook.Write(to, in _facts);
        to.Put(_calledBall, 5);
        to.Put(_calledPocket, 3);
        to.Put(_isSafety);
        to.Put(_isPushOut);
        to.Put(Tenths(Clock), 16);
        to.Put(isRunning);
        if (isRunning)
        {
            to.Put(_striker == Side.B);
            PoolCodec.Write(to, _strike.Strike);
            to.Put((uint)_touchCount, 6);
            for (int i = 0; i < _touchCount; i++)
            {
                PoolCodec.Write(to, _touches[i]);
            }
        }
    }

    internal static bool TryReadHead(BitBook from, out byte number, out PoolRules rules)
    {
        number = (byte)from.Take(8);
        return PoolCodec.TryRead(from, out rules);
    }

    private void HearWhole(string text, BitBook book)
    {
        if (!TryReadHead(book, out byte number, out _) || number != Number)
        {
            return;
        }
        _heardAt = _shown;
        _isBeatDue = true;
        byte shot = (byte)book.Take(8), change = (byte)book.Take(8);
        if (_whole != null && Ahead(shot, change, _wholeShot, _wholeNumber) < 0)
        {
            return;
        }
        _whole = text;
        _wholeShot = shot;
        _wholeNumber = change;
        // While the balls run here nobody may see how it ends. A shot that waits for its result has ended already.
        if (Moment != PoolMoment.Shot)
        {
            TakeWhole();
        }
    }

    /// <summary>Whether it is taken or not: after it I know as much as he does.</summary>
    private void TakeWhole()
    {
        BitBook book = PoolSheet.Open(_whole, out _);
        _whole = null;
        TryReadHead(book, out _, out PoolRules rules);
        int at = book.At;
        byte shot = (byte)book.Take(8), number = (byte)book.Take(8);
        var author = (Side)book.Take(2);
        bool isSame = (int)book.Take(16) == Layout.Check() & (int)book.Take(16) == Fold(_judge.Check()) & author == _author;
        int ahead = Ahead(shot, number, _shot, _number);
        _wants = false;
        if (!_isEmpty && (ahead < 0 || (ahead == 0 && (isSame || !IsFriendRight(author)))))
        {
            return;
        }
        book.GoTo(at);
        SetRules(rules);
        TryRead(book);
    }

    /// <summary>Everything behind the head. When it makes no sense, nothing has changed.</summary>
    internal bool TryRead(BitBook from)
    {
        byte shot = (byte)from.Take(8), number = (byte)from.Take(8);
        var author = (Side)from.Take(2);
        from.Take(32); // Two checks, for whoever wants to know whether it is worth reading.
        if (author > Side.B || !_next.TryRead(from))
        {
            return false;
        }
        _readSay.Clear();
        for (int left = (int)from.Take(4); left > 0; left--)
        {
            _readSay.Add((byte)from.Take(8));
        }
        PoolSheet.Read(from, _readLies, null);
        PoolSheet.Read(from, _readBefore, _readLies);
        PoolSheet.Read(from, _readEnd, _readBefore);
        PoolFacts facts = FactsBook.Read(from);
        byte calledBall = (byte)from.Take(5), calledPocket = (byte)from.Take(3);
        bool isSafety = from.TakeFlag(), isPushOut = from.TakeFlag();
        double clock = from.Take(16) / 10.0;
        bool isRunning = from.TakeFlag();
        Side striker = isRunning && from.TakeFlag() ? Side.B : Side.A;
        PoolStrike strike = default;
        if (from.IsPastEnd || (isRunning && !(PoolCodec.TryRead(from, out strike) && PoolSheet.TryRead(from, _readTouches))))
        {
            return false;
        }

        Keep();
        bool isNews = _readSay.Count > 0 && (shot != _shot || _number == 0);
        bool isMoved = !IsSame(_readLies, Layout);
        (_judge, _next) = (_next, _judge);
        _judge.Say.Clear();
        _judge.Say.AddRange(_readSay);
        Layout.CopyFrom(_readLies);
        _before.CopyFrom(_readBefore);
        _end.CopyFrom(_readEnd);
        _facts = facts;
        _calledBall = calledBall;
        _calledPocket = calledPocket;
        _isSafety = isSafety;
        _isPushOut = isPushOut;
        _clock = clock;
        _said = Said.Nothing;
        _result.IsThere = false;
        _isMine = _isUnsent = false;
        _differsSince = double.PositiveInfinity;
        _hasBeat = _isEmpty = false; // His last beat was about something else.
        _isBeatDue = true;
        DropQuestion();
        if (isRunning)
        {
            var message = new StrikeMessage
            {
                Game = Number, Shot = shot, CueX = Layout.X[PoolBalls.Cue], CueY = Layout.Y[PoolBalls.Cue], Strike = strike,
            };
            Start(message, striker, _shown, isMine: _line == null || author == Me);
            for (int i = 0; i < _readTouches.Count; i++)
            {
                if (Run.Touch(_readTouches[i]))
                {
                    Remember(i, _readTouches[i]);
                }
            }
            return true;
        }
        _shot = shot;
        _number = number;
        _author = author;
        _ahead.IsThere &= _ahead.Shot == (byte)(_shot + 1);
        Moment = PoolMoment.Settle;
        _settledAt = _shown + _settle;
        if (isNews)
        {
            Say(PoolNewsKind.Called, Now.Turn, _shown);
        }
        Changed(isMoved);
        return true;
    }
}
