using BepInEx.Configuration;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The screens that show what the ship's radio plays when that has a picture: one on a swing arm at the helm, a larger one
/// on a wall, and one at each end of the halls of the games. All of them show the same picture, whole and with nothing on it.
///
/// Whoever has a picture gives it to Show and asks NearestLook how well it is seen. Without one there is nothing of all this
/// but the folded arm.
/// </summary>
internal static class VideoScreens
{
    private const float LooksAtPowerEvery = 0.5f; // Seconds.

    // Not constants, so they can be tried out while the game runs.
    private static float _staysFor = 6f;                          // Seconds without a picture before the screens go: the next song comes.
    private static float _inTheDark = 0.72f, _inHall = 0.9f;      // How bright the picture is.
    private static float _dimTime = 1.5f;                         // Seconds, as the ship's lights take.
    private static float _sameDeck = 1.8f;                        // Metres that eyes are above or below a screen in the ship to see it.

    private static ConfigEntry<bool> _enabled;

    private static Texture _picture;
    private static float _seenAt = float.NegativeInfinity, _bright = 1f, _powerAt;
    private static bool _hasPower = true, _isBroken, _looks;
    private static float _metres = float.PositiveInfinity;

    /// <summary>Makes the setting. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config) =>
        _enabled = config.Bind("Cyclops", "VideoScreens", true,
            "Screens for the videos of the Cyclops's radio: one on a swing arm left of the pilot's seat, a larger one on a wall, and "
            + "one at each end of the hall while you play table tennis or pool. In VR, take the one at the helm by a bar at its side. "
            + "Off: the radio doesn't offer YouTube either, because its rules want its player to be seen.");

    public static void Register() => HelmScreen.Register();

    /// <summary>
    /// Whether a picture can be shown. When not, a source that has to be seen can't be offered.
    /// </summary>
    public static bool On => _enabled.Value && !_isBroken && !ModelStock.HasFailed(ScreenArm.Model);

    /// <summary>And there are screens right now, for whoever is aboard. Not while their model is still being read.</summary>
    public static bool CanShow => On && ModelStock.IsReady(ScreenArm.Model);

    /// <summary>
    /// The picture from now on. Say it again when it is another texture. It is only shown, whoever made it takes it away.
    /// </summary>
    /// <param name="picture">Null: nothing plays.</param>
    public static void Show(Texture picture) => _picture = picture;

    /// <summary>How well the picture is seen, as it was in the last frame.</summary>
    /// <param name="looks">A screen is in view.</param>
    /// <returns>Metres from your eyes to the nearest one in view, or else to the nearest. Infinite while there is none.</returns>
    public static float NearestLook(out bool looks)
    {
        looks = _looks;
        return _metres;
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        SubRoot ship = On ? ShipLife.Aboard() : null;
        if (!ship || !ModelStock.IsReady(ScreenArm.Model))
        {
            Remove();
            return;
        }
        float now = Time.unscaledTime;
        bool hasFilm = _picture; // Also false when it was destroyed.
        _seenAt = hasFilm ? now : _seenAt;
        bool isOut = now - _seenAt < _staysFor;
        HelmScreen.Tick(ship, isOut, now);
        if (isOut)
        {
            WallScreen.Tick(ship, now);
            HallScreens.Tick(now);
        }
        else
        {
            WallScreen.Remove();
            HallScreens.Remove();
        }
        if (now >= _powerAt)
        {
            _powerAt = now + LooksAtPowerEvery;
            _hasPower = !ship.powerRelay || ship.powerRelay.GetPowerStatus() != PowerSystem.Status.Offline;
        }
        ScreenLook.Film(hasFilm ? _picture : null, hasFilm ? Bright(ship) : 1f);
        HelmScreen.Screen?.Show(hasFilm, _hasPower);
        WallScreen.Screen?.Show(hasFilm, _hasPower);
        HallScreens.Screen(0)?.Show(hasFilm, _hasPower);
        HallScreens.Screen(1)?.Show(hasFilm, _hasPower);
        Look(ship, hasFilm);
    }

    /// <summary>Called when a multiplayer session ends.</summary>
    public static void Reset()
    {
        Remove();
        HelmScreen.Reset();
        _picture = null;
        _seenAt = float.NegativeInfinity;
        ScreenLook.Film(null, 1f);
    }

    /// <summary>Called when Tick has failed too often and won't run again. The screens are gone by then.</summary>
    public static void TurnedOff() => _isBroken = true;

    private static void Remove()
    {
        HelmScreen.Remove();
        WallScreen.Remove();
        HallScreens.Remove();
        _metres = float.PositiveInfinity;
        _looks = false;
    }

    /// <summary>A little less without the ship's lights, or it would be a lamp. In a hall it goes with the lamps of that.</summary>
    private static float Bright(SubRoot ship)
    {
        if (TennisHall.HidesShip)
        {
            return _inHall * HallRoom.Level;
        }
        bool isDark = ship.lightControl && ship.lightControl.state == LightingController.LightingState.Damaged;
        return _bright = Mathf.MoveTowards(_bright, isDark ? _inTheDark : 1f, (1f - _inTheDark) * Time.unscaledDeltaTime / _dimTime);
    }

    private static void Look(SubRoot ship, bool hasFilm)
    {
        _metres = float.PositiveInfinity;
        _looks = false;
        Camera eyes = MainCamera.camera;
        if (!hasFilm || !eyes)
        {
            return;
        }
        Transform head = eyes.transform;
        if (TennisHall.HidesShip)
        {
            See(HallScreens.Screen(0), head, null);
            See(HallScreens.Screen(1), head, null);
            return;
        }
        See(HelmScreen.Screen, head, ship.transform);
        See(WallScreen.Screen, head, ship.transform);
    }

    /// <param name="ship">Null in a hall, which has only one floor.</param>
    private static void See(ScreenLook screen, Transform head, Transform ship)
    {
        if (screen == null)
        {
            return;
        }
        Vector3 middle = screen.Middle, off = middle - head.position;
        float metres = off.magnitude;
        bool looks = (!ship || Mathf.Abs(Vector3.Dot(off, ship.up)) < _sameDeck)
            && ScreenMoves.IsInView(head.position, head.forward, middle, -screen.Root.forward, screen.HalfWide);
        if (looks == _looks ? metres < _metres : looks)
        {
            _metres = metres;
            _looks = looks;
        }
    }
}
