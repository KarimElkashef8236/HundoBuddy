using HundoBuddy.Tennis;

namespace HundoBuddy;

// The game has things of these names, too.
using Phase = HundoBuddy.Tennis.Phase;
using PlayMode = HundoBuddy.Tennis.PlayMode;

// The one line on the board that isn't the referee's.
internal static partial class TableTennis
{
    // ---------- The board ----------

    /// <summary>A line of ours on the board, for a few seconds.</summary>
    private static void Say(string line)
    {
        _said = line;
        _saidUntil = TennisHub.Now + SaidFor;
    }

    private static IReferee _noReferee; // For the board at the ball machine, which counts by itself.

    /// <summary>Only when something on it has changed: the board lays out its letters anew each time.</summary>
    private static void Board(double now)
    {
        IReferee referee = Game.Match?.Truth ?? (_noReferee ??= new Referee(new MatchRules { Mode = PlayMode.Machine, BestOf = 1, First = Side.A }));
        int count = Game.Match?.Count ?? Game.Machine?.Fed ?? 0;
        string line = LineFor(now);
        if (count == _shownCount && referee.Phase == _shownPhase && referee.Strokes == _shownStrokes && line == _shownLine
            && _nameA == _shownA && _nameB == _shownB)
        {
            return;
        }
        _shownCount = count;
        _shownPhase = referee.Phase;
        _shownStrokes = referee.Strokes;
        _shownLine = line;
        _shownA = _nameA;
        _shownB = _nameB;
        TennisBoard.Show(referee, _nameA, _nameB, line);
    }

    private static int _lineFed = -1, _lineLanded, _lineBest = -1;
    private static bool _isLineOver;
    private static double _lineCall;
    private static string _machineLine, _strokeLine, _bestLine;

    /// <summary>The one line that isn't the referee's. The most urgent one wins.</summary>
    private static string LineFor(double now)
    {
        Picture picture = Game.Picture;
        if (picture.IsCut)
        {
            return "Connection lost";
        }
        if (picture.IsWaiting)
        {
            return "Waiting for your friend";
        }
        if (picture.IsLateBall)
        {
            return "Late ball";
        }
        if (now < _saidUntil)
        {
            return _said;
        }
        if (now < _beganAt + 3 * SaidFor && !TennisPages.IsRally(Game.Phase))
        {
            return now < _beganAt + 2 * SaidFor ? _helpsLine : BatLine(picture);
        }
        if (Game.WrongCall.IsTheirs)
        {
            return "Wrong call? Answer on the panel";
        }
        if (Game.WrongCall.IsMine)
        {
            return _hasToAgree;
        }
        TennisHint hint = HintFor(now);
        if (hint != TennisHint.None)
        {
            return hint switch
            {
                TennisHint.FriendIsBusy => _isntReady,
                TennisHint.ThrowBall => "Trigger: throw the ball up",
                _ => "Trigger of your free hand: get the ball",
            };
        }
        if (_overLines.Length > 0 && _overSince >= 0)
        {
            return _overLines[(int)((now - _overSince) / FactFor) % _overLines.Length];
        }
        if (Game.Machine != null)
        {
            return MachineLine();
        }
        if (Game.Kind is GameKind.WarmUp or GameKind.KnockUp)
        {
            return WarmUpLine();
        }
        return now - _callAt < StrokeFor ? StrokeLine() : null;
    }

    /// <summary>
    /// What is on the friend's bat. The rules of the real game let you look at it before a match, because two rubbers can play
    /// very differently.
    /// </summary>
    private static string BatLine(in Picture picture) =>
        !picture.HasFriendBat ? null : _batLine ??= $"{FriendsName}'s bat: {TennisWords.Bat(picture.FriendBatKind)}";

    /// <summary>Why no ball comes, or what to do with the one that is there.</summary>
    private static TennisHint HintFor(double now)
    {
        IReferee truth = Game.Match?.Truth;
        return Hints.See(now, truth == null ? default : new HintWatch.Facts
        {
            Game = Game.Kind, Phase = truth.Phase, IsMyBall = truth.Word == Game.Me, IsReady = Game.IsReady, IsFriendReady = Game.IsFriendReady,
            IsBallHeld = Game.Picture.IsBallHeld, HasFreeHand = TennisHands.HasFreeHand, HasThrown = Game.HasThrown,
        });
    }

    private static string MachineLine()
    {
        Machine machine = Game.Machine;
        if (machine.Fed != _lineFed || machine.Landed != _lineLanded || machine.IsOver != _isLineOver)
        {
            _lineFed = machine.Fed;
            _lineLanded = machine.Landed;
            _isLineOver = machine.IsOver;
            if (machine.IsOver)
            {
                KeepSeries(Game.Program, machine.Landed);
            }
            int best = Book.Best(Series(Game.Program));
            _machineLine = $"{Game.Program}: {machine.Landed} of {machine.Fed}" + (best > 0 ? $", your best {best}" : "");
        }
        return _machineLine;
    }

    private static string WarmUpLine()
    {
        if (_bestRow != _lineBest)
        {
            _lineBest = _bestRow;
            _bestLine = _bestRow > 1 ? $"Longest so far: {_bestRow}" : null;
        }
        return _bestLine;
    }

    /// <summary>How fast the last stroke was, when it won the point.</summary>
    private static string StrokeLine()
    {
        Call call = Game.Match.Truth.LastCall;
        const byte doubleBounce = 1, notReturned = 2;
        if (call.Verdict != Verdict.Point || call.Why is not (doubleBounce or notReturned))
        {
            return null;
        }
        if (_lineCall != _callAt)
        {
            _lineCall = _callAt;
            _strokeLine = $"{Game.StrokeSpeed * 3.6:0} km/h, {Game.StrokeTurns:0} turns a second";
        }
        return _strokeLine;
    }
}
