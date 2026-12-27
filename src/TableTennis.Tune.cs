using HundoBuddy.Tennis;

namespace HundoBuddy;

// The pages on which you turn the bat in your hand, and move what comes too early or too late.
internal static partial class TableTennis
{
    // ---------- "Bat sits wrong" ----------

    private static bool _isTuning;
    private static string _gripBefore;

    /// <summary>The ball machine feeds you while you try, and the match waits.</summary>
    private static void Tune(bool isOn)
    {
        if (isOn == _isTuning)
        {
            return;
        }
        if (isOn)
        {
            _isTuning = true;
            _gripBefore = TennisHands.Grip;
            TennisHands.Tune(true);
            Game.TryOut(true, Chance.Next());
        }
        else
        {
            KeepTuning();
        }
    }

    /// <summary>
    /// The page is gone, but you haven't left: "Save", or something took it away, such as the friend's question, a lost
    /// connection or a new match. What you had set by then is kept, or a minute of work would be gone without a word.
    /// </summary>
    private static void KeepTuning()
    {
        if (_isTuning)
        {
            KeepGrip();
            StopTuning();
        }
    }

    private static void KeepGrip()
    {
        // A hand that is still closed has moved the bat on its way to the button, and nobody wants that part. Going back
        // to the start ends that change, and Undo brings the grip back that was there before it.
        TennisHands.TuneReset();
        TennisHands.TuneUndo();
        _gripBefore = TennisHands.Grip;
        KeepFit();
    }

    /// <summary>Whatever wasn't kept is as it was.</summary>
    private static void StopTuning()
    {
        if (!_isTuning)
        {
            return;
        }
        _isTuning = false;
        TennisHands.Tune(false);
        TennisHands.Grip = _gripBefore;
        Game.TryOut(false, 0);
    }

    private static void Adjust(PanelButton button)
    {
        switch (button)
        {
            case PanelButton.Keep:
                Buttons.Open(PageKind.None); // Leaving the page keeps it.
                KeepTuning();
                break;
            case PanelButton.Undo:
                TennisHands.TuneUndo();
                break;
            case PanelButton.Reset:
                TennisHands.TuneReset();
                break;
            case PanelButton.PenGrip:
            case PanelButton.FistGrip:
                TennisHands.IsPen = button == PanelButton.PenGrip;
                break;
            case PanelButton.BuzzEarlier:
                TennisNumbers.BuzzDelay = Step(TennisNumbers.BuzzDelay, -TimeStep, 0, 0.080);
                break;
            case PanelButton.BuzzLater:
                TennisNumbers.BuzzDelay = Step(TennisNumbers.BuzzDelay, TimeStep, 0, 0.080);
                break;
            case PanelButton.SoundEarlier:
                TennisNumbers.SoundDelay = Step(TennisNumbers.SoundDelay, -TimeStep, -0.040, 0.060);
                break;
            case PanelButton.SoundLater:
                TennisNumbers.SoundDelay = Step(TennisNumbers.SoundDelay, TimeStep, -0.040, 0.060);
                break;
            case PanelButton.BatLess:
                TennisNumbers.BatAhead = Step(TennisNumbers.BatAhead, -TimeStep, 0, 0.040);
                break;
            case PanelButton.BatMore:
                TennisNumbers.BatAhead = Step(TennisNumbers.BatAhead, TimeStep, 0, 0.040);
                break;
        }
    }

    internal static double Step(double value, double step, double least, double most)
    {
        double next = System.Math.Round((value + step) * 1000) / 1000;
        return next < least ? least : next > most ? most : next;
    }
}
