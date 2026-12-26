using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Real blades: in VR a swing of the knife through something is a cut. The trigger still works.
///
/// The game looks two metres ahead along the pointer when the trigger is pulled, wherever the blade is. Here the path
/// of the blade from one frame to the next is what cuts. It is measured in the room you play in, so swimming or riding
/// along with a knife held out cuts nothing. The cut itself is the game's own: it only gets told what was hit. So
/// damage, what you gain and what Nitrox tells your friend are the same as with the trigger.
///
/// An arm swings without looking, so a swing is more careful than the trigger. It never cuts friends, a cuddlefish or
/// another tame animal, anything planted, built or aboard, or vehicles.
/// </summary>
internal static class BladeSwing
{
    private const int EverythingButOne = -2097153; // The layers the game's own knife looks at.
    private const int PlacesOnBlade = 3;

    // Metres per second. A hand that points or waves stays below the first, and a turn of the wrist below the second.
    private static float _fastTip = 2.6f, _fastHand = 0.9f;
    private static float _sameMove = 0.4f; // Seconds. A trigger pulled in a swing belongs to that swing.

    private static readonly HookGuard Guard = new("cutting with a swing of the knife");
    private static readonly RaycastHit[] Hits = new RaycastHit[16];
    private static readonly Vector3[] Before = new Vector3[PlacesOnBlade], Now = new Vector3[PlacesOnBlade];
    private static readonly PaceMeter Tip = new(), Hand = new();
    private static readonly SwingGate Gate = new();
    private static ConfigEntry<bool> _on;
    private static bool _transpiled, _hasBefore;
    private static Knife _knife;

    // What a swing hit, while the game's own code handles it.
    private static bool _cutting;
    private static GameObject _hit;
    private static Vector3 _hitAt;

    public static void Bind(ConfigFile config) => _on = config.Bind("Tools", "SwingToCut", true,
        "VR: a real swing of the knife or heat blade through something cuts it, once per swing. The trigger still works.");

    /// <summary>Only with SubmersedVR.</summary>
    public static void Register() =>
        Hooks.Add(Hooks.Game, "Knife", "OnToolUseAnim", typeof(BladeSwing), prefix: nameof(Use_Prefix), transpiler: nameof(Use_Transpiler));

    // Transpiler on Knife.OnToolUseAnim. Its one look at what is ahead goes through Look below.
    public static IEnumerable<CodeInstruction> Use_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var look = AccessTools.Method(typeof(UWE.Utils), nameof(UWE.Utils.TraceFPSTargetPosition),
            new[] { typeof(GameObject), typeof(float), typeof(GameObject).MakeByRefType(), typeof(Vector3).MakeByRefType(), typeof(bool) });
        List<CodeInstruction> found = look == null ? new List<CodeInstruction>() : code.FindAll(c => c.Calls(look));
        if (found.Count != 1)
        {
            Plugin.Log.LogWarning("The knife works in another way in this version of the game, so only the trigger cuts.");
            return code;
        }
        found[0].opcode = OpCodes.Call;
        found[0].operand = AccessTools.Method(typeof(BladeSwing), nameof(Look));
        _transpiled = true;
        return code;
    }

    /// <summary>In place of the game's look ahead: what the blade went through, or else what the game finds.</summary>
    public static bool Look(GameObject ignore, float reach, ref GameObject closest, ref Vector3 position, bool triggers)
    {
        if (!_cutting)
        {
            return UWE.Utils.TraceFPSTargetPosition(ignore, reach, ref closest, ref position, triggers);
        }
        closest = _hit;
        position = _hitAt;
        return true;
    }

    // Prefix on Knife.OnToolUseAnim. Whoever pulls the trigger while swinging wants one cut.
    public static bool Use_Prefix()
    {
        if (_cutting || !_on.Value || !Guard.On)
        {
            return true;
        }
        float now = Time.unscaledTime;
        if (Gate.JustCut(now, _sameMove))
        {
            return false;
        }
        Gate.UsedTrigger(now);
        return true;
    }

    /// <summary>Called every frame, only with SubmersedVR.</summary>
    public static void Tick()
    {
        Knife knife = _on.Value && _transpiled && Guard.On ? InHand() : null;
        Transform room = HelmWheelHands.Room;
        if (!knife || !BladeLine.TryOwn(knife, room, out Vector3 guard, out Vector3 tip, out Vector3 wrist))
        {
            Rest();
            return;
        }
        if (!ReferenceEquals(knife, _knife))
        {
            Rest();
            _knife = knife;
        }
        float now = Time.unscaledTime;
        if (GameInput.GetButtonDown(GameInput.Button.RightHand))
        {
            Gate.Pulled(now);
        }
        Vector3 tipPace = Tip.Add(now, tip);
        float handPace = Hand.Add(now, wrist).magnitude;
        for (int i = 0; i < PlacesOnBlade; i++)
        {
            Now[i] = Vector3.Lerp(guard, tip, i / (PlacesOnBlade - 1f));
        }
        if (Gate.Cuts(now, tipPace, handPace, _fastTip, _fastHand) && _hasBefore && !IsAboard(Player.main)
            && Through(room, out GameObject thing, out Vector3 at))
        {
            Gate.Cut(now, tipPace);
            Cut(knife, thing, at);
        }
        Array.Copy(Now, Before, PlacesOnBlade);
        _hasBefore = true;
    }

    /// <summary>The knife in your hand while you are free to use it, or null.</summary>
    internal static Knife InHand()
    {
        Player player = Player.main;
        if (!player || !Inventory.main || WaitScreen.IsWaiting || !HelmControls.HandsFree() || !player.IsFreeToInteract()
            || player.GetMode() != Player.Mode.Normal || (player.GetPDA() && player.GetPDA().isInUse))
        {
            return null;
        }
        return Inventory.main.GetHeldTool() as Knife;
    }

    // Nothing aboard is there to be cut, and an arm reaches through a window.
    private static bool IsAboard(Player player) => player.currentSub || player.currentEscapePod;

    /// <summary>What the blade went through since the last frame: the first thing on its way that may be cut.</summary>
    private static bool Through(Transform room, out GameObject thing, out Vector3 at)
    {
        thing = null;
        at = default;
        float nearest = float.MaxValue;
        for (int i = 0; i < PlacesOnBlade; i++)
        {
            Along(room.TransformPoint(Before[i]), room.TransformPoint(Now[i]), ref nearest, ref thing, ref at);
        }
        if (!thing) // Something thin can be between those places.
        {
            Along(room.TransformPoint(Now[0]), room.TransformPoint(Now[PlacesOnBlade - 1]), ref nearest, ref thing, ref at);
        }
        return thing;
    }

    private static void Along(Vector3 from, Vector3 to, ref float nearest, ref GameObject thing, ref Vector3 at)
    {
        Vector3 way = to - from;
        float length = way.magnitude;
        if (length < 0.001f)
        {
            return;
        }
        int count = Physics.RaycastNonAlloc(from, way / length, Hits, length, EverythingButOne, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = Hits[i];
            if (hit.distance < nearest && MayCut(hit.collider))
            {
                nearest = hit.distance;
                thing = hit.collider.gameObject;
                at = hit.point;
            }
        }
    }

    private static bool MayCut(Collider part)
    {
        if (part.isTrigger && part.gameObject.layer != LayerID.Useable) // As the game's own knife.
        {
            return false;
        }
        LiveMixin life = part.gameObject.FindAncestor<LiveMixin>();
        if (!life || !life.knifeable || life.weldable || !life.IsAlive() || life.GetComponent<CuteFish>()
            || (life.TryGetComponent(out Creature creature) && creature.IsFriendlyTo(Player.main.gameObject)))
        {
            return false;
        }
        for (Transform above = life.transform; above; above = above.parent)
        {
            if (IsOffLimits(above.gameObject))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Nothing that belongs to one of these is cut by accident: people, ships and what somebody built or planted.</summary>
    private static bool IsOffLimits(GameObject owner) =>
        owner.GetComponent<Player>() || owner.GetComponent<SubRoot>() || owner.GetComponent<EscapePod>() || owner.GetComponent<Vehicle>()
        || owner.GetComponent<Constructable>() || owner.GetComponent<Planter>() || owner.GetComponent<GrownPlant>()
        || owner.GetComponent<StorageContainer>() || NitroxBridge.IsFriend(owner);

    private static void Cut(Knife knife, GameObject thing, Vector3 at)
    {
        _hit = thing;
        _hitAt = at;
        _cutting = true;
        try
        {
            knife.OnToolUseAnim(Player.main.guiHand);
            Haptics.Buzz(Haptics.Hand.Right, 0.09f, 90f, 0.9f);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
        finally
        {
            _cutting = false;
            _hit = null;
        }
    }

    private static void Rest()
    {
        if (_hasBefore || _knife is not null)
        {
            _hasBefore = false;
            _knife = null;
            Tip.Clear();
            Hand.Clear();
        }
    }

    public static void Reset()
    {
        Rest();
        Gate.Clear();
    }
}
