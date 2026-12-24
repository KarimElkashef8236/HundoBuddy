namespace HundoBuddy;

/// <summary>
/// The order of steps for taking over a creature that died here while another player's game was moving it. Pure
/// logic, no Unity or Nitrox, so it can be tested on its own. See CreatureKills for why each step is needed.
///
///   1. Ask the server for the creature politely. "No" means somebody has it, so the server still knows it.
///      "Yes" means nobody had it: most likely it is already dead for everyone else, so leave it alone.
///   2. After a "no", take it over. A second "no" means the other player is holding on to it. Leave it alone.
///   3. Once it is ours, wait a moment. If the other player killed it too, just before hearing that it is ours
///      now, that message is on its way here and takes the creature away again.
///   4. Still ours: finish the death.
/// </summary>
internal sealed class KillClaim
{
    public enum Step
    {
        Wait,
        TakeOver,
        Finish,
        Stop,
    }

    private enum Stage
    {
        Asked,
        TakingOver,
        Settling,
        Over,
    }

    /// <summary>
    /// How many checks in a row it has to stay ours. They are at least 0.1 seconds apart. Counting checks instead
    /// of time means a frozen game doesn't skip the wait.
    /// </summary>
    public const int SettleChecks = 6;

    private Stage _stage = Stage.Asked;
    private int _checks;

    /// <summary>The server answered a request for this creature.</summary>
    /// <param name="alreadyOurs">The server had given it to us by itself, before this answer.</param>
    public Step Answered(bool granted, bool alreadyOurs)
    {
        switch (_stage)
        {
            case Stage.Asked when !granted:
                _stage = Stage.TakingOver;
                return Step.TakeOver;
            case Stage.Asked when alreadyOurs:
            case Stage.TakingOver when granted:
                _stage = Stage.Settling;
                return Step.Wait;
            case Stage.Asked:
            case Stage.TakingOver:
                _stage = Stage.Over;
                return Step.Stop;
            default:
                return Step.Wait; // An answer to someone else's question, such as the propulsion cannon's.
        }
    }

    /// <summary>Called about every 0.1 seconds.</summary>
    public Step Check(bool ours)
    {
        if (_stage != Stage.Settling)
        {
            return Step.Wait;
        }
        if (ours && ++_checks < SettleChecks)
        {
            return Step.Wait;
        }
        _stage = Stage.Over;
        return ours ? Step.Finish : Step.Stop;
    }
}
