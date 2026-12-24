using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Sits on a creature that died here for the second or so it takes to make the death count for everyone. See
/// CreatureKills. If the creature is picked up, cooked, eaten or unloaded meanwhile, this goes with it and
/// nothing more is sent.
/// </summary>
internal sealed class CreatureClaim : MonoBehaviour
{
    private const float CheckEvery = 0.1f;

    /// <summary>How many there are right now, so the hooks can leave at once when there are none.</summary>
    public static int Active { get; private set; }

    private readonly KillClaim _claim = new();
    private CreatureDeath _death;
    private object _id;
    private float _nextCheck;

    public static void Begin(CreatureDeath death, object id)
    {
        NitroxBridge.AskForCreature(id); // First, so there is nothing to clean up if it fails.
        CreatureClaim claim = death.gameObject.AddComponent<CreatureClaim>();
        claim._death = death;
        claim._id = id;
    }

    /// <summary>The server answered whether this creature is ours.</summary>
    public void Answered(bool granted, bool alreadyOurs)
    {
        // Nitrox never gives bleeders to anyone, so for them "nobody had it" doesn't mean that it is dead already.
        switch (_claim.Answered(granted, alreadyOurs || GetComponent<Bleeder>()))
        {
            case KillClaim.Step.TakeOver:
                NitroxBridge.TakeCreature(_id);
                break;
            case KillClaim.Step.Stop:
                Destroy(this);
                if (!granted)
                {
                    NitroxBridge.LeaveCreature(_id);
                }
                break;
        }
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        if (now < _nextCheck)
        {
            return;
        }
        _nextCheck = now + CheckEvery;
        try
        {
            bool ours = NitroxBridge.IsCreatureOurs(_id);
            KillClaim.Step step = _claim.Check(ours);
            if (step == KillClaim.Step.Wait)
            {
                if (ours)
                {
                    NitroxBridge.ReportCreatureStopped(_id, gameObject);
                }
                return;
            }
            Destroy(this);
            if (step == KillClaim.Step.Finish)
            {
                CreatureKills.FinishDeath(_death);
            }
        }
        catch (Exception e)
        {
            Destroy(this);
            CreatureKills.Fail(e);
        }
    }

    private void OnEnable() => Active++;

    // Picked up fish are switched off, not destroyed. They must not carry on with this when dropped later.
    private void OnDisable()
    {
        Active--;
        Destroy(this);
    }
}
