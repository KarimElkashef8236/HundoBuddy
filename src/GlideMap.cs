using System;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace HundoBuddy;

/// <summary>
/// The Seaglide's map and torch: each on its own button, and a map that can be read in a headset.
///
/// The game has one switch for "you want the map" and "the map can be shown here". It turns that off above water, aboard
/// and without a battery, so your choice was lost each time. Every Seaglide in the world also reads your buttons, whoever
/// holds it. And SubmersedVR has two of the game's buttons on A: "take" and the map, so every pickup switched the map.
/// A and the trigger also press the buttons on screens.
///
/// Here the wish is kept apart from whether it is possible, only the Seaglide in your own hand listens, and in VR it is
/// decided once a frame what a press is for: you point at something you can use, or you don't. One press never does two
/// things.
///
/// The torch is in GlideTorch, the map for VR in GlideMapView, GlideMapGround, GlideMapMarks and GlideMapLabels, and the
/// lamps for the battery in GlideGauge. On a monitor the map stays the game's own. It only keeps its ground for a minute
/// after you put the Seaglide away, puts new pieces in the right place at once, and costs nothing while it is off.
/// </summary>
internal static class GlideMap
{
    internal enum Opening { Button, Always, Raise }

    private const int MaxFailures = 5, Sizes = 3;
    private const float KeepFor = 60f;      // Seconds the game's own ground stays after the map was last seen.
    private const float SaveAfter = 3f;     // Seconds, because writing the settings takes a moment.

    // Can be changed while the game runs, to try things out.
    private static float _housingSpeed = 5f;                 // As fast as the game's map fades. The game has 1.
    private static float _housingGlow = 0.35f;               // In VR, where the white housing looks like a lamp. 0 to 1.
    private static float _gameMapFades = 1.2f;               // Seconds until the game's own map is gone from sight.

    private static readonly GlideButton Button = new();
    private static readonly GlideRaise Raised = new();
    // Each on its own: if the map keeps failing, the game's own takes over, and the buttons still work.
    private static readonly Feature View = new("GlideMapView", ShowView, GlideMapView.GiveUp);
    private static readonly Feature Placing = new("GlideMapPlace", PlaceView, GlideMapView.GiveUp);
    private static readonly Feature Marks = new("GlideMapMarks", GlideMapMarks.Tick, GlideMapMarks.GiveUp);
    private static readonly Feature MarksPlacing = new("GlideMapMarksPlace", GlideMapMarks.Late, GlideMapMarks.GiveUp);
    private static readonly Feature Gauge = new("GlideGauge", () => GlideGauge.Tick(_held), GlideGauge.GiveUp);
    private static readonly Feature GaugePlacing = new("GlideGaugePlace", () => GlideGauge.Late(_held), GlideGauge.GiveUp);

    private static ConfigEntry<bool> _triggerTakes, _clearMap, _mapOn;
    private static ConfigEntry<Opening> _opens;
    private static ConfigEntry<int> _size;

    private static Action<MiniWorld> _place; // MiniWorld.UpdatePosition()
    private static Pickupable _heldItem;
    private static Seaglide _held;
    private static VehicleInterface_MapController _map; // The part of it that has the map.
    private static MiniWorld _gameMap;
    private static float _gameMapUsed = -1000f, _lastUnderwater = -1000f, _saveAt;
    private static bool _wanted = true, _possible, _shown, _lateScheduled;
    private static int _sizeNow, _failures, _tickedAt = -100;
    private static string _gameText, _ourText; // The hint about the buttons, without and with what is added to it.

    /// <summary>
    /// In VR, the buttons are read right after the game has found what you point at, and the torch doesn't read the
    /// trigger itself. Not when that isn't set up or keeps failing.
    /// </summary>
    public static bool ReadsHand => Hooks.SubmersedVr && Works && Hooks.IsInstalled("GUIHand.OnUpdate");

    /// <summary>Whether this is still running. If it isn't, everything has to be as in the game.</summary>
    private static bool Works => _failures <= MaxFailures && Time.frameCount - _tickedAt < 5;

    /// <summary>Whether your map is open. With the clear map, the game's own is off all the time.</summary>
    /// <param name="gameMap">The game's own in the Seaglide you hold.</param>
    public static bool IsOpen(MiniWorld gameMap) => GlideMapRules.IsOpen(Works, _shown, gameMap && gameMap.active);

    public static void Bind(ConfigFile config)
    {
        _triggerTakes = config.Bind("Seaglide", "TriggerTakes", true,
            "In VR, the right trigger picks up what you point the Seaglide at. When you point at nothing, it is the torch.");
        _clearMap = config.Bind("Seaglide", "ClearMap", true,
            "In VR, show the Seaglide's map as a steady, clear model of the sea floor with you, your friends, the Cyclops, vehicles "
            + "and beacons on it. Turn off for the game's own map.");
        _opens = config.Bind("Seaglide", "MapOpens", Opening.Button,
            "What opens the Seaglide's map. Button: the map button (A in VR). Always: it is always open. "
            + "Raise: in VR, hold the Seaglide up in front of your face.");
        _mapOn = config.Bind("Seaglide", "MapOn", true,
            "Whether the map is switched on. The map button changes this, so you find the map as you left it.");
        _size = config.Bind("Seaglide", "MapSize", 2, new ConfigDescription(
            "How big the clear map is: 1, 2 or 3. In VR, hold A to change it.", new AcceptableValueRange<int>(1, Sizes)));
        GlideGauge.Bind(config);
    }

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "VehicleInterface_MapController", "Update", typeof(GlideMap), prefix: nameof(MapUpdate_Prefix));
        Hooks.Add(Hooks.Game, "MiniWorld", "ClearAllChunks", typeof(GlideMap), prefix: nameof(ClearGround_Prefix));
        Hooks.Add(Hooks.Game, "MiniWorld", "GetOrMakeChunk", typeof(GlideMap), postfix: nameof(NewGround_Postfix));
        GlideTorch.Register();
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "GUIHand", "OnUpdate", typeof(GlideMap), postfix: nameof(HandUpdate_Postfix));
            Hooks.Add(Hooks.Game, "Seaglide", "GetCustomUseText", typeof(GlideMap), postfix: nameof(UseText_Postfix));
        }
    }

    // ---------- Every frame ----------

    public static void Tick()
    {
        _tickedAt = Time.frameCount;
        if (!_lateScheduled)
        {
            _lateScheduled = true;
            _wanted = _mapOn.Value;
            _sizeNow = Mathf.Clamp(_size.Value, 1, Sizes) - 1;
            _mapOn.SettingChanged += (_, _) => _wanted = _mapOn.Value;
            _size.SettingChanged += (_, _) => _sizeNow = Mathf.Clamp(_size.Value, 1, Sizes) - 1;
            _place = AccessMethod();
            if (Hooks.SubmersedVr)
            {
                // Your head, hands and what is in them each move at their own time in a frame. This is after all of them.
                ManagedUpdate.Subscribe(ManagedUpdate.Queue.PreCanvasFirst, Late);
            }
        }
        LookInHand();
        GlideTorch.Tick(_held);
        float now = Time.unscaledTime;
        Player player = Player.main;
        if (player && player.IsUnderwater())
        {
            _lastUnderwater = now;
        }
        _possible = _held && player && GlideMapRules.CanShow(_held.HasEnergy(),
            player.currentSub || player.currentEscapePod, now - _lastUnderwater);
        _shown = _possible && Wanted(now);
        if (_saveAt > 0f && now >= _saveAt)
        {
            Save();
        }
        if (Hooks.SubmersedVr)
        {
            View.Tick();
            Marks.Tick();
            Gauge.Tick();
        }
    }

    private static Action<MiniWorld> AccessMethod()
    {
        MethodInfo method = AccessTools.DeclaredMethod(typeof(MiniWorld), "UpdatePosition", Type.EmptyTypes);
        return method == null ? null : (Action<MiniWorld>)Delegate.CreateDelegate(typeof(Action<MiniWorld>), method);
    }

    private static void LookInHand()
    {
        Pickupable item = Inventory.main ? Inventory.main.GetHeld() : null;
        if (ReferenceEquals(item, _heldItem) && (item || _held is null))
        {
            return;
        }
        _heldItem = item;
        _held = item ? item.GetComponent<Seaglide>() : null;
        _map = null; // It reports in by itself, in MapUpdate_Prefix.
        Raised.Lower();
        Button.Forget(); // Otherwise a press from before would switch the map as soon as you draw the Seaglide.
    }

    private static bool Wanted(float now)
    {
        Camera eyes = MainCamera.camera;
        if (_opens.Value != Opening.Raise || !Hooks.SubmersedVr || !eyes)
        {
            return _opens.Value == Opening.Always || _wanted;
        }
        Vector3 away = _held.transform.position - eyes.transform.position;
        return Raised.Update(now, away.magnitude, Vector3.Angle(eyes.transform.forward, away));
    }

    /// <summary>In VR, unless you want the game's own map or ours can't be shown.</summary>
    private static bool UsesClearMap => Hooks.SubmersedVr && _clearMap.Value && !GlideMapView.Broken;

    private static void ShowView()
    {
        bool on = _shown && UsesClearMap;
        if (!on)
        {
            GlideMapView.Closed();
        }
        GlideMapView.Tick(UsesClearMap ? _map : null, on, _sizeNow);
    }

    private static void Late()
    {
        Placing.Tick();
        MarksPlacing.Tick();
        GaugePlacing.Tick();
    }

    private static void PlaceView()
    {
        GlideMapView.Late(_held);
        if (!UsesClearMap && _gameMap && _gameMap.isActiveAndEnabled && _gameMap.materialInstance)
        {
            // The game has levelled its map before the hand moved. Once more now, or it trembles.
            _place?.Invoke(_gameMap);
        }
    }

    // ---------- Buttons ----------

    /// <summary>
    /// GUIHand.OnUpdate() finds what you point at and lets A take it. Right after that it is clear what a press is for.
    /// </summary>
    internal static void HandUpdate_Postfix(GUIHand __instance)
    {
        if (!_held || !ReadsHand)
        {
            return;
        }
        try
        {
            Player player = __instance.player;
            bool free = player && player.IsFreeToInteract() && AvatarInputHandler.main && AvatarInputHandler.main.IsEnabled()
                        && !player.GetPDA().isInUse;
            // Not from HelmInput. Aboard, it misses a pull that had to wait in case it became a fist (see FistTrigger).
            bool trigger = GameInput.GetButtonDown(GameInput.Button.RightHand);
            bool a = GameInput.GetButtonHeld(GameInput.Button.AltTool);
            bool pressed = (trigger || a) && free, onScreen = pressed && PointsAtScreen();
            IHandTarget target = pressed ? PointedAt(__instance) : null;
            if (trigger)
            {
                // A cuddlefish is told to stay or to follow with the trigger, and looks for that itself.
                Trigger(__instance, _triggerTakes.Value && IsForTaking(target), onScreen || target is CuteFishHandTarget);
            }
            bool mayStart = free && _possible && target == null && !onScreen;
            GlideButton.Step step = Button.Update(Time.unscaledTime, a, mayStart, free && _possible);
            if (step == GlideButton.Step.Long)
            {
                NextSize();
            }
            else if (step == GlideButton.Step.Short && _opens.Value == Opening.Button)
            {
                Switch(!_wanted);
                Haptics.Buzz(Haptics.Hand.Right, 0.03f, 90f, 0.25f);
            }
        }
        catch (Exception e)
        {
            Failed("reading its buttons", e);
        }
    }

    /// <param name="canTake">Whether you point at something you can take.</param>
    /// <param name="answers">Whether what you point at reacts to the trigger by itself.</param>
    private static void Trigger(GUIHand hand, bool canTake, bool answers)
    {
        switch (GlideMapRules.Trigger(canTake, GameInput.GetButtonDown(GameInput.Button.LeftHand), answers))
        {
            case GlideMapRules.TriggerDoes.Take:
                GUIHand.Send(hand.GetActiveTarget(), HandTargetEventType.Click, hand);
                break;
            case GlideMapRules.TriggerDoes.Torch:
                GlideTorch.Press(_held);
                break;
        }
    }

    /// <summary>
    /// What A does something with, or null. The game also has a target when you point at a coral that only a knife can use,
    /// or at something that can't be picked up right now. Something A has just taken can't be picked up either, but still
    /// counts: that is what the press was for. It is told by being switched off, as everything in your bag is. What a
    /// friend holds stays switched on.
    /// </summary>
    internal static IHandTarget PointedAt(GUIHand hand)
    {
        GameObject target = hand.GetActiveTarget();
        IHandTarget use = target ? target.GetComponent<IHandTarget>() : null;
        return use is Pickupable item && !GlideMapRules.IsForA(item.isPickupable, !item.gameObject.activeSelf) ? null : use;
    }

    /// <summary>
    /// Whether the laser is on a button of a screen. A and the trigger press that as well, at the end of the frame. This
    /// goes by the same rules as FPSInputModule.ProcessMousePress(...).
    /// </summary>
    internal static bool PointsAtScreen()
    {
        FPSInputModule laser = FPSInputModule.current;
        if (!laser)
        {
            return false;
        }
        laser.GetPointerDataFromInputModule(out PointerEventData pointer); // What it returns only says whether that is new.
        GameObject part = pointer.pointerCurrentRaycast.gameObject;
        if (!part)
        {
            return false;
        }
        uGUI_InputGroup menu = part.GetComponentInParent<uGUI_InputGroup>();
        return menu ? menu.IsAcceptedToOpenWithButton(PointerEventData.InputButton.Left)
            : ExecuteEvents.GetEventHandler<IPointerDownHandler>(part)
              || ExecuteEvents.GetEventHandler<IPointerClickHandler>(part);
    }

    /// <summary>
    /// Things you collect. Not hatches or vehicles: you would board the ship while you only wanted light in front of it.
    /// </summary>
    private static bool IsForTaking(IHandTarget target) =>
        target is Pickupable || target is BreakableResource || (target is PickPrefab plant && !plant.GetPickedState());

    private static void Switch(bool on)
    {
        _wanted = on;
        _saveAt = Time.unscaledTime + SaveAfter;
    }

    /// <summary>Holding A: the next size. On a map that is off, it is switched on first.</summary>
    private static void NextSize()
    {
        if (!_shown)
        {
            if (_opens.Value != Opening.Button)
            {
                return;
            }
            Switch(true);
        }
        else if (UsesClearMap)
        {
            _sizeNow = (_sizeNow + 1) % Sizes;
            _saveAt = Time.unscaledTime + SaveAfter;
        }
        else
        {
            return;
        }
        Haptics.Buzz(Haptics.Hand.Right, 0.06f, 60f, 0.4f);
    }

    private static void Save()
    {
        _saveAt = 0f;
        _mapOn.Value = _wanted;
        _size.Value = _sizeNow + 1;
    }

    // ---------- The game's own map ----------

    /// <summary>
    /// VehicleInterface_MapController.Update() runs for every Seaglide that is switched on, also for one on the sea floor
    /// and for the copy in a friend's hand. It reads the map button and switches the map, a glow, a dot and the light of
    /// the housing. This does the same, but only for the one in your hand, and at one speed for all of it.
    ///
    /// A friend's copy is left to GlideFriends, which also keeps the game's own code from running. Both prefixes always
    /// run, whatever the first one returns, so one has to step back, or they undo each other's work in every frame.
    /// </summary>
    internal static bool MapUpdate_Prefix(VehicleInterface_MapController __instance, MiniWorld ___miniWorld,
        Renderer ___seaglideIllumRenderer, MaterialPropertyBlock ___seaglideIllumPropertyBlock)
    {
        if (!___miniWorld || GlideFriends.ShowsMapOf(__instance.seaglide))
        {
            return true;
        }
        if (!Works)
        {
            Show(___miniWorld.gameObject, true); // The game expects it to be switched on, and only fades it.
            return true;
        }
        try
        {
            bool mine = _held && ReferenceEquals(__instance.seaglide, _held);
            if (mine)
            {
                _map = __instance;
                _gameMap = ___miniWorld;
                if (!ReadsHand && _possible && _opens.Value != Opening.Always && AvatarInputHandler.main.IsEnabled()
                    && GameInput.GetButtonDown(GameInput.Button.AltTool))
                {
                    Switch(!_wanted);
                }
            }
            bool shown = mine && _shown, gameMap = shown && !UsesClearMap;
            ShowGameMap(___miniWorld, gameMap, mine && !UsesClearMap);
            Show(__instance.playerDot, gameMap);
            Show(__instance.lightVfx, gameMap);

            ___seaglideIllumRenderer.GetPropertyBlock(___seaglideIllumPropertyBlock, 1);
            Color glow = !shown ? Color.black : Hooks.SubmersedVr ? Color.white * _housingGlow : Color.white;
            ___seaglideIllumPropertyBlock.SetColor(ShaderPropertyID._GlowColor, Color.Lerp(
                ___seaglideIllumPropertyBlock.GetColor(ShaderPropertyID._GlowColor), glow, Time.deltaTime * _housingSpeed));
            ___seaglideIllumRenderer.SetPropertyBlock(___seaglideIllumPropertyBlock, 1);
            return false;
        }
        catch (Exception e)
        {
            Failed("switching its map", e);
            return true;
        }
    }

    /// <summary>
    /// Off, the game only fades its map to invisible, and goes on loading, moving and drawing it. So it is switched off
    /// completely once it has faded.
    /// </summary>
    private static void ShowGameMap(MiniWorld map, bool on, bool fades)
    {
        map.active = on;
        if (on)
        {
            _gameMapUsed = Time.unscaledTime;
        }
        bool drawn = on || (fades && Time.unscaledTime - _gameMapUsed < _gameMapFades);
        Show(map.gameObject, drawn);
    }

    private static void Show(GameObject thing, bool shown)
    {
        if (thing.activeSelf != shown)
        {
            thing.SetActive(shown);
        }
    }

    /// <summary>
    /// MiniWorld.ClearAllChunks() throws all ground away, as soon as the Seaglide is put away or its map is off. The next
    /// time it came back piece by piece. Now the ground of yours stays for a minute.
    /// </summary>
    internal static bool ClearGround_Prefix(MiniWorld __instance) =>
        !Works || !ReferenceEquals(__instance, _gameMap) || Time.unscaledTime - _gameMapUsed > KeepFor;

    /// <summary>MiniWorld.GetOrMakeChunk(...) shows a new piece of ground before it is put in its place.</summary>
    internal static void NewGround_Postfix(MiniWorld __instance)
    {
        try
        {
            if (ReferenceEquals(__instance, _gameMap) && Works)
            {
                _place?.Invoke(__instance);
            }
        }
        catch (Exception e)
        {
            Failed("placing its ground", e);
        }
    }

    /// <summary>Seaglide.GetCustomUseText() names the two buttons. This adds what holding the second one does.</summary>
    internal static void UseText_Postfix(ref string __result)
    {
        if (!ReadsHand || !UsesClearMap || string.IsNullOrEmpty(__result))
        {
            return;
        }
        if (!ReferenceEquals(__result, _gameText)) // The game keeps it until a button is changed.
        {
            _gameText = __result;
            _ourText = __result + ", hold for its size";
        }
        __result = _ourText;
    }

    private static void Failed(string what, Exception e)
    {
        Plugin.LogOnce("glide-map-" + what, $"Seaglide: {what} failed. It is left to the game if this keeps happening. {e}");
        _failures++;
    }

    /// <summary>The session has ended.</summary>
    public static void Reset()
    {
        if (_saveAt > 0f)
        {
            Save();
        }
        GlideMapMarks.Reset();
        GlideMapView.Reset();
        GlideGauge.Reset();
        GlideTorch.Reset();
        Raised.Lower();
        _heldItem = null;
        _held = null;
        _map = null;
        _gameMap = null;
        _possible = _shown = false;
        _gameMapUsed = _lastUnderwater = -1000f;
    }
}
