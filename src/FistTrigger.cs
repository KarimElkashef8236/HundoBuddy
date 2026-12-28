namespace HundoBuddy;

/// <summary>
/// Whether a press of a trigger is meant for the tool in that hand or for what you point at, or is part of a closing fist.
///
/// The fingers of a fist don't close all at once. So a press belongs to it while the hand holds something, shortly after
/// it took hold, and when the grip follows within a moment. The tool hears nothing of such a press until the trigger was
/// let go, also when the hand has let go long before.
///
/// While an open hand is in reach of something, nobody can tell yet, so the press waits. When no grip follows, the tool
/// gets it a little later. A short tap is over by then, so it goes down in one frame and up in the next.
/// </summary>
internal sealed class FistTrigger
{
    private enum Press
    {
        Tools,
        Fists,
        /// <summary>It waits for the grip.</summary>
        Open,
    }

    private Press _press;
    private bool _down, _fist, _mayClose; // At the last step.
    private bool _toolKnows;              // The tool saw it go down, so it has to see it go up as well.
    private float _since;

    /// <summary>For the tool, a press that waited goes down now, until the next step.</summary>
    public bool GoesDown { get; private set; }

    /// <summary>And it is over already.</summary>
    public bool GoesUp { get; private set; }

    /// <summary>Once per frame.</summary>
    /// <param name="fist">The hand holds something aboard, or took hold a moment ago.</param>
    /// <param name="mayClose">It is open, has a tool in it, and is where it might take hold of something.</param>
    public void Step(bool down, bool fist, bool mayClose, float now)
    {
        GoesUp = GoesDown && !down;
        GoesDown = false;
        if (down && !_down)
        {
            // Judged by the last step, because some tools have asked in this frame already.
            _press = _fist ? Press.Fists : _mayClose ? Press.Open : Press.Tools;
            _toolKnows = _press == Press.Tools;
            _since = now;
        }
        if (_press == Press.Open && !fist && (!down || now - _since >= ShipHands.GripFollows))
        {
            _press = Press.Tools;
            GoesDown = _toolKnows = true;
        }
        else if (fist && (down || _press == Press.Open))
        {
            _press = Press.Fists;
        }
        else if (!down && !_down) // Only a step after it went up, because "up" is hidden too.
        {
            _press = Press.Tools;
        }
        _down = down;
        _fist = fist;
        _mayClose = mayClose;
    }

    /// <summary>Whether the tool may not know about the trigger. It can be asked at any time between two steps.</summary>
    /// <param name="down">How the trigger is right now, which may be newer than the last step.</param>
    public bool Hides(bool down) =>
        down && !_down ? _fist || _mayClose : _press != Press.Tools && (down || !_toolKnows);

    /// <summary>For whoever asks once per frame and wants each press once: it goes down, or is down, as far as the tool may know.</summary>
    /// <param name="down">It goes down in this frame, or it is down.</param>
    public bool Says(bool down) => GoesDown || (down && !Hides(true));

    /// <summary>And it goes up. Never in the same frame in which a short tap goes down.</summary>
    /// <param name="up">It goes up in this frame.</param>
    public bool SaysUp(bool up) => GoesUp || (up && !GoesDown && !Hides(false));
}
