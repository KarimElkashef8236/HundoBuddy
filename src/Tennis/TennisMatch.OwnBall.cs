namespace HundoBuddy.Tennis;

/// <summary>
/// Playing with my own ball. While nobody plays, it is only on my PC: the friend sees it with my hand, and the match knows
/// nothing of it. In free play a real stroke is a message as always, and a ball that comes to rest on my bat or that my hand
/// catches ends the rally and is mine.
/// </summary>
internal sealed partial class TennisMatch
{
    private const double Upwards = 0.7;           // Of the normal: a bat that is held flat below the ball.
    private const double SlowestServe = 1.5;      // m/s towards the net. What goes slower may be no try to serve.

    /// <summary>A soft touch of a ball in free play lets it lie on the bat. Any other is a stroke.</summary>
    private bool StrikeFree(in Contact contact)
    {
        if (!TryTouch(contact, false, out Launch struck, out bool stays) || !stays || !EndFree(contact.Ball))
        {
            return Hit(contact, HitKind.Free, false);
        }
        LieDown(contact, struck);
        return true;
    }

    /// <summary>
    /// My bat has met the ball of my toss, or the one that I play with. True when that was no serve but only play, and is
    /// dealt with.
    /// </summary>
    private bool StrikeOwn(in Contact contact)
    {
        if (!TryTouch(contact, false, out Launch struck, out bool stays))
        {
            return false;
        }
        if (stays)
        {
            LieDown(contact, struck);
            return true;
        }
        // Upwards from a flat bat, or a ball that was only dropped and that the bat got in the way of. Falling on a face that
        // is a little open, such a ball flies forward fast enough by itself. So there it is the bat that has to swing, or, by
        // the easy rules, the ball has to be a good serve: a soft one counts, and one that wouldn't be good costs nothing.
        double forward = -Sides.Sign(Me) * struck.V.x, swing = -Sides.Sign(Me) * contact.PointSpeed.x;
        bool isOnlyUp = ((contact.Normal.z > Upwards || _serve.IsDropped) && forward < SlowestServe)
            || (_serve.IsDropped && (swing < TennisNumbers.RealSwing || forward < 0.5 * struck.V.z));
        isOnlyUp &= !(_serve.IsDropped && _serve.IsEasy && IsGoodServe(struck));
        if (IsFree || !(_serve.IsPlay || isOnlyUp))
        {
            return false;
        }
        HushAfter(contact.Shown);
        _serve.PlayOn(struck, contact.Shown);
        TellTouch(contact, struck);
        Show(Drawn.InMyHand, _serve.Toss);
        return true;
    }

    /// <summary>
    /// Whether this ball, as it flies without any help, bounces on my side, crosses the net and lands on the other one. If it
    /// touches the net on its way over, it is a serve as well, which is played again.
    /// </summary>
    private static bool IsGoodServe(Launch struck)
    {
        struck.Kind = HitKind.Serve;
        return Flight.CardOf(struck, false, out _) <= 1;
    }

    /// <summary>My own ball is back on the bat a moment after that has struck it. Then it lies there. Any other is let go.</summary>
    private bool LieAtOnce(in Contact contact)
    {
        bool isToss = _serve.State == BallHand.Tossed, isMine = isToss ? _serve.IsPlay : IsFree && IsLastHitMine;
        if (!isMine || !TryTouch(contact, true, out Launch struck, out bool stays) || !stays || !(isToss || EndFree(contact.Ball)))
        {
            return false;
        }
        LieDown(contact, struck);
        return true;
    }

    // Nobody aims with a ball that isn't in play, so there is no help here.
    private bool TryTouch(in Contact contact, bool isAgain, out Launch struck, out bool stays)
    {
        bool isStruck = Stroke.Strike(contact, _bat, Me, HitKind.Toss, _help, out struck, out StrokeFacts facts);
        stays = isStruck && OnBat.Stays(contact, facts.Away, isAgain);
        return isStruck;
    }

    private void LieDown(in Contact contact, in Launch struck)
    {
        HushAfter(contact.Shown);
        Contact calm = contact;
        Stroke.Softly(ref calm, _bat, Me, _help, out Launch soft);
        _serve.Lay(calm, soft);
        TellTouch(contact, struck);
        Show(Drawn.InMyHand, null);
    }

    private void TellTouch(in Contact contact, in Launch struck)
    {
        _deafUntil = contact.Shown + DeafFor;
        _soonAt = double.NaN;
        Tell(new News
        {
            Kind = NewsKind.MyStroke, At = contact.Shown, Place = contact.Ball, Strength = contact.Impact, IsRim = contact.IsRim,
            Turns = TurnsOf(struck), Ring = contact.Ring, Brush = contact.Brush, IsBlack = !contact.IsRed,
        });
    }

    /// <summary>In free play my hand may close round any ball that I could strike.</summary>
    private void GrabFlying()
    {
        LiveBall.At(_shown - LiveZero, out V3 ball, out V3 speed, out _);
        if (!_serve.Grabs(_shown, ball, speed, _input.Hand) || !EndFree(ball))
        {
            return;
        }
        HushAfter(_shown);
        _holdFrom = _now;
        _serve.TakeInHand(_input.Hand);
        Tell(new News { Kind = NewsKind.BallTaken, At = _shown, Place = _serve.Ball });
        Show(Drawn.InMyHand, null);
    }

    /// <summary>The rally is over and the ball is mine. Also for a friend's older version, which only knows it as one that fell on my side.</summary>
    private bool EndFree(V3 where) => SayEnd(new EndMessage { Fact = Fact.Floor, Who = Me, Where = where });
}
