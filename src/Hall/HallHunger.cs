using BepInEx.Configuration;

namespace HundoBuddy.Halls;

/// <summary>
/// An evening at the table doesn't starve anybody. The game's clock of hunger and thirst went on during a match, and in the
/// hall nobody sees his bars: whoever played long enough fell dead with the bat in his hand. So it stands still meanwhile.
/// </summary>
internal static class HallHunger
{
    private static readonly HookGuard Guard = new("hunger while you play");
    private static ConfigEntry<bool> _on;

    public static void Bind(ConfigFile config) => _on = config.Bind("Games", "NoHunger", true,
        "While you play table tennis or pool, you get neither hungry nor thirsty.");

    public static void Register() => Hooks.Add(Hooks.Game, "Survival", "UpdateStats", typeof(HallHunger), prefix: nameof(UpdateStats_Prefix));

    /// <summary>The time that makes hungry and thirsty.</summary>
    internal static float Counts(float seconds, bool isPlaying, bool isOn) => isPlaying && isOn ? 0f : seconds;

    // Prefix on Survival.UpdateStats(seconds), which makes you hungry and thirsty for that much time. None is a time it knows.
    public static void UpdateStats_Prefix(ref float __0)
    {
        if (Guard.On)
        {
            __0 = Counts(__0, HallGames.Mine != HallKind.None || HallWatcher.Kind != HallKind.None, _on.Value);
        }
    }
}
