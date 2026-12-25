using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Your hands are the Prawn Suit's hands.
///
/// The game turns both steel arms with the camera's pitch and the suit's heading, and SubmersedVR lets everything they do
/// aim with the right hand. So the left arm drilled where the right hand pointed, and on screen the arms followed your head.
///
/// Now each arm turns to what the hand on its side points at, and drills, punches, grabs and grapples there. Nitrox
/// already sends where both arms point, so a friend sees it too, with or without HundoBuddy.
///
/// A hand SteamVR can't see leaves its arm to the game, as before.
/// </summary>
internal static class PrawnArms
{
    private sealed class Arm
    {
        public readonly bool Left;
        public Vector3 Aim;           // From the shoulder, in the suit's own directions.
        public float Reach;           // From your hand to what it points at.
        public bool Follows;          // Whether your hand turns it.
        public GameObject Target;     // What it would grab or drill.

        public Arm(bool left) => Left = left;
    }

    private const float Grabs = 6f;        // The game's own number, in metres.
    private const float TargetAway = 100f; // Where the game puts the points the arms turn to. Nitrox sends those.

    private static readonly HookGuard Guard = new("the arms of the Prawn Suit");
    private static readonly Arm LeftArm = new(true), RightArm = new(false);
    private static readonly RaycastHit[] Hits = new RaycastHit[32];

    private static AccessTools.FieldRef<Exosuit, GameObject> _activeTarget;
    private static Exosuit _suit; // The one whose arms your hands turn.
    private static int _looked = -100;

    public static bool On => Guard.On && VehiclesInHand.HandsAreArms.Value;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Exosuit", "Update", typeof(PrawnArms), postfix: nameof(Update_Postfix));
        Hooks.Add(Hooks.Game, "Exosuit", "UpdateActiveTarget", typeof(PrawnArms), prefix: nameof(UpdateActiveTarget_Prefix));
        foreach (string arm in new[] { "ExosuitDrillArm", "ExosuitClawArm" })
        {
            Hooks.Add(Hooks.Game, arm, "OnHit", typeof(PrawnArms), prefix: nameof(OnHit_Prefix), finalizer: nameof(Aimed_Finalizer));
        }
        Hooks.Add(Hooks.Game, "ExosuitGrapplingArm", "OnHit", typeof(PrawnArms),
            prefix: nameof(OnHit_Prefix), finalizer: nameof(Aimed_Finalizer), transpiler: nameof(Hook_Transpiler));
        foreach (string method in new[] { "TryUse", "OnPickup" })
        {
            Hooks.Add(Hooks.Game, "ExosuitClawArm", method, typeof(PrawnArms), prefix: nameof(Grab_Prefix), finalizer: nameof(Grab_Finalizer));
        }
        foreach (string method in new[] { "UpdateActive", "OnShoot", "Update" })
        {
            Hooks.Add(Hooks.Game, "PropulsionCannon", method, typeof(PrawnArms), prefix: nameof(Cannon_Prefix), finalizer: nameof(Aimed_Finalizer));
        }
    }

    /// <summary>Whether you are the one in this suit.</summary>
    internal static bool Drives(Exosuit suit) =>
        suit && Player.main && ReferenceEquals(Player.main.currentMountedVehicle, suit) && suit.GetPilotingMode();

    /// <summary>Whether this arm of a suit you drive is one your left hand turns.</summary>
    public static bool IsLeftHand(Exosuit suit, object arm) =>
        On && Drives(suit) && ReferenceEquals(suit.GetArm(0), arm) && HandAim.Pointer(left: true);

    // ---------- Turning the arms ----------

    // Runs after the game has turned both arms its own way.
    public static void Update_Postfix(Exosuit __instance, bool ___ignoreInput)
    {
        if (!Player.main || !ReferenceEquals(Player.main.currentMountedVehicle, __instance))
        {
            return;
        }
        CockpitSeat.SayAgain();
        if (!On)
        {
            return;
        }
        try
        {
            if (!__instance.GetPilotingMode() || __instance.docked)
            {
                LetGo();
                return;
            }
            // As in the game: with the PDA open the arms stay where they are.
            if (___ignoreInput || !AvatarInputHandler.main.IsEnabled())
            {
                return;
            }
            _suit = __instance;
            Turn(__instance, LeftArm, __instance.leftArmAttach, __instance.aimTargetLeft);
            Turn(__instance, RightArm, __instance.rightArmAttach, __instance.aimTargetRight);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void Turn(Exosuit suit, Arm arm, Transform shoulder, Transform target)
    {
        Transform pointer = HandAim.Pointer(arm.Left);
        if (!pointer)
        {
            arm.Follows = false;
            return;
        }
        Quaternion body = suit.transform.rotation, toBody = Quaternion.Inverse(body);
        if (!arm.Follows)
        {
            arm.Follows = true;
            arm.Aim = PrawnReach.Straightened(toBody * (target.position - shoulder.position));
            arm.Reach = PrawnReach.Far;
        }
        // Your hands only catch up with a step of the suit at the end of the frame.
        if (Time.frameCount != VehicleTurns.StepFrame)
        {
            if ((Time.frameCount & 1) == (arm.Left ? 0 : 1)) // One look per frame is enough for both.
            {
                arm.Reach = Look(suit.transform, pointer);
            }
            Vector3 there = pointer.position + pointer.forward * arm.Reach;
            arm.Aim = PrawnReach.Follow(arm.Aim, PrawnReach.Within(toBody * (there - shoulder.position), arm.Left), Time.deltaTime);
        }
        target.position = shoulder.position + body * arm.Aim * TargetAway;
    }

    /// <summary>How far away the thing is that your hand points at. The suit itself is in the way of nothing.</summary>
    private static float Look(Transform suit, Transform pointer)
    {
        int solid = ~((1 << LayerID.Trigger) | (1 << LayerID.OnlyVehicle) | (1 << LayerID.Player));
        int count = Physics.RaycastNonAlloc(pointer.position, pointer.forward, Hits, PrawnReach.Far, solid, QueryTriggerInteraction.Ignore);
        float nearest = PrawnReach.Far;
        for (int i = 0; i < count; i++)
        {
            if (Hits[i].distance < nearest && !Hits[i].collider.transform.IsChildOf(suit))
            {
                nearest = Hits[i].distance;
            }
        }
        return Mathf.Max(nearest, PrawnReach.Near);
    }

    /// <summary>The game only levels the arms of an empty suit, so one that pointed sideways would stay like that.</summary>
    private static void LetGo()
    {
        if (_suit)
        {
            Vector3 ahead = _suit.transform.forward * TargetAway;
            _suit.aimTargetLeft.position = _suit.leftArmAttach.position + ahead;
            _suit.aimTargetRight.position = _suit.rightArmAttach.position + ahead;
        }
        Reset();
    }

    public static void Tick()
    {
        if (!ReferenceEquals(_suit, null) && (!On || !Drives(_suit)))
        {
            LetGo();
        }
    }

    public static void Reset()
    {
        _suit = null;
        LeftArm.Follows = RightArm.Follows = false;
        LeftArm.Target = RightArm.Target = null;
    }

    // ---------- What the arms do ----------

    // In the place of Exosuit.UpdateActiveTarget(), which looks for one thing for both arms. Each arm has its own now,
    // and the text on your hand is about the right one's first.
    public static bool UpdateActiveTarget_Prefix(Exosuit __instance, ref GameObject ___activeTarget)
    {
        if (!On || !Drives(__instance))
        {
            return true;
        }
        try
        {
            if (!HandAim.Pointer(left: true))
            {
                return true;
            }
            RightArm.Target = TargetOf(__instance, __instance.GetArm(1), left: false);
            LeftArm.Target = TargetOf(__instance, __instance.GetArm(0), left: true);
            _looked = Time.frameCount;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
        ___activeTarget = RightArm.Target ? RightArm.Target : LeftArm.Target;
        if (___activeTarget)
        {
            GUIHand.Send(___activeTarget, HandTargetEventType.Hover, Player.main.guiHand);
        }
        return false;
    }

    private static GameObject TargetOf(Exosuit suit, IExosuitArm arm, bool left)
    {
        if (arm == null || arm is ExosuitTorpedoArm || arm is ExosuitGrapplingArm) // Those never want one.
        {
            return null;
        }
        GameObject thing;
        MonoBehaviour right = left ? HandAim.UseLeft() : null;
        try
        {
            Targeting.GetTarget(suit.gameObject, Grabs, out thing, out _);
        }
        finally
        {
            HandAim.Restore(right);
        }
        if (!thing)
        {
            return null;
        }
        GameObject whole = UWE.Utils.GetEntityRoot(thing);
        return arm.GetInteractableRoot(whole ? whole : thing);
    }

    /// <summary>What the suit wanted to grab before a claw asked for its own. Nothing when Suit is null.</summary>
    internal struct Wanted
    {
        public Exosuit Suit;
        public GameObject Target;
    }

    // Around ExosuitClawArm.TryUse(out cooldown), which decides between a grab and a punch, and OnPickup(), which takes
    // the thing. Both ask the suit, and Nitrox does as well, inside them. So the suit answers for this claw meanwhile.
    public static void Grab_Prefix(ExosuitClawArm __instance, Exosuit ___exosuit, out Wanted __state)
    {
        __state = default;
        if (!On || Time.frameCount - _looked > 1 || !Drives(___exosuit))
        {
            return;
        }
        try
        {
            _activeTarget ??= AccessTools.FieldRefAccess<Exosuit, GameObject>("activeTarget");
            ref GameObject target = ref _activeTarget(___exosuit);
            __state = new Wanted { Suit = ___exosuit, Target = target };
            target = (ReferenceEquals(___exosuit.GetArm(0), __instance) ? LeftArm : RightArm).Target;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    public static void Grab_Finalizer(Wanted __state)
    {
        if (!ReferenceEquals(__state.Suit, null))
        {
            _activeTarget(__state.Suit) = __state.Target;
        }
    }

    // Around OnHit() of the drill, the claw and the hook: the moment the arm hits something, or lets the hook fly.
    public static void OnHit_Prefix(MonoBehaviour __instance, Exosuit ___exosuit, out MonoBehaviour __state) =>
        __state = Aim(___exosuit, __instance);

    // Around the parts of the propulsion cannon that aim. The one you hold in your hand is the same class.
    public static void Cannon_Prefix(PropulsionCannon __instance, out MonoBehaviour __state)
    {
        var suit = Player.main ? Player.main.currentMountedVehicle as Exosuit : null;
        __state = suit && suit.GetArm(0) is ExosuitPropulsionArm arm && ReferenceEquals(arm.propulsionCannon, __instance)
            ? Aim(suit, arm) : null;
    }

    private static MonoBehaviour Aim(Exosuit suit, object arm)
    {
        try
        {
            return IsLeftHand(suit, arm) ? HandAim.UseLeft() : null;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return null;
        }
    }

    // A finalizer also runs when something in between fails, so the right hand always gets its aim back.
    public static void Aimed_Finalizer(MonoBehaviour __state) => HandAim.Restore(__state);

    // ---------- The hook in open water ----------

    /// <summary>
    /// When the hook has nothing to fly to, the game sends it to a point ahead of the camera, which is your head. This
    /// asks the hand instead, like SubmersedVR does everywhere else.
    /// </summary>
    public static IEnumerable<CodeInstruction> Hook_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo head = AccessTools.PropertyGetter(typeof(MainCamera), nameof(MainCamera.camera));
        List<CodeInstruction> asks = code.FindAll(i => i.opcode == OpCodes.Call && Equals(i.operand, head));
        if (asks.Count == 2)
        {
            foreach (CodeInstruction ask in asks)
            {
                ask.operand = AccessTools.Method(typeof(PrawnArms), nameof(HookCamera));
            }
        }
        else
        {
            Plugin.LogOnce("prawn-hook", "This game version shoots the Prawn Suit's hook in another way, so in open water it still follows your head.");
        }
        return code;
    }

    /// <summary>In the place of MainCamera.camera.</summary>
    internal static Camera HookCamera()
    {
        Camera hand = HandAim.Current();
        return hand ? hand : MainCamera.camera;
    }
}

/// <summary>How the Prawn Suit's arms follow a hand. Directions are the suit's own: x to its right, y up, z ahead.</summary>
internal static class PrawnReach
{
    internal const float Near = 3f, Far = 25f;                        // Metres from your hand.
    internal const float Outward = 60f, Inward = 30f, UpDown = 55f;   // Degrees an arm turns from straight ahead.
    private const float Speed = 12f;                                  // Per second. Below the game's own 15: steel is heavy.

    /// <summary>The direction an arm turns to for something in this direction, as far as its joints allow.</summary>
    internal static Vector3 Within(Vector3 to, bool left)
    {
        float along = Mathf.Sqrt(to.x * to.x + to.z * to.z);
        if (along + Mathf.Abs(to.y) < 0.001f)
        {
            return Vector3.forward;
        }
        float side = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg; // To the right of straight ahead.
        side = left ? Mathf.Clamp(side, -Outward, Inward) : Mathf.Clamp(side, -Inward, Outward);
        float up = Mathf.Clamp(Mathf.Atan2(to.y, along) * Mathf.Rad2Deg, -UpDown, UpDown);
        side *= Mathf.Deg2Rad;
        up *= Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(side) * Mathf.Cos(up), Mathf.Sin(up), Mathf.Cos(side) * Mathf.Cos(up));
    }

    /// <summary>One frame closer to where the arm should point.</summary>
    internal static Vector3 Follow(Vector3 aim, Vector3 wanted, float seconds) =>
        Straightened(Vector3.Lerp(aim, wanted, 1f - (float)Math.Exp(-Speed * seconds)));

    /// <summary>The same direction with length one. Straight ahead when there is none.</summary>
    internal static Vector3 Straightened(Vector3 direction)
    {
        float length = direction.magnitude;
        return length > 0.001f ? direction / length : Vector3.forward;
    }
}
