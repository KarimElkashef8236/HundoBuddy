using System;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// The frames around the two score boards, and the rods they hang on: up to the ceiling of the games room or of the ship. The
/// dark hall has no ceiling that they could reach, so there the boards hang in the dark without them. Without the model they
/// float in the air, as they did before there was one.
/// </summary>
internal static class TennisFrame
{
    internal const string Model = "court";
    internal const int Order = 2960; // As the table: before the walls of the hall, which it hides.

    private static readonly HookGuard Guard = new("the frames of the score boards");
    private static readonly Hung[] Both = new Hung[2]; // Over B's end, and over A's.
    private static readonly CourtShade Shade = new();

    /// <summary>One of them.</summary>
    private sealed class Hung
    {
        public ModelThing Thing;
        public Transform Frame, Rods, Eyes, Roses;
    }

    private static Transform _boards;
    private static HallLight _light;
    private static bool _isInRoom, _isLowAhead, _hasCeiling;
    private static Renderer[] _drawn = Array.Empty<Renderer>();
    private static float _up, _along, _lean;

    /// <summary>They come as soon as the model is there.</summary>
    /// <param name="boards">The middle of the table, z towards B's end. It goes with the boards.</param>
    /// <param name="up">Of the middle of each board, and how far it is from the middle of the table and leans.</param>
    public static void Build(Transform boards, float up, float along, float lean)
    {
        Clear();
        _boards = boards;
        (_up, _along, _lean) = (up, along, lean);
        boards.gameObject.AddComponent<EachPicture>().Do = Step;
    }

    private static void Step()
    {
        if (!_boards || !Guard.On || !ModelStock.IsReady(Model))
        {
            return;
        }
        try
        {
            Transform table = _boards.parent;
            HallLight light = CourtLight.Now(table.parent);
            if (light == null)
            {
                Drop();
                return;
            }
            // The table is turned round when the ends are changed, and the boards with it. The ship isn't.
            bool isLowAhead = (table.localRotation * Vector3.forward).x < 0f;
            bool isInRoom = CourtLight.IsInRoom, hasCeiling = CourtLight.HasCeiling;
            bool isNew = Both[0] == null || !ReferenceEquals(light, _light);
            if (isNew)
            {
                Drop();
                Make(light);
            }
            if (isNew || isInRoom != _isInRoom || isLowAhead != _isLowAhead || hasCeiling != _hasCeiling)
            {
                _hasCeiling = hasCeiling;
                _isInRoom = isInRoom;
                _isLowAhead = isLowAhead;
                Put(Both[0], CourtSums.Hang(_up, _along, _lean, isInRoom, isLowAhead));
                Put(Both[1], CourtSums.Hang(_up, _along, _lean, isInRoom, !isLowAhead));
            }
            Shade.Lay(_drawn, CourtLight.Share);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            Drop();
        }
    }

    private static void Make(HallLight light)
    {
        _light = light;
        for (int i = 0; i < Both.Length; i++)
        {
            ModelThing thing = ModelStock.MakeInHall(Model, _boards, light, Order, "Board");
            Hung one = Both[i] = new Hung { Thing = thing }; // First of all, or nobody would take it away when it lacks a part.
            one.Frame = Part("Frame");
            one.Rods = Part("Rods");
            one.Eyes = Part("Eyes");
            one.Roses = Part("Roses");
            thing.Root.localRotation = StandSums.Turn(i * 180f);

            Transform Part(string name) =>
                thing.Find(name) ?? throw new InvalidOperationException($"The model {Model} has no part {name}.");
        }
        _drawn = new Renderer[Both[0].Thing.Renderers.Length + Both[1].Thing.Renderers.Length];
        Both[0].Thing.Renderers.CopyTo(_drawn, 0);
        Both[1].Thing.Renderers.CopyTo(_drawn, Both[0].Thing.Renderers.Length);
        Shade.Forget();
    }

    private static void Put(Hung one, in CourtSums.Hanging at)
    {
        one.Frame.localPosition = new Vector3(0f, _up, _along);
        one.Frame.localRotation = CourtSums.Tilt(-_lean);
        one.Eyes.localPosition = at.Pin;
        one.Rods.localPosition = new Vector3(0f, at.RodFrom, at.Pin.z);
        one.Rods.localScale = new Vector3(1f, at.RodLong, 1f);
        one.Roses.localPosition = new Vector3(0f, at.RodFrom + at.RodLong, at.Pin.z);
        one.Roses.localRotation = CourtSums.Tilt(at.Slope);
        foreach (Transform part in new[] { one.Eyes, one.Rods, one.Roses })
        {
            part.gameObject.SetActive(_hasCeiling);
        }
    }

    private static void Drop()
    {
        for (int i = 0; i < Both.Length; i++)
        {
            ModelThing thing = Both[i]?.Thing;
            Both[i] = null;
            if (thing != null && thing.Root)
            {
                thing.Root.gameObject.SetActive(false); // Unity only takes it away at the end of the frame.
                thing.Remove();
            }
        }
        _light = null;
        _drawn = Array.Empty<Renderer>();
    }

    /// <summary>Also when the ship was destroyed before.</summary>
    public static void Clear()
    {
        Drop();
        _boards = null;
    }
}
