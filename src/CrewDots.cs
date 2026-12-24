using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Who is where aboard: a dot for every player in the hologram of the ship next to the helm, in the colour they have
/// in Nitrox. The hologram already shows fires and leaks in the same way, so dots use its scale and its place for icons.
/// </summary>
internal static class CrewDots
{
    private const float Size = 0.035f; // Metres. The whole hologram is 2.7 metres long, so a deck in it is 15 centimetres high.
    private const float LookEvery = 0.5f;

    private sealed class Dot
    {
        public Transform Player, Shown;
        public Material Material;
        public bool Aboard;
    }

    private static ConfigEntry<bool> _enabled;
    private static SubRoot _ship;
    private static CyclopsHolographicHUD _hologram;
    private static readonly Dictionary<ushort, Dot> Dots = new();
    private static readonly List<ushort> Friends = new(), Gone = new();
    private static float _nextLook;

    public static void Bind(ConfigFile config)
    {
        _enabled = config.Bind("Cyclops", "CrewOnHologram", true,
            "Show everyone aboard as a small dot in the hologram of the Cyclops next to the helm, in the colour they have in Nitrox.");
    }

    public static void Tick()
    {
        SubRoot ship = _enabled.Value && Player.main ? Player.main.currentSub : null;
        if (ship && (!ship.isCyclops || ship.subDestroyed))
        {
            ship = null;
        }
        if (ship != _ship)
        {
            Reset();
            _ship = ship;
            _hologram = ship ? ship.GetComponentInChildren<CyclopsHolographicHUD>(true) : null;
        }
        // The game hides the hologram while you are on the lower deck.
        if (!_ship || !_hologram || !_hologram.iconHolder || !_hologram.iconHolder.gameObject.activeInHierarchy)
        {
            return;
        }
        if (Time.unscaledTime >= _nextLook)
        {
            _nextLook = Time.unscaledTime + LookEvery;
            LookWhoIsAboard();
        }
        Transform hull = _ship.transform;
        foreach (Dot dot in Dots.Values)
        {
            if (dot.Player && dot.Shown)
            {
                dot.Shown.localPosition = hull.InverseTransformPoint(dot.Player.position) * _hologram.uiScale;
            }
        }
    }

    private static void LookWhoIsAboard()
    {
        foreach (Dot dot in Dots.Values)
        {
            dot.Aboard = false;
        }
        if (NitroxBridge.InSession(out ushort me))
        {
            Show(me, Player.main.transform, null);
            NitroxBridge.RemotePlayerIds(Friends);
            foreach (ushort id in Friends)
            {
                object friend = NitroxBridge.FindRemote(id);
                GameObject body = NitroxBridge.SubRootOf(friend) == _ship ? NitroxBridge.BodyOf(friend) : null;
                if (body)
                {
                    Show(id, body.transform, friend);
                }
            }
        }
        foreach (KeyValuePair<ushort, Dot> dot in Dots)
        {
            if (!dot.Value.Aboard)
            {
                Gone.Add(dot.Key);
            }
        }
        foreach (ushort id in Gone)
        {
            Remove(Dots[id]);
            Dots.Remove(id);
        }
        Gone.Clear();
    }

    /// <param name="friend">The other player in Nitrox, or null for this one.</param>
    private static void Show(ushort id, Transform player, object friend)
    {
        if (!Dots.TryGetValue(id, out Dot dot))
        {
            Dots[id] = dot = new Dot();
            if (!(friend == null ? NitroxBridge.OwnColor(out Color color) : FriendInfo.TryColor(friend, out color)))
            {
                color = friend == null ? Color.cyan : Color.yellow;
            }
            dot.Material = Markers.SolidMaterial(color);
            dot.Shown = Markers.MakeDot(_hologram.iconHolder, dot.Material);
            dot.Shown.gameObject.layer = _hologram.iconHolder.gameObject.layer;
            dot.Shown.localScale = Vector3.one * (Size / Mathf.Max(0.01f, _hologram.iconHolder.lossyScale.x));
        }
        dot.Player = player; // Nitrox makes a new body when someone rejoins.
        dot.Aboard = true;
    }

    private static void Remove(Dot dot)
    {
        if (dot.Shown) Object.Destroy(dot.Shown.gameObject);
        if (dot.Material) Object.Destroy(dot.Material);
    }

    public static void Reset()
    {
        foreach (Dot dot in Dots.Values)
        {
            Remove(dot);
        }
        Dots.Clear();
        _ship = null;
        _hologram = null;
        _nextLook = 0f;
    }
}
