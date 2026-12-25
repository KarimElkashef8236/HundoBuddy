using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What to believe when a friend's game says how much is left of a big rock. Pure code, for testing.</summary>
internal static class DrillRules
{
    public enum News
    {
        None,     // The rock is made whole, or the two lists don't fit.
        Hit,
        Finished, // Each of you broke what the other had left, so neither game has noticed that the rock is gone.
    }

    private const float Whole = 200f; // Each piece, as in the game.

    /// <summary>
    /// Keeps what either of you has drilled away. Each hit sends what is left of every piece of the rock, and that list
    /// doesn't have the hits you made in the meantime. A piece only ever gets smaller, so the smaller number is right.
    /// The one exception is a rock that the game itself makes whole again, and then all pieces are whole.
    /// </summary>
    /// <param name="theirs">Changed on the spot, because Nitrox reads it next.</param>
    public static News Merge(float[] mine, float[] theirs)
    {
        bool whole = true;
        foreach (float left in theirs)
        {
            whole &= left >= Whole;
        }
        if (whole || mine.Length != theirs.Length)
        {
            return News.None;
        }
        float mineLeft = 0f, theirsLeft = 0f, bothLeft = 0f;
        for (int i = 0; i < theirs.Length; i++)
        {
            mineLeft += mine[i];
            theirsLeft += theirs[i];
            theirs[i] = Mathf.Min(theirs[i], mine[i]);
            bothLeft += theirs[i];
        }
        return bothLeft <= 0f && mineLeft > 0f && theirsLeft > 0f ? News.Finished : News.Hit;
    }
}

/// <summary>
/// Drilling big ore rocks with two Prawn Suits.
///
/// Four things go wrong with Nitrox:
///   - A rock that is loaded with pieces missing comes back whole. Nitrox compares its list with one the rock doesn't
///     have yet, a frame before the rock sets itself up, and the error loses the saved state. Now the rock simply
///     gets the list, and hides the missing pieces itself.
///   - Two of you drilling one rock overwrite each other, and pieces that were gone come back. See DrillRules.
///   - The rock can go on shaking for hours. The time of the last hit comes from the friend's clock, which counts from
///     when he started his game, so it can lie in your future. Now it is the time the news arrived.
///   - The friend's drill turns, but there are no sparks and no grinding, because the game only does that for the one
///     who drills. The news about the rock says when he hits it, so his drill can show it.
/// None of this needs HundoBuddy in the other player's game.
/// </summary>
internal static class DrillTogether
{
    private const float WorksFor = 0.7f; // Seconds after a hit. The next one comes sooner while he keeps drilling.
    private const float Reach = 4f;      // Metres from the tip of the drill to the rock. It trails behind a little here.
    private const int MaxFailures = 5;

    private sealed class Work
    {
        public ExosuitDrillArm Arm;
        public float Until;
    }

    private static readonly List<Work> Working = new();
    private static readonly List<ushort> Friends = new();
    private static AccessTools.FieldRef<Drillable, float> _lastHit;
    private static AccessTools.FieldRef<Drillable, MeshRenderer[]> _pieces;
    private static AccessTools.FieldRef<Exosuit, IExosuitArm> _leftArm, _rightArm;
    private static int _failures;

    public static void Register()
    {
        try
        {
            _lastHit = AccessTools.FieldRefAccess<Drillable, float>("timeLastDrilled");
            _pieces = AccessTools.FieldRefAccess<Drillable, MeshRenderer[]>("renderers");
            _leftArm = AccessTools.FieldRefAccess<Exosuit, IExosuitArm>("leftArm");
            _rightArm = AccessTools.FieldRefAccess<Exosuit, IExosuitArm>("rightArm");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Drilling together isn't repaired in this version of the game: {e.Message}");
            return;
        }
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Spawning.Metadata.Processor.DrillableMetadataProcessor", "ProcessMetadata",
            typeof(DrillTogether), prefix: nameof(Process_Prefix), postfix: nameof(Process_Postfix));
    }

    // Around Nitrox's DrillableMetadataProcessor.ProcessMetadata(GameObject gameObject, DrillableMetadata metadata).
    public static bool Process_Prefix(GameObject __0, object __1, out DrillRules.News __state)
    {
        __state = DrillRules.News.None;
        if (_failures > MaxFailures)
        {
            return true;
        }
        try
        {
            float[] theirs = NitroxBridge.Vehicles.PiecesOf(__1);
            if (theirs == null || !__0 || !__0.TryGetComponent(out Drillable rock))
            {
                return true;
            }
            if (_pieces(rock) == null)
            {
                // Not set up yet. It takes the list over when it is, a frame from now.
                rock.health = (float[])theirs.Clone();
                return false;
            }
            if (rock.health != null)
            {
                __state = DrillRules.Merge(rock.health, theirs);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
        return true;
    }

    public static void Process_Postfix(GameObject __0, DrillRules.News __state)
    {
        if (_failures > MaxFailures || !__0 || !__0.TryGetComponent(out Drillable rock))
        {
            return;
        }
        try
        {
            bool hit = __state != DrillRules.News.None;
            _lastHit(rock) = hit ? Time.time : Mathf.Min(_lastHit(rock), Time.time);
            if (hit && __0.activeInHierarchy)
            {
                BehaviourUpdateUtils.Register(rock); // This is what makes it shake, for half a second.
                ShowDrills(rock);
            }
            if (__state == DrillRules.News.Finished && rock.deleteWhenDrilled)
            {
                Finish(rock);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>What the game does after the last hit. Without it, a rock with nothing left would stay forever.</summary>
    private static void Finish(Drillable rock)
    {
        if (rock.TryGetComponent(out ResourceTracker tracker))
        {
            tracker.OnBreakResource();
        }
        rock.Invoke("DestroySelf", rock.lootPinataOnSpawn ? 6f : 0f);
    }

    // ---------- The friend's drill ----------

    private static void ShowDrills(Drillable rock)
    {
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            if (NitroxBridge.Vehicles.Of(NitroxBridge.FindRemote(id)) is Exosuit suit && suit)
            {
                Show(_leftArm(suit) as ExosuitDrillArm, rock);
                Show(_rightArm(suit) as ExosuitDrillArm, rock);
            }
        }
    }

    private static void Show(ExosuitDrillArm arm, Drillable rock)
    {
        if (!arm || !arm.animator || !arm.animator.GetBool("use_tool") || !arm.loopHit || !arm.fxControl || !IsAt(rock, arm.fxSpawnPoint))
        {
            return;
        }
        Work work = Working.Find(w => w.Arm == arm);
        if (work == null)
        {
            Working.Add(work = new Work { Arm = arm });
        }
        work.Until = Time.time + WorksFor;
        if (!arm.loopHit.playing) // Also after Nitrox stopped it, because he let go and pressed again.
        {
            arm.loopHit.Play();
            arm.fxControl.Play(0);
        }
    }

    private static bool IsAt(Drillable rock, Transform tip)
    {
        if (tip)
        {
            foreach (MeshRenderer piece in _pieces(rock))
            {
                if (piece && piece.bounds.SqrDistance(tip.position) < Reach * Reach)
                {
                    return true;
                }
            }
        }
        return false;
    }

    public static void Tick()
    {
        for (int i = Working.Count - 1; i >= 0; i--)
        {
            if (!Working[i].Arm || Time.time > Working[i].Until)
            {
                Rest(Working[i].Arm);
                Working.RemoveAt(i);
            }
        }
    }

    public static void Reset()
    {
        foreach (Work work in Working)
        {
            Rest(work.Arm);
        }
        Working.Clear();
    }

    private static void Rest(ExosuitDrillArm arm)
    {
        if (arm && arm.loopHit && arm.loopHit.playing)
        {
            Emitters.Stop(arm.loopHit);
            arm.fxControl.Stop(0);
        }
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("drill-together", $"Couldn't share the state of a rock: {e}");
    }
}
