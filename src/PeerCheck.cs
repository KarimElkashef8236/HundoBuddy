using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Tells the player, once per other player, when someone's HundoBuddy doesn't match theirs or doesn't answer.
/// Before this, a mismatch just looked like hands that don't work.
/// </summary>
internal static class PeerCheck
{
    private const float CheckEvery = 1f;

    // Hellos go out every 5 seconds until someone answers, so this is plenty once they are really in the game.
    private const float SilentFor = 45f;

    private static readonly ModVersion FirstWithFingers = new(0, 2, 0), FirstWithSeaMarks = new(0, 5, 0);

    private readonly struct Answer
    {
        public readonly ModVersion Mod;
        public readonly bool SameProtocol;

        public Answer(ModVersion mod, bool sameProtocol)
        {
            Mod = mod;
            SameProtocol = sameProtocol;
        }
    }

    private static readonly Dictionary<ushort, Answer> Answers = new();
    private static readonly Dictionary<ushort, float> MovingSince = new();
    private static readonly HashSet<ushort> Checked = new();
    private static readonly HashSet<ushort> CalledSilent = new();
    private static float _nextCheck;

    /// <summary>A handshake arrived. This can be before that player shows up in the player list.</summary>
    public static void Heard(ushort id, ModVersion mod, bool sameProtocol) => Answers[id] = new Answer(mod, sameProtocol);

    /// <summary>Whether anyone else's HundoBuddy is new enough to show the marks from the sea map.</summary>
    public static bool AnyoneSeesMarks
    {
        get
        {
            foreach (KeyValuePair<ushort, Answer> peer in Answers)
            {
                if (peer.Value.Mod.CompareTo(FirstWithSeaMarks) >= 0)
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>Whether this player's HundoBuddy is at least this new. One like your own always is, also in a test build.</summary>
    public static bool Knows(ushort id, ModVersion since) =>
        Answers.TryGetValue(id, out Answer answer) && answer.SameProtocol && (answer.Mod.Equals(ModVersion.Mine) || answer.Mod.CompareTo(since) >= 0);

    /// <summary>Whether this player is surely without it: their HundoBuddy is older, or they are in the game and it never answers.</summary>
    public static bool Lacks(ushort id, ModVersion since) => Answers.ContainsKey(id) ? !Knows(id, since) : CalledSilent.Contains(id);

    public static void Forget(ushort id)
    {
        Answers.Remove(id);
        MovingSince.Remove(id);
        Checked.Remove(id);
        CalledSilent.Remove(id);
    }

    public static void Clear()
    {
        Answers.Clear();
        MovingSince.Clear();
        Checked.Clear();
        CalledSilent.Clear();
        _nextCheck = 0f;
    }

    public static void Tick(float now, List<ushort> roster)
    {
        if (now < _nextCheck)
        {
            return;
        }
        _nextCheck = now + CheckEvery;
        foreach (ushort id in roster)
        {
            if (Checked.Contains(id))
            {
                continue;
            }
            object remote = NitroxBridge.FindRemote(id);
            if (Answers.TryGetValue(id, out Answer answer))
            {
                Checked.Add(id);
                string About(string name) => PeerNotices.VersionMismatch(name, ModVersion.Mine, answer.Mod,
                    canShareHands: answer.SameProtocol, canShareFingers: answer.Mod.CompareTo(FirstWithFingers) >= 0);
                if (About(NitroxBridge.NameOf(remote, id)) is string message)
                {
                    GameMessages.Show(message, logged: About($"Player {id}"));
                }
            }
            else if (!CalledSilent.Contains(id) && IsMoving(remote))
            {
                if (!MovingSince.TryGetValue(id, out float since))
                {
                    MovingSince[id] = now;
                }
                else if (now - since > SilentFor)
                {
                    CalledSilent.Add(id);
                    GameMessages.Show(PeerNotices.NoAnswer(NitroxBridge.NameOf(remote, id)), logged: PeerNotices.NoAnswer($"Player {id}"));
                }
            }
        }
    }

    // Loading in can take minutes, and nobody answers before that. The smoother is added with a player's first
    // movement, so it tells that they are really in the game. (With smoothing turned off this never says anything.)
    private static bool IsMoving(object remote)
    {
        GameObject body = NitroxBridge.BodyOf(remote);
        return body && body.GetComponent<RemoteMotionSmoother>();
    }
}
