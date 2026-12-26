using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The sums and the words for somebody in the jaws of a Reaper Leviathan. The numbers are the game's own (see
/// ReaperLeviathan): it does 15 damage a second, the first after one second, and lets go by itself after 8 to 13. A
/// Seamoth in good shape has 300 health, so only a damaged one breaks. No game objects here, so it can be tested.
/// </summary>
internal static class ReaperRules
{
    internal const float LetsGoFirst = 8f, LetsGoLast = 13f;
    internal const float Holds = 999f; // Seconds. It isn't going to break.

    /// <summary>What is going to happen when nobody does anything.</summary>
    internal enum Outlook { Holds, MayBreak, Breaks }

    /// <summary>Seconds until the vehicle breaks if the Reaper went on for ever.</summary>
    /// <param name="perHit">What a bite does to this vehicle. There is one every second.</param>
    /// <param name="held">Seconds since it was grabbed.</param>
    internal static float BreaksIn(float health, float perHit, float held)
    {
        if (perHit <= 0f)
        {
            return Holds;
        }
        float hits = Mathf.Ceil(Mathf.Max(health, 0.01f) / perHit);
        return Mathf.Min(Holds, hits - (held - Mathf.Floor(held)));
    }

    internal static Outlook Judge(float breaksIn, float held)
    {
        float end = held + breaksIn;
        return end >= LetsGoLast ? Outlook.Holds : end < LetsGoFirst ? Outlook.Breaks : Outlook.MayBreak;
    }

    /// <summary>The seconds to count down: until it breaks, or until the Reaper lets go at the latest.</summary>
    internal static int Countdown(float breaksIn, float held) =>
        Mathf.CeilToInt(Mathf.Max(0f, Judge(breaksIn, held) == Outlook.Holds ? LetsGoLast - held : breaksIn));

    // ---------- Words ----------

    internal static string Vehicle(bool isPrawn) => isPrawn ? "Prawn Suit" : "Seamoth";

    private static string Said(float breaksIn, float held)
    {
        int seconds = Countdown(breaksIn, held);
        return Judge(breaksIn, held) switch
        {
            Outlook.Breaks => $"It breaks in {seconds} s!",
            Outlook.MayBreak => $"It may break in {seconds} s.",
            _ => $"The hull will hold. It lets go within {seconds} s.",
        };
    }

    internal static string ForDriver(bool isPrawn, float breaksIn, float held, string hint) =>
        $"A Reaper has your {Vehicle(isPrawn)}!\n<size=75%>{Said(breaksIn, held)}\n{hint}</size>";

    internal static string ForFriend(string name, bool isPrawn, float distance, float breaksIn, float held) =>
        $"A Reaper has {name}'s {Vehicle(isPrawn)}, {Mathf.RoundToInt(distance)} m away!\n<size=75%>{Said(breaksIn, held)}\n"
        + "A gas pod, a torpedo or a Seamoth's perimeter defense makes it let go.</size>";

    /// <summary>For the friend's marker, after the name.</summary>
    internal static string Label(float breaksIn, float held)
    {
        int seconds = Countdown(breaksIn, held);
        return Judge(breaksIn, held) == Outlook.Holds ? $"held by a Reaper, {seconds} s" : $"held by a Reaper, breaks in {seconds} s";
    }

    /// <summary>What whoever sits in it can do.</summary>
    internal static string Hint(bool isPrawn, bool hasDefense, bool hasTorpedoes, Outlook outlook)
    {
        if (!isPrawn && hasDefense)
        {
            return "Use the perimeter defense!";
        }
        if (!isPrawn && hasTorpedoes)
        {
            return "Shoot a torpedo!";
        }
        return outlook == Outlook.Holds ? "Hold on." : "Get out before it breaks!";
    }

    // ---------- Messages ----------

    /// <summary>Both numbers in the one that is free in a message about a thing (see ItemId): whole seconds, and quarters.</summary>
    internal static float Pack(float breaksIn, float held, bool isPrawn) =>
        Mathf.RoundToInt(Mathf.Clamp(breaksIn, 0f, Holds)) * 200 + Mathf.Clamp(Mathf.RoundToInt(held * 4f), 0, 99) + (isPrawn ? 100 : 0);

    internal static void Unpack(float value, out float breaksIn, out float held, out bool isPrawn)
    {
        int whole = Mathf.Clamp(Mathf.RoundToInt(value), 0, (int)Holds * 200 + 199);
        breaksIn = whole / 200;
        isPrawn = whole % 200 >= 100;
        held = whole % 100 / 4f;
    }
}
