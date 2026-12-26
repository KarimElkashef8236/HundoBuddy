namespace HundoBuddy.Tennis;

/// <summary>What the panel and the board have to know of a match besides its score and its picture.</summary>
internal interface IMatchState
{
    /// <summary>My own wrong call is still open: nobody has ruled on it, and nobody has taken it back or said no.</summary>
    bool IsMyFixOpen { get; }

    /// <summary>A wrong call of the friend that needs my yes and doesn't have it yet.</summary>
    bool FriendWants(out FixTo fix);

    /// <summary>The friend's last sign said that a serve may come.</summary>
    bool IsFriendReady { get; }
}

/// <summary>
/// "Wrong call?" as the match itself has it: whether the last rally can still be changed, and which question is open.
///
/// While a question is open nobody may serve. If the panel had an opinion of its own about that, such as a flag or a
/// clock, the two could differ, and then the match would stand still with nothing to press. So this only passes on what
/// both PCs know, in every frame. No game objects.
/// </summary>
internal sealed class WrongCall
{
    private readonly IReferee _trial = new Referee(default);
    private IReferee _truth;
    private int _count;
    private bool _isTakenBack;

    /// <summary>The last rally can be corrected.</summary>
    public bool CanChange { get; private set; }

    /// <summary>I have asked, and it is still open.</summary>
    public bool IsMine { get; private set; }

    /// <summary>The friend has asked, and waits for my answer.</summary>
    public bool IsTheirs { get; private set; }

    /// <summary>What the friend wants it to be.</summary>
    public FixTo Theirs { get; private set; }

    /// <summary>The friend has just said no to me. For one frame.</summary>
    public bool WasRefused { get; private set; }

    public void Clear()
    {
        _truth = null;
        CanChange = IsMine = IsTheirs = WasRefused = _isTakenBack = false;
    }

    /// <summary>Every frame.</summary>
    /// <param name="count">Messages of the match so far. Without a new one nothing about the rally can have changed.</param>
    public void See(IReferee truth, int count, IMatchState state)
    {
        if (!ReferenceEquals(truth, _truth))
        {
            Clear();
        }
        bool isSame = _truth != null && count == _count, wasMine = IsMine;
        if (!isSame)
        {
            _truth = truth;
            _count = count;
            CanChange = CanBeChanged(truth, _trial);
        }
        IsTheirs = state.FriendWants(out FixTo fix);
        Theirs = fix;
        IsMine = state.IsMyFixOpen;
        // A yes or the next serve is a message. A no isn't, it only closes the question.
        WasRefused = wasMine && !IsMine && isSame && !_isTakenBack;
        _isTakenBack &= IsMine;
    }

    /// <summary>I take my own question back, so its end is no answer of the friend.</summary>
    public void TakeBack() => _isTakenBack = IsMine;

    /// <summary>Whether this would change anything. Nobody has to be asked for what was called already.</summary>
    public bool WouldChange(Side me, FixTo fix) => _truth != null && Would(_truth, _trial, me, fix);

    /// <summary>
    /// Asks the referee, on a copy. The last call on the board isn't enough: a pause wipes it out, and "Toss again" stands
    /// there although nobody has served, and the last point can be corrected all the same. Only after a first serve that
    /// went wrong the last rally is the one of the point before, and nobody means that one.
    /// </summary>
    internal static bool CanBeChanged(IReferee truth, IReferee trial) => truth.Rules.Mode == PlayMode.Match && !truth.IsSecondServe
        && (Would(truth, trial, Side.A, FixTo.A) || Would(truth, trial, Side.A, FixTo.B));

    private static bool Would(IReferee truth, IReferee trial, Side who, FixTo fix)
    {
        trial.CopyFrom(truth);
        return trial.Step(new RefereeEvent { Kind = Fact.Fix, Who = who, Fix = fix, IsAgreed = true }).Verdict == Verdict.Fixed;
    }
}
