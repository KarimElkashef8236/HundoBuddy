using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Makes a creature you kill die, or cook, for everyone, also when another player's game is the one moving it.
///
/// In Nitrox every creature is moved by one player's game: its owner. Damage only counts in the game of the player
/// who dealt it, and Nitrox 1.8.1 lets only the owner run the part of a death that makes the corpse or the cooked
/// fish and tells the server. So when you kill a creature your friend's game is moving, it is dead on your screen
/// only: they see it swim on, a heat blade gives nothing, and it is back the next time you come by.
///
/// The fix is to become the owner first, by asking the server with Nitrox's own request, and then let Nitrox run
/// its normal owner's death. So the corpse, the cooked fish and the later respawn are made and sent by the same
/// code as always. The other players need nothing new: any Nitrox game knows how to lose a creature and how to be
/// told that it died. The server decides who owns it, so two players can't both do this for one creature.
///
/// Only for hits by your own knife, heat blade or Prawn Suit arms. These happen in no other game. Creatures killed
/// by bites, poison, torpedoes or being rammed stay the way Nitrox does them.
///
/// This also passes the death on to a creature's behaviour when another player killed it. Nitrox only makes the
/// body, so the dead creature kept its swimming animation and sounds, and swam on to where it was going.
/// </summary>
internal static class CreatureKills
{
    private const int MaxFailures = 5;

    private static bool _myHit;
    private static int _failures;
    private static MethodInfo _onKill;

    private static bool On => _failures <= MaxFailures && Plugin.ShareCreatureKills.Value;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Knife", "OnToolUseAnim", typeof(CreatureKills), prefix: nameof(MyHit_Prefix), finalizer: nameof(MyHit_Finalizer));
        Hooks.Add(Hooks.Game, "ExosuitClawArm", "OnHit", typeof(CreatureKills), prefix: nameof(MyHit_Prefix), finalizer: nameof(MyHit_Finalizer));
        Hooks.Add(Hooks.Game, "ExosuitDrillArm", "OnHit", typeof(CreatureKills), prefix: nameof(MyHit_Prefix), finalizer: nameof(MyHit_Finalizer));
        Hooks.Add(Hooks.Game, "LiveMixin", "Kill", typeof(CreatureKills), prefix: nameof(Kill_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.SimulationOwnership", "ReceivedSimulationLockResponse", typeof(CreatureKills),
            prefix: nameof(LockAnswer_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.Communication.Packets.Processors.RemoveCreatureCorpseProcessor", "Process", typeof(CreatureKills),
            postfix: nameof(DiedElsewhere_Postfix));
    }

    // Around the moment a knife (the heat blade is one too) or a Prawn Suit arm hits. The Prawn Suit methods also run
    // for other players' suits, but do nothing unless the local player is piloting.
    public static void MyHit_Prefix() => _myHit = true;

    public static void MyHit_Finalizer() => _myHit = false;

    // Prefix on LiveMixin.Kill, which runs for anything that dies. Before the death and not after it, because the
    // owner gives the creature up while dying, and then it would look like somebody else's.
    public static void Kill_Prefix(LiveMixin __instance)
    {
        if (!_myHit || !On)
        {
            return;
        }
        try
        {
            var death = __instance.GetComponent<CreatureDeath>();
            if (death && death.liveMixin == __instance && NitroxBridge.InSession(out _) && death.gameObject.activeInHierarchy
                && LeavesBody(death) && !InContainment(death) && !death.GetComponent<CreatureClaim>()
                && NitroxBridge.CreatureId(death) is object id && !NitroxBridge.IsCreatureOurs(id))
            {
                CreatureClaim.Begin(death, id);
            }
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    // When a death makes the creature disappear, Nitrox tells everyone by itself, whoever's hit it was.
    private static bool LeavesBody(CreatureDeath death)
    {
        LiveMixin creature = death.liveMixin;
        return !creature.destroyOnDeath && (creature.broadcastKillOnDeath || creature.passDamageDataOnDeath)
               && !death.GetComponent<SpawnOnKill>() && !NitroxBridge.AnnouncesDeath(creature);
    }

    // A caught fish already left something behind to respawn from. Only the game of the player who caught it knows.
    private static bool InContainment(CreatureDeath death)
    {
        var fish = death.GetComponent<WaterParkCreature>();
        return fish && fish.IsInsideWaterPark();
    }

    // Prefix on SimulationOwnership.ReceivedSimulationLockResponse(NitroxId id, bool lockAquired, SimulationLockType).
    public static void LockAnswer_Prefix(object __0, bool __1)
    {
        if (CreatureClaim.Active == 0)
        {
            return;
        }
        try
        {
            GameObject body = NitroxBridge.CreatureBody(__0);
            CreatureClaim claim = body ? body.GetComponent<CreatureClaim>() : null;
            if (claim)
            {
                claim.Answered(__1, NitroxBridge.IsCreatureOurs(__0));
            }
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    /// <summary>The creature is ours now, so Nitrox lets this through and tells the server and the other players.</summary>
    public static void FinishDeath(CreatureDeath death)
    {
        if (!death || !death.liveMixin || death.liveMixin.IsAlive() || !NitroxBridge.InSession(out _))
        {
            return;
        }
        _onKill ??= AccessTools.Method(typeof(CreatureDeath), "OnKill") ?? throw new MissingMethodException("CreatureDeath.OnKill");
        _onKill.Invoke(death, null);
        Plugin.Verbose("Took over a creature killed here, so it is dead for everyone.");
    }

    // Postfix on RemoveCreatureCorpseProcessor.Process(RemoveCreatureCorpse): a creature died in another player's game.
    public static void DiedElsewhere_Postfix(object __0)
    {
        if (!On)
        {
            return;
        }
        try
        {
            GameObject body = NitroxBridge.CorpseBody(__0);
            if (!body)
            {
                return;
            }
            if (body.GetComponent<CreatureClaim>() is CreatureClaim claim && claim)
            {
                claim.enabled = false; // They were first, and have told the server already.
            }
            var creature = body.GetComponent<Creature>();
            if (creature && creature.enabled && body.activeInHierarchy && !body.GetComponent<SpawnOnKill>())
            {
                // The game sends this to every child too, but a vehicle in the creature's grip can be one, and would
                // be destroyed. Of the children only the swimming animation matters.
                body.SendMessage("OnKill", SendMessageOptions.DontRequireReceiver);
                var swimming = body.GetComponentInChildren<AnimateByVelocity>();
                if (swimming && swimming.gameObject != body && swimming.GetComponentInParent<Creature>() == creature)
                {
                    swimming.OnKill();
                }
            }
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    public static void Fail(Exception e)
    {
        _failures++;
        Plugin.LogOnce("creature-kills", $"Making a creature's death count for everyone failed; Nitrox handles it alone after repeated failures. {e}");
    }
}
