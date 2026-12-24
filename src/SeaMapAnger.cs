using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A creature that has given up on the ship stops being red on the sonar map, also in the game that doesn't move it.
///
/// With Nitrox one player's game moves a creature. While it is after something, that game tells the others twice a second
/// what it is after and how angry it is. When it gives up, nobody is told, and in the other games its anger never fades,
/// because that happens in code Nitrox skips there. So the blip stayed red. Now a creature that another game moves, and
/// that game has said nothing about for three seconds, isn't angry any more. In this game the number only decides how
/// things look, because Nitrox lets only the other game act on it.
/// </summary>
internal static class SeaMapAnger
{
    private const float CheckEvery = 0.5f;
    private const int MostKept = 64;

    private static readonly HookGuard Guard = new("the news about what creatures are after");
    private static readonly Dictionary<AttackCyclops, float> LastNews = new();
    private static float _nextCheck;

    public static void Register() =>
        Hooks.Add(Hooks.Game, "AttackCyclops", "SetCurrentTarget", typeof(SeaMapAnger),
            postfix: nameof(SetCurrentTarget_Postfix));

    // Postfix on AttackCyclops.SetCurrentTarget. Nitrox calls it for every message about a creature that another game moves.
    public static void SetCurrentTarget_Postfix(AttackCyclops __instance)
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            if (LastNews.Count >= MostKept && !LastNews.ContainsKey(__instance))
            {
                LastNews.Clear(); // Whoever is still being told about is back within half a second.
            }
            LastNews[__instance] = Time.unscaledTime;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now < _nextCheck || !Guard.On)
        {
            return;
        }
        _nextCheck = now + CheckEvery;
        foreach (SeaMap.Blip blip in SeaMap.Blips)
        {
            if (!blip.Shown || !blip.IsCreature)
            {
                continue;
            }
            CreatureTrait anger = blip.Attack.aggressiveToNoise;
            LastNews.TryGetValue(blip.Attack, out float last);
            // Whose creature it is, is asked last, because that takes the longest.
            if (SeaMapRules.IsStale(anger.Value, now, last) && NitroxBridge.InSession(out _) && IsAnothers(blip.Thing))
            {
                anger.Value = 0f;
                Plugin.Verbose("A creature that another player's game moves gave up on the Cyclops, so its blip isn't red any more.");
            }
        }
    }

    /// <summary>Whether another player's game moves it. Not so when Nitrox doesn't share it at all.</summary>
    private static bool IsAnothers(GameObject creature) =>
        NitroxBridge.Systems.TryGetGuid(creature, out _) && !NitroxBridge.Systems.IsOurs(creature);

    public static void Reset() => LastNews.Clear();
}
