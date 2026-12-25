using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Scan your friend for a check-up: their health, air, food and water, and an opinion nobody asked for.
///
/// The game's scanner already takes a friend's body for a player, but the only player it knows is you. So scanning a
/// friend ended in the story's own "you are infected" message, about yourself. Now a scan of a friend stays apart from
/// that. When it is done, their game is asked how they are, and answers with its own numbers.
/// </summary>
internal static class DoctorScanner
{
    private const float ScanTime = 1.7f;   // The game's own, for a player.
    private const float NotAgainFor = 8f;  // Or holding the trigger would do it over and over.
    private const float AnswerWithin = 3f;
    private const int MaxFailures = 5;

    private static readonly string[] Opinions =
    {
        "Smells of peeper.",
        "Healthy. Slightly damp.",
        "Too much kelp in the diet.",
        "Contains traces of bladderfish.",
        "No sign of intelligent life. Scan again?",
        "Attracts stalkers.",
    };

    private static readonly System.Random Dice = new();
    private static readonly List<ushort> Ids = new();
    private static float _again, _noAnswerAt = float.PositiveInfinity;
    private static ushort _patient;
    private static int _failures;

    public static void Register() => Hooks.Add(Hooks.Game, "PDAScanner", "Scan", typeof(DoctorScanner), prefix: nameof(Scan_Prefix));

    public static void Reset()
    {
        _again = 0f;
        _noAnswerAt = float.PositiveInfinity;
    }

    public static void Tick()
    {
        if (Time.unscaledTime >= _noAnswerAt)
        {
            _noAnswerAt = float.PositiveInfinity;
            GameMessages.Show("The scanner can't read your friend. They need the newest HundoBuddy, with DoctorScanner on.");
        }
    }

    // Prefix on PDAScanner.Scan, which runs every frame while you scan.
    public static bool Scan_Prefix(ref PDAScanner.Result __result)
    {
        if (_failures > MaxFailures || !PDAScanner.scanTarget.isPlayer)
        {
            return true;
        }
        try
        {
            if (!NitroxBridge.IsFriend(PDAScanner.scanTarget.gameObject))
            {
                return true;
            }
            __result = Examine(PDAScanner.scanTarget.gameObject);
            return false;
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("doctor-scanner", $"Scanning a friend failed: {e}");
            return true;
        }
    }

    private static PDAScanner.Result Examine(GameObject body)
    {
        if (!ToolsTogether.DoctorScan.Value || Time.unscaledTime < _again)
        {
            return PDAScanner.Result.None;
        }
        PDAScanner.scanTarget.progress += Time.deltaTime / ScanTime;
        if (PDAScanner.scanTarget.progress < 1f)
        {
            return PDAScanner.Result.Scan;
        }
        PDAScanner.scanTarget.progress = 0f;
        _again = Time.unscaledTime + NotAgainFor;
        if (Owner(body, out _patient))
        {
            var whom = new Vector3(_patient, 0f, 0f);
            bool asked = PeerEvents.Send(PeerEvents.ToolShot, (byte)ToolNews.Shot.HowAreYou, whom, Quaternion.identity);
            _noAnswerAt = Time.unscaledTime + (asked ? AnswerWithin : 0f);
        }
        return PDAScanner.Result.Done;
    }

    private static bool Owner(GameObject body, out ushort id)
    {
        NitroxBridge.RemotePlayerIds(Ids);
        foreach (ushort candidate in Ids)
        {
            if (NitroxBridge.BodyOf(NitroxBridge.FindRemote(candidate)) == body)
            {
                id = candidate;
                return true;
            }
        }
        id = 0;
        return false;
    }

    /// <summary>A friend has scanned somebody. If that was you, answer.</summary>
    public static void Asked(ushort sender, Vector3 position)
    {
        if (!NitroxBridge.InSession(out ushort me) || position.x != me || !ToolsTogether.DoctorScan.Value || !Player.main)
        {
            return;
        }
        var survival = Player.main.GetComponent<Survival>();
        bool eats = survival && GameModeUtils.RequiresSurvival();
        PeerEvents.Send(PeerEvents.ToolShot, (byte)ToolNews.Shot.ThisIsHow,
            new Vector3(Player.main.liveMixin.health, eats ? survival.food : -1f, eats ? survival.water : -1f),
            new Quaternion(sender, Player.main.oxygenMgr.GetOxygenAvailable(), Player.main.oxygenMgr.GetOxygenCapacity(), 0f));
        string name = NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender);
        GameMessages.Show($"{name} gives you a check-up. It tickles.", "A friend scanned you.");
        Haptics.Buzz(Haptics.Hand.Both, 0.5f, 40f, 0.25f);
    }

    /// <summary>The answer. The other friends in the game get it too, but only whoever asked shows it.</summary>
    public static void Answered(ushort sender, Vector3 position, Quaternion rotation)
    {
        if (sender != _patient || float.IsPositiveInfinity(_noAnswerAt) || !NitroxBridge.InSession(out ushort me) || rotation.x != me)
        {
            return;
        }
        _noAnswerAt = float.PositiveInfinity;
        string name = NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender);
        GameMessages.Show($"{name}: {Report(position, rotation.y, rotation.z)}", "The scanner's report about a friend came in.");
        GameMessages.Show(Opinion(position, rotation.y, rotation.z, Dice.Next(Opinions.Length)));
    }

    /// <param name="body">Health, food and water. Food and water are below zero in a game without hunger.</param>
    internal static string Report(Vector3 body, float air, float capacity)
    {
        string report = $"health {Whole(body.x)}, air {Whole(air)} of {Whole(capacity)}";
        return body.y < 0f ? report + "." : $"{report}, food {Whole(body.y)}, water {Whole(body.z)}.";
    }

    internal static string Opinion(Vector3 body, float air, float capacity, int pick)
    {
        if (body.x < 40f)
        {
            return "Leaks in several places. Apply a first aid kit.";
        }
        if (air < 0.2f * capacity)
        {
            return "Turning blue. It suits them, but not for long.";
        }
        if (body.z is >= 0f and < 25f)
        {
            return "Drier than a salt deposit. Add water.";
        }
        if (body.y is >= 0f and < 25f)
        {
            return "Mostly bones. Feed before use.";
        }
        return Opinions[Mathf.Abs(pick % Opinions.Length)];
    }

    private static int Whole(float value) => Mathf.RoundToInt(Mathf.Clamp(value, 0f, 9999f));
}
