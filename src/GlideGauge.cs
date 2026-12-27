using BepInEx.Configuration;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Five small windows on the Seaglide in your hand that show its battery, in VR. Otherwise you only see the charge as a
/// text, when there is one in your view. They go from blue to amber to red, and the last one blinks when it is nearly empty.
///
/// They are in a curved frame around the edge of its round screen. Without the model it is a row of five plain dots.
/// </summary>
internal static class GlideGauge
{
    private const int Lamps = 5;

    // Can be changed while the game runs, to try things out. Metres, in the Seaglide's own directions.
    private static Vector3 _place = new(0f, 0.15f, -0.09f); // The middle of the row: the edge of its round screen, towards you.
    private static float _apart = 0.014f, _size = 0.0055f;
    // The middle of the screen, where the housing is. The model starts there. It was made to fit the shape in the game's file
    // (0, 0.116, -0.027), but the game always draws the Seaglide in one of its animations, and all of them make it bigger.
    private static Vector3 _framePlace = new(0f, 0.1262f, -0.0292f);
    private static float _frameSize = 1.088f;
    private static float _amberBelow = 0.5f, _redBelow = 0.2f, _blinkBelow = 0.1f;
    private static Color _full = new(0.25f, 0.65f, 0.95f), _amber = new(1f, 0.65f, 0.15f), _red = new(1f, 0.25f, 0.18f);
    private static Color _unlit = new(0.08f, 0.1f, 0.12f);

    private static readonly Renderer[] Row = new Renderer[Lamps];
    private static ConfigEntry<bool> _enabled;
    private static GameObject _root;
    private static Material _lit, _dark;
    private static float _charge;
    private static bool _failed, _isModel;
    private static Component _around;

    /// <summary>Whether a Seaglide in your hand gets one.</summary>
    public static bool On => Hooks.SubmersedVr && _enabled.Value && !_failed;

    public static void Bind(ConfigFile config)
    {
        _enabled = config.Bind("Seaglide", "Gauge", true,
            "In VR, show the Seaglide's battery as five small windows around the edge of its screen.");
    }

    public static void Tick(Seaglide held)
    {
        bool shown = held && _enabled.Value && !_failed;
        if (!shown)
        {
            if (_root && _root.activeSelf)
            {
                _root.SetActive(false);
            }
            return;
        }
        if (_root && !_isModel && ModelStock.IsReady(ShipOutfit.Model))
        {
            Object.Destroy(_root); // The dots were only there until the model was.
            _root = null;
        }
        if (!_root)
        {
            Make();
        }
        Player player = Player.main;
        Component around = player.currentSub ? player.currentSub : player.currentEscapePod;
        if (_isModel && !ReferenceEquals(around, _around))
        {
            _around = around;
            SkyEnvironmentChanged.Send(_root, around); // The light of the rooms, or of the sea.
        }
        if (!_root.activeSelf)
        {
            _root.SetActive(true);
        }
        _charge = held.toggleLights.energyMixin.GetEnergyScalar();
        _lit.SetColor(ShaderPropertyID._Color, _charge < _redBelow ? _red : _charge < _amberBelow ? _amber : _full);
        int lit = GlideMapRules.Lamps(_charge, Lamps);
        bool blinkedOff = _charge < _blinkBelow && Time.unscaledTime % 1f > 0.5f;
        for (int i = 0; i < Lamps; i++)
        {
            Material look = i < lit && !blinkedOff ? _lit : _dark;
            if (Row[i].sharedMaterial != look)
            {
                Row[i].sharedMaterial = look;
            }
        }
    }

    /// <summary>After the hand has moved.</summary>
    public static void Late(Seaglide held)
    {
        if (!_root || !_root.activeSelf || !held)
        {
            return;
        }
        Transform glide = held.transform;
        _root.transform.SetPositionAndRotation(glide.TransformPoint(_isModel ? _framePlace : _place), glide.rotation);
        if (_isModel)
        {
            _root.transform.localScale = Vector3.one * _frameSize;
            return;
        }
        for (int i = 0; i < Lamps; i++)
        {
            Transform lamp = Row[i].transform;
            lamp.localPosition = new Vector3((i - (Lamps - 1) * 0.5f) * _apart, 0f, 0f);
            lamp.localScale = Vector3.one * _size;
        }
    }

    private static void Make()
    {
        if (!_lit)
        {
            _lit = Markers.SolidMaterial(_full);
            _dark = Markers.SolidMaterial(_unlit);
            _lit.hideFlags = _dark.hideFlags = HideFlags.HideAndDontSave; // Or the game clears them away with the next world.
        }
        _isModel = ModelStock.IsReady(ShipOutfit.Model);
        _around = null;
        if (_isModel)
        {
            ModelThing frame = ModelStock.Make(ShipOutfit.Model, null, "Gauge").LitByPlace();
            _root = frame.Root.gameObject;
            _root.name = "HundoBuddyGlideGauge";
            _root.GetComponent<SkyApplier>().dynamic = true; // It goes from one biome to the next.
            for (int i = 0; i < Lamps; i++)
            {
                Row[i] = ModelStock.Make(ShipOutfit.Model, _root.transform, "Lamp" + i).Renderers[0];
                Row[i].sharedMaterial = _dark;
            }
            return;
        }
        _root = new GameObject("HundoBuddyGlideGauge");
        for (int i = 0; i < Lamps; i++)
        {
            Row[i] = Markers.MakeDot(_root.transform, _dark).GetComponent<Renderer>();
        }
    }

    public static void GiveUp()
    {
        Reset();
        _failed = true;
    }

    public static void Reset()
    {
        if (_root) Object.Destroy(_root);
        if (_lit) Object.Destroy(_lit);
        if (_dark) Object.Destroy(_dark);
        _root = null;
        _lit = _dark = null;
    }
}
