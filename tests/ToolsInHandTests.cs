using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

internal static class ToolsInHandTests
{
    public static void Run()
    {
        Wheel();
        Aiming();
        Rewrites();
        Swings();
    }

    private static void Wheel()
    {
        ToolWheel.Choice Let(int slot, bool pda = false, bool item = false, int held = 2, bool empties = false) =>
            ToolWheel.Decide(slot, pda, item, held, empties);

        Check("wheel: letting go over a slot draws that tool, once", Let(0) == ToolWheel.Choice.Draw && Let(4) == ToolWheel.Choice.Draw);
        Check("wheel: the tool you have stays in your hand when you choose it again", Let(2) == ToolWheel.Choice.Nothing);
        Check("wheel: letting go in the middle keeps the tool", Let(ToolWheel.Middle) == ToolWheel.Choice.Nothing
              && Let(ToolWheel.Middle, held: -1) == ToolWheel.Choice.Nothing);
        Check("wheel: or empties the hand, if you want that", Let(ToolWheel.Middle, empties: true) == ToolWheel.Choice.PutAway);
        Check("wheel: with an item in the PDA it is put on the slot", Let(0, pda: true, item: true) == ToolWheel.Choice.Bind
              && Let(2, pda: true, item: true) == ToolWheel.Choice.Bind);
        Check("wheel: in the PDA nothing else happens", Let(0, pda: true) == ToolWheel.Choice.Nothing
              && Let(ToolWheel.Middle, pda: true, item: true, empties: true) == ToolWheel.Choice.Nothing);
    }

    private static void Aiming()
    {
        Check("aim: without a wall a thing starts at the hand", ToolAim.Room(0.6f, float.PositiveInfinity) == 0.6f);
        Check("aim: with the hand in a wall it starts in front of that", Near(ToolAim.Room(0.6f, 0.5f), 0.35f));
        Check("aim: with your face at a wall it doesn't start behind you", ToolAim.Room(0.6f, 0.05f) == 0f);
        Check("aim: a push on a monitor stays as it is", Near(ToolAim.StepCorrection(0.02f), 1f));
        Check("aim: a push does as much at 90 and 120 frames", Near(ToolAim.StepCorrection(1f / 90f) / 90f, 0.02f)
              && Near(ToolAim.StepCorrection(1f / 120f) / 120f, 0.02f));
        Check("aim: a paused game can't make a push endless", ToolAim.StepCorrection(0f) == 1f && ToolAim.StepCorrection(0.002f) == 4f);
    }

    /// <summary>What each of the game's methods asks and does after the rewrite.</summary>
    private static void Rewrites()
    {
        Rewritten("PropulsionCannon", "TraceForGrabTarget", views: 2);
        Rewritten("PropulsionCannon", "ValidateNewObject", views: 1);
        Rewritten("Flare", "Throw", drops: 1);
        Rewritten("Flare", "OnDrop", views: 1, pushes: 1);
        Rewritten("Floater", "OnToolUseAnim", views: 3, drops: 1);
        Rewritten("DropTool", "OnToolUseAnim", views: 1, drops: 1);
        Rewritten("DropTool", "GetDropPosition", views: 4);
        Rewritten("DiveReel", "CreateNewNode", views: 2, pushes: 1);
        Rewritten("DeployableStorage", "Throw", views: 1, drops: 1);
        Rewritten("FireExtinguisher", "Update", views: 1, view: nameof(ToolAim.ExtinguisherView), rewrite: ToolAim.Extinguisher_Transpiler);
        Check("throw: the flare's own countdown and flags were found", ToolThrow.Resolve());
    }

    private static void Rewritten(string type, string method, int views = 0, int drops = 0, int pushes = 0, string view = nameof(ToolAim.View),
        Func<IEnumerable<CodeInstruction>, IEnumerable<CodeInstruction>> rewrite = null)
    {
        MethodInfo target = AccessTools.Method(typeof(Player).Assembly.GetType(type), method);
        List<CodeInstruction> after = (rewrite ?? ToolAim.Hand_Transpiler)(PatchProcessor.GetOriginalInstructions(target)).ToList();
        int Calls(string name) => after.Count(c => c.Calls(AccessTools.Method(typeof(ToolAim), name)));
        int cameras = after.Count(c => c.Calls(AccessTools.PropertyGetter(typeof(MainCamera), nameof(MainCamera.camera)))
                                       || c.LoadsField(AccessTools.Field(typeof(MainCameraControl), nameof(MainCameraControl.main))));
        string found = $"{Calls(view)} views, {Calls(nameof(ToolAim.Drop))} drops, {Calls(nameof(ToolAim.Push))} pushes, {cameras} cameras left";
        Check($"aim: {type}.{method} asks the hand",
            Calls(view) == views && Calls(nameof(ToolAim.Drop)) == drops && Calls(nameof(ToolAim.Push)) == pushes && cameras == 0, found);
    }

    private static void Swings()
    {
        const float Frame = 1f / 90f;
        var still = new SwingTrail();
        Check("swing: nothing measured is no swing", still.Fastest(1f) == Vector3.zero);
        for (int i = 0; i < 40; i++)
        {
            still.Add(i * Frame, new Vector3(0.001f * (i % 2), 1f, 0f));
        }
        Check("swing: a hand that trembles isn't swinging", still.Fastest(39 * Frame).magnitude < 0.05f, still.Fastest(39 * Frame).ToString());

        Vector3 steady = Swing(30, i => new Vector3(0f, 0f, 3f * i * Frame)).Fastest(29 * Frame);
        Check("swing: a steady swing gives its speed and direction", (steady - new Vector3(0f, 0f, 3f)).magnitude < 0.01f, steady.ToString());

        // The arm slows down for the last tenth of a second before the finger opens.
        Vector3 late = Swing(30, i => new Vector3(0f, 0f, 3f * Mathf.Min(i, 21) * Frame)).Fastest(29 * Frame);
        Check("swing: letting go a little late still counts", late.z > 2.9f, late.ToString());

        Vector3 over = Swing(60, i => new Vector3(0f, 0f, 3f * Mathf.Min(i, 20) * Frame)).Fastest(59 * Frame);
        Check("swing: a swing that is over doesn't", over.magnitude < 0.01f, over.ToString());

        Vector3 lost = Swing(30, i => new Vector3(i < 25 ? 0f : 2f, 0f, 0f)).Fastest(29 * Frame);
        Check("swing: a controller that jumps isn't thrown", lost.magnitude < 0.01f, lost.ToString());

        var hitch = new SwingTrail();
        hitch.Add(1f, Vector3.zero);
        hitch.Add(1.3f, new Vector3(1f, 0f, 0f));
        Check("swing: a hitch in the game isn't a swing", hitch.Fastest(1.3f) == Vector3.zero);

        // More than the trail can hold, and then a direction it has to get right.
        Vector3 turned = Swing(500, i => i < 480
            ? new Vector3(2f * i * Frame, 0f, 0f)
            : new Vector3(960f * Frame, 0f, 4f * (i - 480) * Frame)).Fastest(499 * Frame);
        Check("swing: the trail can go on for as long as you like", (turned - new Vector3(0f, 0f, 4f)).magnitude < 0.05f, turned.ToString());

        SwingTrail cleared = Swing(30, i => new Vector3(0f, 0f, 3f * i * Frame));
        cleared.Clear();
        Check("swing: a new press starts over", cleared.Fastest(29 * Frame) == Vector3.zero);

        Check("throw: an arm in a chair gets help", Near(ToolThrow.Speed(new Vector3(0f, 2f, 0f), 2.2f, 14f).y, 4.4f));
        Check("throw: but nothing flies out of sight", Near(ToolThrow.Speed(new Vector3(9f, 0f, 9f), 2.2f, 14f).magnitude, 14f));

        SwingTrail Swing(int frames, Func<int, Vector3> place)
        {
            var trail = new SwingTrail();
            for (int i = 0; i < frames; i++)
            {
                trail.Add(i * Frame, place(i));
            }
            return trail;
        }
    }

    private static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.001f;
}
