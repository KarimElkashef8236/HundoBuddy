namespace HundoBuddy;

/// <summary>
/// Warns everyone aboard before the ship takes a vehicle on its hull deeper than that one can bear.
///
/// In the bay the ship protects a vehicle, but out here the game goes on treating it like any other in the water. And a
/// Cyclops with hull upgrades dives a good deal deeper than most Seamoths.
/// </summary>
internal sealed class HullDepth
{
    private const float First = 50f, Last = 10f; // Metres left.
    private const float Forgets = 20f;           // Metres. The ship going up and down a little doesn't warn again.
    private const float SayAgain = 20f;          // Seconds, while it is being crushed.

    private int _said;
    private float _since;

    /// <summary>Called about once a second for a vehicle on the hull.</summary>
    public void Look(HullBerth berth, float seconds)
    {
        CrushDamage crush = berth.Body.crushDamage;
        if (!HullDock.Warn.Value || !crush || !crush.GetCanTakeCrushDamage() || !Player.main || Player.main.currentSub != berth.Ship)
        {
            return;
        }
        float left = crush.crushDepth - crush.GetDepth();
        switch (Next(left, seconds))
        {
            case 1:
                GameMessages.Show($"The {HullParking.NameOf(berth)} on the hull can't go much deeper: {left:0} m left.");
                break;
            case 2:
                GameMessages.Show($"Only {left:0} m left until the {HullParking.NameOf(berth)} on the hull gets crushed!");
                break;
            case 3:
                GameMessages.Show($"The {HullParking.NameOf(berth)} on the hull is being crushed! Go up.");
                break;
        }
    }

    /// <summary>Which warning is due now: 1 early, 2 late, 3 too deep, or 0 for none.</summary>
    /// <param name="left">Metres until it takes damage. Below 0 it does.</param>
    internal int Next(float left, float seconds)
    {
        _since += seconds;
        int level = left < 0f ? 3 : left < Last ? 2 : left < First ? 1 : 0;
        if (level > _said || (level == 3 && _since >= SayAgain))
        {
            _said = level;
            _since = 0f;
            return level;
        }
        while (_said > 0 && left > (_said == 3 ? 0f : _said == 2 ? Last : First) + Forgets)
        {
            _said--;
        }
        return 0;
    }
}
