using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A row of small lamps on the Seaglide in your hand that shows its battery, in VR. Otherwise you only see the charge as
/// a text, when there is one in your view. They go from blue to amber to red, and the last one blinks when it is nearly empty.
/// </summary>
internal static class GlideGauge
{
    private const int Lamps = 5;

    // Can be changed while the game runs, to try things out. Metres, in the Seaglide's own directions.
    private static Vector3 _place = new(0f, 0.15f, -0.09f); // The middle of the row: the edge of its round screen, towards you.
    private static float _apart = 0.014f, _size = 0.0055f;
    private static float _amberBelow = 0.5f, _redBelow = 0.2f, _blinkBelow = 0.1f;
    private static Color _full = new(0.25f, 0.65f, 0.95f), _amber = new(1f, 0.65f, 0.15f), _red = new(1f, 0.25f, 0.18f);
    private static Color _unlit = new(0.08f, 0.1f, 0.12f);

    private static readonly Renderer[] Row = new Renderer[Lamps];
    private static ConfigEntry<bool> _enabled;
    private static GameObject _root;
    private static Material _lit, _dark;
    private static float _charge;
    private static bool _failed;

    public static void Bind(ConfigFile config)
    {
        _enabled = config.Bind("Seaglide", "Gauge", true,
            "In VR, show the Seaglide's battery as a row of small lamps on its housing.");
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
        if (!_root)
        {
            Make();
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
        _root.transform.SetPositionAndRotation(glide.TransformPoint(_place), glide.rotation);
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
