using System;

namespace HundoBuddy.Tennis;

/// <summary>The open asks of both sides, in the order in which they came here. The other PC may have another order.</summary>
internal sealed partial class TennisChain
{
    private const int MostAsks = 40;

    private struct OpenAsk
    {
        public Side By;
        public AskMessage Ask;

        /// <summary>How many messages the asker had seen.</summary>
        public int Seen;
        public bool IsAgreed;

        /// <summary>Of my own yes to it, 0: none.</summary>
        public byte AgreeNumber;
    }

    private readonly OpenAsk[] _asks = new OpenAsk[MostAsks];
    private readonly ChainAskNumbers _numbersA = new(), _numbersB = new();
    private int _askCount;

    /// <summary>The last message with a hit, and the last one after which the board shows something new.</summary>
    private int _hitAt, _newsAt;

    private ChainAskNumbers Numbers(Side by) => by == Side.A ? _numbersA : _numbersB;

    private static bool IsPatient(byte why) => why is MenuPause or TimeOut;

    private static RuleKind RuleOf(AskKind what) => what switch
    {
        AskKind.Pause => RuleKind.Pause,
        AskKind.Clear => RuleKind.Clear,
        AskKind.Ready => RuleKind.Ready,
        AskKind.Fix => RuleKind.Fix,
        AskKind.Stop => RuleKind.Stop,
        AskKind.TakeBall => RuleKind.TakeBall,
        _ => RuleKind.None,
    };

    /// <summary>Something is asked for that would end the rally at once.</summary>
    private bool IsRallyInDanger()
    {
        for (int i = 0; i < _askCount; i++)
        {
            AskMessage ask = _asks[i].Ask;
            if (ask.What == AskKind.Stop || (ask.What == AskKind.Pause && !IsPatient(ask.Why) && !IsOverAgain(i)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A pause that was asked for and is over again before anybody ruled it. The rule for its end closes both.</summary>
    private bool IsOverAgain(int pause)
    {
        AskMessage ask = _asks[pause].Ask;
        for (int i = 0; i < _askCount; i++)
        {
            AskMessage clear = _asks[i].Ask;
            if (_asks[i].By == _asks[pause].By && clear.What == AskKind.Clear && clear.Why == ask.Why && ChainAskNumbers.IsOlder(ask.Number, clear.Number))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The referee knows what needs consent. One that can't be done either way needs none: its rule just closes it.</summary>
    private bool NeedsYes(int index)
    {
        ref OpenAsk open = ref _asks[index];
        return !open.IsAgreed && !CanFix(open, false) && CanFix(open, true);
    }

    private bool CanFix(in OpenAsk open, bool isAgreed)
    {
        _try.CopyFrom(Truth);
        return _try.Step(new RefereeEvent { Kind = Fact.Fix, Who = open.By, Fix = open.Ask.Fix, IsAgreed = isAgreed }).Verdict == Verdict.Fixed;
    }

    private int QuestionOfFriend()
    {
        int index = LastOf(Friend, AskKind.Fix);
        return index >= 0 && NeedsYes(index) ? index : -1;
    }

    private int LastOf(Side by, AskKind what)
    {
        int i = _askCount - 1;
        while (i >= 0 && (_asks[i].By != by || _asks[i].Ask.What != what))
        {
            i--;
        }
        return i;
    }

    /// <summary>The same wish of mine that is still open. A pause that was over in between is a new one.</summary>
    private int SameWish(AskKind what, byte why, FixTo fix)
    {
        bool isPause = what is AskKind.Pause or AskKind.Clear;
        for (int i = _askCount - 1; i >= 0; i--)
        {
            AskMessage ask = _asks[i].Ask;
            bool isRelated = ask.What == what || (isPause && ask.What is AskKind.Pause or AskKind.Clear);
            if (_asks[i].By == _me && isRelated && ask.Why == why)
            {
                return ask.What == what && ask.Fix == fix ? i : -1;
            }
        }
        return -1;
    }

    private void Remember(Side by, in AskMessage ask, int seen)
    {
        int other = ask.What == AskKind.Fix ? LastOf(by, AskKind.Fix) : -1;
        if (other >= 0 && ChainAskNumbers.IsOlder(ask.Number, _asks[other].Ask.Number))
        {
            Numbers(by).SetDone(ask.Number);
            return;
        }
        Close(other); // Whoever presses another wrong call means that one.
        if (_askCount == MostAsks)
        {
            Report("Too many open asks.");
            return;
        }
        _asks[_askCount++] = new OpenAsk { By = by, Ask = ask, Seen = seen };
    }

    /// <summary>Takes it off the list. Below 0 there is nothing to do.</summary>
    private void Close(int index)
    {
        if (index >= 0)
        {
            Numbers(_asks[index].By).SetDone(_asks[index].Ask.Number);
            _askCount--;
            Array.Copy(_asks, index + 1, _asks, index, _askCount - index);
        }
    }

    private int Find(Side by, byte number)
    {
        int i = _askCount - 1;
        while (i >= 0 && (_asks[i].By != by || _asks[i].Ask.Number != number))
        {
            i--;
        }
        return i;
    }
}
