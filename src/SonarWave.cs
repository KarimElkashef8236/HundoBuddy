using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>When the Cyclops's sonar also draws its grid over everything you see.</summary>
internal enum SonarGrid
{
    Never,
    AtTheHelm,
    Always,
}

/// <summary>The sums behind the wave. Pure code, for testing.</summary>
internal static class SonarRules
{
    internal static float Takes = 3f;          // Seconds from the ship to the edge. The next ping comes after five.
    internal static float GlowsFor = 1.4f;     // Seconds a blip stays bright.
    private static float _fadesFrom = 0.55f;   // The share of the way after which the wave gets fainter.
    private static float _clearOfEyes = 0.2f;  // Metres around your eyes in which it can't be seen, if you lean over the map.

    /// <summary>Metres from the ship on the map.</summary>
    public static float Radius(float age, float reach) => reach * Mathf.Clamp01(age / Takes);

    /// <summary>Seconds after the ping at which it passes something on the map. Never when that is beyond the edge.</summary>
    public static float PassesAt(float distance, float reach) =>
        reach > 0.01f && distance <= reach * 1.05f ? distance / reach * Takes : float.PositiveInfinity;

    /// <summary>How bright the wave is, from 0 to 1.</summary>
    /// <param name="eyes">Metres from the middle of the map to your eyes.</param>
    public static float Strength(float radius, float reach, float eyes)
    {
        float share = reach > 0.01f ? radius / reach : 1f;
        float edge = 1f - Mathf.Clamp01((share - _fadesFrom) / (1f - _fadesFrom));
        return edge * Mathf.Clamp01(share * 12f) * Mathf.Clamp01(Math.Abs(eyes - radius) / _clearOfEyes);
    }

    /// <summary>How bright something is, this long after the wave passed it: at once, and then slowly back.</summary>
    public static float Glow(float since)
    {
        float left = 1f - Mathf.Clamp01(since / GlowsFor);
        return since < 0f ? 0f : left * left;
    }

    /// <summary>Whether two games ping at clearly different times. A little is only the way the message takes.</summary>
    /// <param name="since">Seconds from this game's last ping to the other one's.</param>
    public static bool IsOffBeat(float since, float every)
    {
        float into = Mathf.Repeat(since, every);
        return Math.Min(into, every - into) > 0.4f;
    }

    /// <summary>Through the outside cameras there is no map to look at, so there the grid always stays.</summary>
    public static bool ShowsGrid(SonarGrid grid, bool steering, bool cameras) =>
        cameras || grid == SonarGrid.Always || (grid == SonarGrid.AtTheHelm && steering);
}

/// <summary>
/// When to tell the others whether the sonar is on. Nitrox does that when somebody presses the button. But the game also
/// turns it off by itself, when the pilot gets up or the power is gone. Nitrox doesn't notice, so it went on pinging for
/// everybody else, and after the wheel changed hands it could be on for the new pilot and off for the old one. So whoever
/// moves the ship says how it is after every change, once that has lasted a moment: the wheel may be on its way to
/// somebody. Pure code, for testing.
/// </summary>
internal sealed class SonarSwitch
{
    public const float Settles = 1f; // Seconds.

    private bool _known, _moves, _on, _untold;
    private float _since;

    /// <summary>Another ship. How it is when you come aboard is no news.</summary>
    public void Restart() => _known = false;

    /// <param name="moves">Whether this game moves the ship.</param>
    /// <returns>True when the others have to be told now.</returns>
    public bool Step(float now, bool moves, bool on)
    {
        if (!_known || moves != _moves || on != _on)
        {
            _untold = _known;
            _known = true;
            _moves = moves;
            _on = on;
            _since = now;
        }
        if (!_untold || !moves || now - _since < Settles)
        {
            return false;
        }
        _untold = false;
        return true;
    }
}

/// <summary>
/// The Cyclops's sonar as a wave on the small map next to the helm.
///
/// The game answers each ping with a grid that runs over your whole view, also when you are frying a fish in the back of
/// the ship. The map at the bow, which knows where everything is, shows nothing of it. Now a glowing shell runs out from the
/// little ship there, and every blip lights up as it passes. The grid is a setting.
///
/// Each game pings by its own clock, and one that joined later pings at another time. So the game that moves the ship tells
/// the others when it does, and they follow. The shell is a copy of the red ball on the same map, in another colour.
/// In a ship whose map isn't as expected, the sonar stays as the game has it.
/// </summary>
internal static class SonarWave
{
    private const float Near = 6f;          // Metres from your eyes to the map. From further off you don't see it.
    private const float TrustsFor = 11f;    // Seconds after the other game's last ping. Two of them may get lost.
    private const float LookEvery = 0.25f;
    private const string Ping = "SonarPing";

    private static Color _color = new(0.25f, 0.85f, 1f, 0.8f);
    private static float _brighter = 2.5f, _bigger = 0.6f; // How much a blip gains when the wave passes.
    private static float _plainReach = 1f; // Metres on the game's own map, which has another scale.

    private sealed class Lit
    {
        public CyclopsHUDSonarPing Ping;
        public Vector3 Size;
    }

    private static readonly HookGuard Guard = new("the sonar's wave");
    private const string GridDistance = "_SonarPingDistance";
    private static readonly List<Lit> Bright = new();

    private static ConfigEntry<bool> _enabled;
    private static ConfigEntry<SonarGrid> _grid;
    private static AccessTools.FieldRef<CyclopsHUDSonarPing, List<Renderer>> _parts;
    private static AccessTools.FieldRef<CyclopsHUDSonarPing, Color> _own;

    private static CyclopsSonarButton _button;     // The one that pinged last here, and when.
    private static float _pingedAt, _toldAt = -100f;

    private static CyclopsSonarDisplay _map; // The one with a wave on it.
    private static CyclopsExternalCams _cameras;
    private static SonarScreenFX _screen;
    private static Transform _shell;
    private static Material _look;
    private static MaterialPropertyBlock _block;
    private static float _startedAt, _reach;
    private static int _tickedIn = -100; // Which frame Tick last ran in. It stops for good after repeated errors.

    private static readonly SonarSwitch Switch = new();
    private static SubRoot _aboard;
    private static CyclopsSonarButton _itsButton;
    private static float _nextLook;

    internal static bool Enabled => _enabled.Value;

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config)
    {
        _enabled = config.Bind("Cyclops", "SonarWave", true,
            "Each ping of the Cyclops's sonar runs out from the little ship on the sonar map next to the helm as a glowing wave, "
            + "and creatures light up as it passes. You both see it.");
        _grid = config.Bind("Cyclops", "SonarGrid", SonarGrid.Never,
            "With SonarWave on: when the Cyclops's sonar also draws the game's own grid over your whole view, which shows the ground in the dark. "
            + "Through the outside cameras you always see it.");
    }

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.SonarWave, Received);
        Hooks.Add(Hooks.Game, "CyclopsSonarButton", Ping, typeof(SonarWave), postfix: nameof(SonarPing_Postfix));
    }

    /// <summary>What a blip looks like, which the game keeps to itself.</summary>
    internal static bool Resolve()
    {
        _parts ??= AccessTools.FieldRefAccess<CyclopsHUDSonarPing, List<Renderer>>("renderers");
        _own ??= AccessTools.FieldRefAccess<CyclopsHUDSonarPing, Color>("currentColor");
        return _parts != null && _own != null;
    }

    // Postfix on CyclopsSonarButton.SonarPing(), which every game aboard calls every five seconds by itself. Nitrox does all
    // of it in a prefix. Without power that turns the sonar off instead.
    public static void SonarPing_Postfix(CyclopsSonarButton __instance, bool ____sonarActive)
    {
        if (!Guard.On || !____sonarActive || !Player.main || Player.main.currentSub != __instance.subRoot || !NitroxBridge.InSession(out _))
        {
            return;
        }
        try
        {
            float now = Time.unscaledTime;
            _button = __instance;
            _pingedAt = now;
            bool mine = NitroxBridge.Moves(NitroxBridge.SharedId(__instance.subRoot));
            if (mine)
            {
                PeerEvents.Send(PeerEvents.SonarWave, 0, Vector3.zero, Quaternion.identity);
            }
            if (!HasMap(__instance.subRoot))
            {
                return;
            }
            if (mine || now - _toldAt > TrustsFor)
            {
                Start(now);
            }
            HideGrid(__instance.subRoot);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>Whether the wave can be seen there. If not, the game's own grid has to stay.</summary>
    private static bool HasMap(SubRoot ship) =>
        _enabled.Value && Time.frameCount - _tickedIn <= 2 && SeaMap.Ship == ship && SeaMap.Display;

    private static void HideGrid(SubRoot ship)
    {
        if (!_cameras || !_cameras.transform.IsChildOf(ship.transform))
        {
            _cameras = ship.GetComponentInChildren<CyclopsExternalCams>(true);
        }
        if (SonarRules.ShowsGrid(_grid.Value, HelmControls.Steering() == ship, _cameras && _cameras.GetActive()))
        {
            return;
        }
        if (!_screen)
        {
            _screen = SNCameraRoot.main ? SNCameraRoot.main.mainCam.GetComponent<SonarScreenFX>() : null;
        }
        if (_screen)
        {
            _screen.enabled = false; // It was only just started, and nothing has been drawn yet.
            Shader.SetGlobalFloat(GridDistance, 1.01f); // As it stands after a ping has run out.
        }
    }

    // The game that moves the ship pings now.
    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        SubRoot ship = NitroxBridge.SubRootOf(NitroxBridge.FindRemote(sender));
        if (!ship || ship != ShipLife.Aboard())
        {
            return;
        }
        float now = Time.unscaledTime;
        _toldAt = now;
        if (HasMap(ship))
        {
            Start(now);
        }
        // The sound comes from this game's own ping, so that has to keep the same time.
        if (_button && _button.subRoot == ship && _button.IsInvoking(Ping) && SonarRules.IsOffBeat(now - _pingedAt, _button.pingIterationDuration))
        {
            _button.CancelInvoke(Ping);
            _button.InvokeRepeating(Ping, _button.pingIterationDuration, _button.pingIterationDuration);
            _pingedAt = now;
        }
    }

    // ---------- The wave ----------

    private static void Start(float now)
    {
        Fade();
        _map = null;
        if (SeaMap.EyesAway > Near || !Resolve())
        {
            return;
        }
        if (!_shell || _shell.parent != SeaMap.Display.transform)
        {
            Build(SeaMap.Display);
        }
        _map = SeaMap.Display;
        _startedAt = now;
        _reach = SeaMap.Enabled ? SeaMapRules.Reach * SeaMap.Scale : _plainReach;
    }

    private static void Build(CyclopsSonarDisplay map)
    {
        RemoveShell();
        MeshRenderer ball = map.noiseRangeObject ? map.noiseRangeObject.GetComponentInChildren<MeshRenderer>(true) : null;
        MeshFilter shape = ball ? ball.GetComponent<MeshFilter>() : null;
        if (!shape || !shape.sharedMesh || !ball.sharedMaterial)
        {
            Plugin.LogOnce("sonar-wave", "The ball on this Cyclops's sonar map isn't as expected, so a ping only lights up the blips.");
            return;
        }
        _look = new Material(ball.sharedMaterial);
        var shell = new GameObject("HundoBuddySonarWave") { layer = ball.gameObject.layer };
        shell.SetActive(false);
        _shell = shell.transform;
        _shell.SetParent(map.transform, false);
        shell.AddComponent<MeshFilter>().sharedMesh = shape.sharedMesh;
        var renderer = shell.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = _look;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        _tickedIn = Time.frameCount;
        TellTheOthers(Time.unscaledTime);
        if (_map is null)
        {
            return;
        }
        float age = Time.unscaledTime - _startedAt;
        if (!_map || !_enabled.Value || _map != SeaMap.Display || age > SonarRules.Takes + SonarRules.GlowsFor)
        {
            Fade();
            _map = null;
            return;
        }
        float radius = SonarRules.Radius(age, _reach);
        if (_shell)
        {
            float strength = age < SonarRules.Takes ? SonarRules.Strength(radius, _reach, SeaMap.EyesAway) : 0f;
            bool seen = strength > 0.01f;
            if (_shell.gameObject.activeSelf != seen)
            {
                _shell.gameObject.SetActive(seen);
            }
            if (seen)
            {
                _shell.localScale = Vector3.one * (radius * 2f); // The ball is one metre wide.
                _look.SetColor(ShaderPropertyID._Color, _color * strength);
            }
        }
        Vector3 middle = _map.transform.position;
        foreach (SeaMap.Blip blip in SeaMap.Blips)
        {
            if (blip.Shown && blip.Ping.pingTop)
            {
                Shine(blip.Ping, SonarRules.Glow(age - SonarRules.PassesAt(Vector3.Distance(blip.Ping.pingTop.position, middle), _reach)));
            }
        }
    }

    private static void TellTheOthers(float now)
    {
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        SubRoot ship = _enabled.Value && NitroxBridge.InSession(out _) ? ShipLife.Aboard() : null;
        if (!ReferenceEquals(ship, _aboard))
        {
            _aboard = ship;
            _itsButton = ship ? ship.GetComponentInChildren<CyclopsSonarButton>(true) : null;
            Switch.Restart();
        }
        if (_itsButton && NitroxBridge.SharedId(ship) is object id && Switch.Step(now, NitroxBridge.Moves(id), _itsButton.IsInvoking(Ping)))
        {
            NitroxBridge.ShareShip(id);
        }
    }

    private static void Shine(CyclopsHUDSonarPing blip, float glow)
    {
        Lit lit = null;
        foreach (Lit known in Bright)
        {
            if (ReferenceEquals(known.Ping, blip))
            {
                lit = known;
            }
        }
        if (lit == null)
        {
            if (glow <= 0f)
            {
                return;
            }
            lit = new Lit { Ping = blip, Size = blip.pingTop.localScale };
            Bright.Add(lit);
        }
        Paint(lit, glow);
        if (glow <= 0f)
        {
            Bright.Remove(lit);
        }
    }

    /// <summary>Makes a blip brighter and bigger than it is by itself. With 0 it is as the game had it.</summary>
    private static void Paint(Lit lit, float glow)
    {
        lit.Ping.pingTop.localScale = lit.Size * (1f + _bigger * glow);
        Color own = _own(lit.Ping), color = own * (1f + _brighter * glow);
        color.a = Mathf.Lerp(own.a, 1f, glow);
        _block ??= new MaterialPropertyBlock();
        _block.SetColor(ShaderPropertyID._Color, color);
        foreach (Renderer part in _parts(lit.Ping)) // None for a decoy, which has no colour of its own.
        {
            if (part)
            {
                part.SetPropertyBlock(_block);
            }
        }
    }

    /// <summary>The wave is over: everything on the map looks as it did.</summary>
    private static void Fade()
    {
        foreach (Lit lit in Bright)
        {
            if (lit.Ping && lit.Ping.pingTop)
            {
                Paint(lit, 0f);
            }
        }
        Bright.Clear();
        if (_shell)
        {
            _shell.gameObject.SetActive(false);
        }
    }

    private static void RemoveShell()
    {
        if (_shell)
        {
            UnityEngine.Object.Destroy(_shell.gameObject);
        }
        if (_look)
        {
            UnityEngine.Object.Destroy(_look);
        }
        _shell = null;
        _look = null;
    }

    /// <summary>Called when a multiplayer session ends.</summary>
    public static void Reset()
    {
        Fade();
        RemoveShell();
        _map = null;
        _button = _itsButton = null;
        _aboard = null;
        _cameras = null;
        _screen = null;
        _toldAt = -100f;
    }
}
