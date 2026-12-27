using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Who is where aboard: a small figure for every player in the hologram of the ship next to the helm, in the colour they have
/// in Nitrox. It is as large against the ship as they are, stands on the right deck and turns with them. The hologram already
/// shows fires and leaks in the same way, so the figures use its scale and its place for icons. Until they have been read,
/// dots take their place.
/// </summary>
internal static class CrewDots
{
    private const float Size = 0.035f; // Of a dot, in metres. The whole hologram is 2.7 metres long, so a deck in it is 15 centimetres high.
    private const float LookEvery = 0.5f;

    private sealed class Dot
    {
        public Transform Player, Shown;
        public Material Material;
        public bool Aboard, IsMe, IsFigure;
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
            "Show everyone aboard as a small figure in the hologram of the Cyclops next to the helm, in the colour they have in Nitrox.");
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
        Camera eyes = MainCamera.camera;
        foreach (Dot dot in Dots.Values)
        {
            if (!dot.Player || !dot.Shown)
            {
                continue;
            }
            Vector3 place = hull.InverseTransformPoint(dot.Player.position);
            if (dot.IsFigure)
            {
                place.y -= Figures.Eyes * Figures.PersonHeight; // A player's place is at the height of their eyes.
                Transform faces = dot.IsMe && eyes ? eyes.transform : dot.Player;
                if (MapRules.Heading(hull.InverseTransformDirection(faces.forward), out Vector3 ahead))
                {
                    dot.Shown.localRotation = Quaternion.LookRotation(ahead, Vector3.up);
                }
            }
            dot.Shown.localPosition = place * _hologram.uiScale;
        }
    }

    private static void LookWhoIsAboard()
    {
        Figures.Want();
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
        if (Dots.TryGetValue(id, out Dot dot) && !dot.IsFigure && Figures.AreReady)
        {
            Remove(dot);
            Dots.Remove(id);
            dot = null;
        }
        if (dot == null)
        {
            Dots[id] = dot = new Dot { IsMe = friend == null };
            if (!(friend == null ? NitroxBridge.OwnColor(out Color color) : FriendInfo.TryColor(friend, out color)))
            {
                color = friend == null ? Color.cyan : Color.yellow;
            }
            dot.Material = Figures.Look(color);
            Transform holder = _hologram.iconHolder, figure = Figures.Make(Figures.Standing, holder, dot.Material);
            dot.IsFigure = figure;
            dot.Shown = figure ? figure : Markers.MakeDot(holder, dot.Material);
            dot.Shown.gameObject.layer = holder.gameObject.layer;
            dot.Shown.localScale = Vector3.one * (figure ? Figures.PersonHeight * _hologram.uiScale : Size / Mathf.Max(0.01f, holder.lossyScale.x));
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
