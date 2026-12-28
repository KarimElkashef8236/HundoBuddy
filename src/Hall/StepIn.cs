using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddy.Halls;

/// <summary>What has become of my "Play me".</summary>
internal enum StepNews : byte { None, Yes, No, NoAnswer }

/// <summary>
/// "Play me", said by somebody who looks on, and the answer of whoever plays. The same for both games.
///
/// Either message can get lost while Nitrox reconnects, so the question is said again until there is an answer, and has a
/// number: whoever has answered it already says the same again. It never stays open. After half a minute without an answer
/// both forget it. No game objects and no clock.
/// </summary>
internal sealed class StepIn
{
    // Seconds. The question goes from the panel a little before he who asked gives up, so no "yes" comes too late.
    private static double _asksFor = 30, _shownFor = 28, _again = 2;

    private readonly Queue<TableMessage> _messages = new();
    private StepNews _news;

    // My own question.
    private uint _number;
    private ushort _whom;
    private double _askedAt, _nextAsk;

    // Somebody else's.
    private ushort _asker;
    private uint _theirs, _answered;
    private bool _wasYes;
    private double _theirsAt;
    private HallKind _theirKind;

    /// <param name="seed">So that a game that has started anew doesn't ask with a number that was answered before.</param>
    public StepIn(int seed) => _number = (uint)seed & 0x7FFFFF;

    /// <summary>I have asked and wait for the answer.</summary>
    public bool IsAsking { get; private set; }

    /// <summary>The game that I want to play with him.</summary>
    public HallKind Wants { get; private set; }

    public void Ask(ushort whom, HallKind kind, double now)
    {
        if (IsAsking || kind == HallKind.None)
        {
            return;
        }
        IsAsking = true;
        _whom = whom;
        Wants = kind;
        _askedAt = now;
        _number = (_number + 1) & 0xFFFFFF;
        _number = _number == 0 ? 1 : _number;
        Say(TableKind.WantsIn, whom, _number, true, now);
    }

    /// <summary>Never mind. Safe to call at any time.</summary>
    public void TakeBack(double now)
    {
        if (IsAsking)
        {
            IsAsking = false;
            Say(TableKind.WantsIn, _whom, _number, false, now);
        }
    }

    /// <summary>Somebody who looks on at this game of mine wants to play me. The panel asks.</summary>
    public bool IsAsked(HallKind mine, out ushort who)
    {
        who = _asker;
        return _theirs != 0 && mine != HallKind.None && _theirKind == mine;
    }

    public void Answer(bool isYes)
    {
        if (_theirs == 0)
        {
            return;
        }
        _answered = _theirs;
        _wasYes = isYes;
        _theirs = 0;
        SayAnswer();
    }

    private void SayAnswer() => _messages.Enqueue(new TableMessage
    {
        What = TableKind.PlayMe, Version = TennisTalk.Version, MatchId = _asker, KeptMatch = _answered, DoesAsk = _wasYes,
    });

    private void Say(TableKind what, ushort whom, uint number, bool isOpen, double now)
    {
        _nextAsk = now + _again;
        _messages.Enqueue(new TableMessage
        {
            What = what, Version = TennisTalk.Version, MatchId = whom, KeptMatch = number, DoesAsk = isOpen, Round = (byte)Wants,
        });
    }

    /// <param name="me">My number in Nitrox. Everybody hears these messages.</param>
    /// <param name="mine">What I play.</param>
    public void Hear(ushort sender, in TableMessage message, ushort me, HallKind mine, double now)
    {
        if (message.Version != TennisTalk.Version || message.MatchId != me || message.KeptMatch == 0)
        {
            return;
        }
        if (message.What == TableKind.PlayMe)
        {
            if (IsAsking && sender == _whom && message.KeptMatch == _number)
            {
                IsAsking = false;
                _news = message.DoesAsk ? StepNews.Yes : StepNews.No;
            }
            return;
        }
        if (message.What != TableKind.WantsIn)
        {
            return;
        }
        if (!message.DoesAsk)
        {
            _theirs = sender == _asker && message.KeptMatch == _theirs ? 0 : _theirs;
            return;
        }
        if (sender == _asker && message.KeptMatch == _answered)
        {
            SayAnswer(); // My answer got lost.
            return;
        }
        if (_theirs != 0 && sender != _asker)
        {
            return; // One after the other. He says it again.
        }
        if (_theirs != message.KeptMatch)
        {
            _theirsAt = now;
        }
        _asker = sender;
        _theirs = message.KeptMatch;
        _theirKind = (HallKind)message.Round;
        if (_theirKind != mine)
        {
            Answer(false); // I don't play that any more.
        }
    }

    /// <summary>Every frame.</summary>
    public void Tick(double now)
    {
        if (IsAsking && now - _askedAt > _asksFor)
        {
            TakeBack(now);
            _news = StepNews.NoAnswer;
        }
        else if (IsAsking && now >= _nextAsk)
        {
            Say(TableKind.WantsIn, _whom, _number, true, now);
        }
        if (_theirs != 0 && now - _theirsAt > _shownFor)
        {
            Answer(false); // Without a word he would hear it as a new question when he says it once more.
        }
    }

    public bool TryMessage(out TableMessage message)
    {
        bool isAny = _messages.Count > 0;
        message = isAny ? _messages.Dequeue() : default;
        return isAny;
    }

    public StepNews TakeNews()
    {
        StepNews news = _news;
        _news = StepNews.None;
        return news;
    }

    /// <summary>The session is over.</summary>
    public void Clear()
    {
        _messages.Clear();
        _news = StepNews.None;
        IsAsking = false;
        _theirs = _answered = 0;
    }
}
