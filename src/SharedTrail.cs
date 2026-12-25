using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UWE;

namespace HundoBuddy;

/// <summary>
/// The Pathfinder's trail of glowing discs shows the way to both of you.
///
/// Nitrox shares the tool, but not the discs it leaves behind, so only the one who laid a trail could follow it out of
/// a wreck. Now each game tells the other where its discs came to rest, and draws the friend's with the tool's own
/// disc, arrow and wave of blinking, in the friend's colour.
///
/// A disc is shot out and drifts for a moment, so it is told once it is there, and again if it moved after all. The
/// friend's discs are only for the eye: they stay where they are told to be, and nothing bumps into them.
/// </summary>
internal static class SharedTrail
{
    private sealed class Reel
    {
        public int Number;
        public DiveReel Tool;
        public List<DiveReelNode> Discs;           // The game's own list. It is emptied when the trail is cleared.
        public readonly List<float> Since = new(); // When each disc was first seen.
        public readonly List<Vector3?> Told = new();
    }

    private sealed class Trail
    {
        public ushort Owner;
        public int Number;
        public Color? Colour;
        public float NextWave;
        public readonly Disc[] Discs = new Disc[MostDiscs];
    }

    private sealed class Disc
    {
        public Vector3 Place;
        public Quaternion Turn;
        public DiveReelNode Body;
        public bool Coloured;
    }

    internal const int MostDiscs = 32; // A reel holds 20.
    private const int MostTrails = 12;
    private const int TellAtOnce = 4;
    private const float LookEvery = 1f;
    private const float AtRest = 2.5f;       // Seconds. The arrow comes out after two.
    private const float Moved = 0.5f;        // Metres.
    private const float WaveEvery = 5f;      // As the reel does it.
    private const float DiscAfterDisc = 0.5f;
    private const float GoneAfterGone = 0.2f;
    private const int MaxFailures = 5;

    private static readonly List<Reel> Reels = new();
    private static readonly List<Trail> Trails = new();
    private static AccessTools.FieldRef<DiveReelNode, Material> _arrow;
    private static AccessTools.FieldRef<DiveReelNode, Color> _baseColour;
    private static GameObject _discPrefab;
    private static bool _loading;
    private static int _lastNumber, _failures;
    private static float _nextLook;

    private static bool On => ToolsTogether.ShareTrail.Value && _failures <= MaxFailures;

    public static void Register()
    {
        try
        {
            _arrow = AccessTools.FieldRefAccess<DiveReelNode, Material>("arrowMat");
            _baseColour = AccessTools.FieldRefAccess<DiveReelNode, Color>("baseColor");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Friends' Pathfinder discs won't have their colour in this version of the game: {e.Message}");
            _arrow = null;
        }
        Hooks.Add(Hooks.Game, "DiveReel", "CreateNewNode", typeof(SharedTrail), postfix: nameof(Laid_Postfix));
        Hooks.Add(Hooks.Game, "DiveReel", "ResetNodes", typeof(SharedTrail), postfix: nameof(Cleared_Postfix));
        HandSync.PeerFound += TellAgain;
    }

    public static void Reset()
    {
        Reels.Clear();
        foreach (Trail trail in Trails)
        {
            Remove(trail);
        }
        Trails.Clear();
        _loading = false;
    }

    public static void Tick()
    {
        if (Time.time < _nextLook || (Reels.Count == 0 && Trails.Count == 0))
        {
            return;
        }
        _nextLook = Time.time + LookEvery;
        if (On && HandSync.AnyPeer)
        {
            TellMine();
        }
        ShowTheirs();
    }

    // ---------- Yours ----------

    // Postfix on DiveReel.CreateNewNode(Vector3, bool, bool).
    public static void Laid_Postfix(DiveReel __instance, List<DiveReelNode> ___nodes)
    {
        foreach (Reel known in Reels)
        {
            if (known.Tool == __instance)
            {
                return;
            }
        }
        Reels.RemoveAll(gone => !gone.Tool);
        Reels.Add(new Reel { Number = ++_lastNumber, Tool = __instance, Discs = ___nodes });
    }

    // Postfix on DiveReel.ResetNodes.
    public static void Cleared_Postfix(DiveReel __instance)
    {
        try
        {
            foreach (Reel reel in Reels)
            {
                if (reel.Tool == __instance)
                {
                    reel.Told.Clear();
                    reel.Since.Clear();
                    Tell(ToolNews.Shot.TrailGone, Vector3.zero, Code(reel.Number, 0), Vector3.zero);
                }
            }
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    private static void TellAgain()
    {
        foreach (Reel reel in Reels)
        {
            for (int i = 0; i < reel.Told.Count; i++)
            {
                reel.Told[i] = null;
            }
        }
    }

    // A few at a time. A newcomer gets a long trail within seconds.
    private static void TellMine()
    {
        int left = TellAtOnce;
        foreach (Reel reel in Reels)
        {
            if (!reel.Tool)
            {
                continue; // Picked up by somebody else, or out of sight. The discs stay as they are.
            }
            for (int i = 0; i < reel.Discs.Count && i < MostDiscs && left > 0; i++)
            {
                if (i == reel.Told.Count)
                {
                    reel.Told.Add(null);
                    reel.Since.Add(Time.time);
                }
                DiveReelNode disc = reel.Discs[i];
                if (!disc || Time.time - reel.Since[i] < AtRest || !IsNews(reel.Told[i], disc.transform.position))
                {
                    continue;
                }
                Vector3 place = disc.transform.position;
                if (Tell(ToolNews.Shot.TrailDisc, place, Code(reel.Number, i), disc.transform.eulerAngles))
                {
                    reel.Told[i] = place;
                    left--;
                }
            }
        }
    }

    private static bool Tell(ToolNews.Shot what, Vector3 place, float code, Vector3 turn) =>
        PeerEvents.Send(PeerEvents.ToolShot, (byte)what, place, new Quaternion(code, turn.x, turn.y, turn.z));

    internal static bool IsNews(Vector3? told, Vector3 place) =>
        told is not Vector3 before || (before - place).sqrMagnitude > Moved * Moved;

    /// <summary>Which disc of which reel, as one whole number that a float can carry.</summary>
    internal static float Code(int reel, int disc) => (reel & 0xFFFF) * MostDiscs + disc;

    internal static bool ReadCode(float code, out int reel, out int disc)
    {
        reel = disc = 0;
        if (!(code >= 0f) || code >= 0x10000 * MostDiscs || code != (int)code)
        {
            return false;
        }
        reel = (int)code / MostDiscs;
        disc = (int)code % MostDiscs;
        return true;
    }

    // ---------- Theirs ----------

    public static void Received(ushort sender, bool cleared, Vector3 position, Quaternion rotation)
    {
        // Also while the setting is off. A disc is told only once, and you may want to see it later.
        if (!ReadCode(rotation.x, out int number, out int index))
        {
            return;
        }
        Trail trail = Trails.Find(known => known.Owner == sender && known.Number == number);
        if (cleared)
        {
            if (trail != null)
            {
                Trails.Remove(trail);
                FadeAway(trail);
            }
            return;
        }
        if (trail == null)
        {
            if (Trails.Count >= MostTrails)
            {
                Remove(Trails[0]);
                Trails.RemoveAt(0);
            }
            trail = new Trail { Owner = sender, Number = number, NextWave = Time.time + WaveEvery };
            Trails.Add(trail);
        }
        Disc disc = trail.Discs[index] ??= new Disc();
        disc.Place = position;
        disc.Turn = Quaternion.Euler(rotation.y, rotation.z, rotation.w);
        if (disc.Body)
        {
            disc.Body.transform.SetPositionAndRotation(disc.Place, disc.Turn);
        }
        _nextLook = 0f;
    }

    private static void ShowTheirs()
    {
        for (int i = Trails.Count - 1; i >= 0; i--)
        {
            Trail trail = Trails[i];
            if (NitroxBridge.FindRemote(trail.Owner) is not object friend)
            {
                Remove(trail);
                Trails.RemoveAt(i);
                continue;
            }
            if (!On)
            {
                Remove(trail); // Only what you see of it. Turned on again, the discs are laid where they were.
                continue;
            }
            if (!_discPrefab)
            {
                Load();
                return;
            }
            Show(trail, friend);
        }
    }

    private static void Show(Trail trail, object friend)
    {
        if (trail.Colour == null && FriendInfo.TryColor(friend, out Color colour))
        {
            trail.Colour = colour;
        }
        bool wave = Time.time >= trail.NextWave;
        if (wave)
        {
            trail.NextWave = Time.time + WaveEvery;
        }
        Transform before = null;
        for (int i = 0; i < MostDiscs; i++)
        {
            Disc disc = trail.Discs[i];
            if (disc == null)
            {
                continue;
            }
            if (!disc.Body)
            {
                disc.Body = Lay(disc, first: i == 0);
                disc.Coloured = false;
            }
            disc.Body.previousArrowPos = before;
            before = disc.Body.transform;
            if (!disc.Coloured && trail.Colour is Color own)
            {
                disc.Coloured = Paint(disc.Body, own);
            }
            if (wave)
            {
                disc.Body.Blink(i * DiscAfterDisc);
            }
        }
    }

    private static DiveReelNode Lay(Disc disc, bool first)
    {
        DiveReelNode body = UnityEngine.Object.Instantiate(_discPrefab, disc.Place, disc.Turn).GetComponent<DiveReelNode>();
        body.name = "HundoBuddy friend's disc";
        body.firstArrow = first;
        body.collider.enabled = false;
        body.worldForces.enabled = false;
        body.rb.constraints = RigidbodyConstraints.FreezeAll; // Above water a disc keeps pushing itself up from the floor.
        return body;
    }

    // The disc reads its own colour when it starts, which is after it was laid.
    private static bool Paint(DiveReelNode body, Color colour)
    {
        if (_arrow == null)
        {
            return true;
        }
        if (!_arrow(body))
        {
            return false;
        }
        _baseColour(body) = colour;
        body.light.color = colour;
        return true;
    }

    private static void Remove(Trail trail)
    {
        foreach (Disc disc in trail.Discs)
        {
            if (disc != null && disc.Body)
            {
                UnityEngine.Object.Destroy(disc.Body.gameObject);
            }
        }
    }

    private static void FadeAway(Trail trail)
    {
        int gone = 0;
        foreach (Disc disc in trail.Discs)
        {
            if (disc != null && disc.Body)
            {
                disc.Body.DestroySelf(gone++ * GoneAfterGone); // One after the other, as your own do.
            }
        }
    }

    private static void Load()
    {
        if (!_loading)
        {
            _loading = true;
            CoroutineHost.StartCoroutine(LoadDisc());
        }
    }

    // The tool knows what its discs look like. It needn't be anywhere near, so ask the game for one.
    private static IEnumerator LoadDisc()
    {
        CoroutineTask<GameObject> request = CraftData.GetPrefabForTechTypeAsync(TechType.DiveReel, false);
        yield return request;
        GameObject tool = request.GetResult();
        _discPrefab = tool && tool.TryGetComponent(out DiveReel reel) ? reel.nodePrefab : null;
        _loading = false;
        if (!_discPrefab)
        {
            _failures = MaxFailures + 1;
            Plugin.LogOnce("shared-trail-disc", "Couldn't find the Pathfinder's disc, so friends' trails aren't shown.");
        }
    }

    private static void Fail(Exception e)
    {
        _failures++;
        Plugin.LogOnce("shared-trail", $"Couldn't share a Pathfinder trail: {e}");
    }
}
