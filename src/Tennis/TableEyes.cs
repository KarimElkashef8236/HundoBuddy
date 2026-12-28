using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// How high your eyes are over the floor at both tables. You choose it, because nobody else knows it: SteamVR's floor can't
/// be believed, see StandSums.Height. One height for standing and one for sitting, and which of the two counts is
/// remembered.
/// </summary>
internal static class TableEyes
{
    internal const int Lowest = 110, Highest = 195, Step = 3, Standing = 155, Sitting = 135; // Centimetres.

    private const string Section = "Games";

    private static ConfigEntry<bool> _isSitting;
    private static ConfigEntry<int> _standing, _sitting;

    public static void Bind(ConfigFile config)
    {
        _isSitting = config.Bind(Section, "SittingAtTables", false,
            "You sit while you play table tennis or pool. The buttons \"I'm sitting\" and \"I'm standing\" at the tables change it.");
        _standing = config.Bind(Section, "EyesStandingCm", Standing, new ConfigDescription(
            "How high your eyes are over the floor at both tables while you stand, in centimetres. More makes the tables lower. "
            + "The buttons \"Table lower\" and \"Table higher\" change it.", new AcceptableValueRange<int>(Lowest, Highest)));
        _sitting = config.Bind(Section, "EyesSittingCm", Sitting, new ConfigDescription(
            "The same while you sit.", new AcceptableValueRange<int>(Lowest, Highest)));
        // Up to 0.9.0 each table had a height of its own, against a floor that was often wrong. They say nothing any more.
        Forget(config, "TableTennis");
        Forget(config, "Pool");
    }

    private static void Forget(ConfigFile config, string section) => config.Remove(config.Bind(section, "TableHeight", 0).Definition);

    public static bool IsSitting => _isSitting != null && _isSitting.Value;

    /// <summary>In centimetres over the floor, for the way you play now.</summary>
    public static int Chosen => IsSitting ? _sitting.Value : _standing?.Value ?? Standing;

    /// <summary>The same in metres.</summary>
    public static float Metres => Chosen / 100f;

    /// <summary>
    /// The buttons that both panels have on every page: "Table lower", "Table higher", "I'm sitting" and "I'm standing". The
    /// table stays where it is, and you go the other way.
    /// </summary>
    /// <param name="said">What the board says about it.</param>
    /// <param name="isRefused">It goes no further.</param>
    public static bool Press(PanelButton button, out string said, out bool isRefused)
    {
        said = null;
        isRefused = false;
        switch (button)
        {
            case PanelButton.Lower:
            case PanelButton.Higher:
                bool isHigher = button == PanelButton.Higher;
                int before = Chosen, after = After(before, isHigher);
                isRefused = after == before;
                if (_standing != null)
                {
                    (IsSitting ? _sitting : _standing).Value = after;
                }
                said = isRefused ? isHigher ? "The table goes no higher" : "The table goes no lower" : Said;
                return true;
            case PanelButton.Sitting:
            case PanelButton.Standing:
                if (_isSitting != null)
                {
                    _isSitting.Value = button == PanelButton.Sitting;
                }
                said = Said;
                return true;
            default:
                return false;
        }
    }

    private static string Said => $"Your eyes are {Chosen} cm over the floor";

    internal static int After(int eyes, bool isTableHigher) => Mathf.Clamp(eyes + (isTableHigher ? -Step : Step), Lowest, Highest);
}
