using System;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using UnityEngine;
using UnityEngine.Rendering;

namespace HundoBuddy.Tennis;

/// <summary>
/// The ball machine as one sees it: on a stand behind the far end, with the muzzle right where the balls start. It only looks
/// at the machine that throws them. Without its model the balls come out of the air, as they always did.
/// </summary>
internal sealed class MachineLook
{
    internal const string Model = "trainers", Part = "Machine", Fork = "MachineFork", Head = "MachineHead", Lamp = "MachineLamp", Halo = "MachineHalo",
        Stand = "MachineStand", Shade = "MachineShade", Glass = "MachineGlass", Layer = "MachineBalls";
    internal static readonly string[] Wheels = { "MachineWheelTop", "MachineWheelLow" };
    internal const int Layers = 5;

    // After the hall and before the ball: first the shade on its floor. The glass and the glow have no depth, so they come
    // after everything solid of it.
    private const int ShadeOrder = 2993, Order = 2994, GlassOrder = 2997, GlowOrder = 2998;

    private static readonly HookGuard Guard = new("the ball machine's look");

    private readonly Transform _parent;
    private readonly TennisMade _made = new();
    private readonly Transform[] _wheels = new Transform[Wheels.Length];
    private readonly GameObject[] _layers = new GameObject[Layers];
    private ModelThing _thing;
    private HallLight _light;
    private Transform _fork, _head, _stand;
    private Vector3 _floor; // Where the stand is in the model.
    private Material _lamp, _halo;
    private Vector2 _from, _to;
    private double _thrownAt, _drawn;
    private float _spin;
    private int _full;
    private IMachineFace _of;

    public MachineLook(Transform parent) => _parent = parent;

    public static void Want() => ModelStock.Want(Model);

    /// <summary>In every picture in which it plays.</summary>
    /// <param name="shown">The moment that this picture shows.</param>
    public void Show(IMachineFace machine, double shown, HallLight light)
    {
        if (light == null || !_parent || !Guard.On || !ModelStock.IsReady(Model))
        {
            Hide();
            return;
        }
        try
        {
            if (_thing == null || !_thing.Root || !ReferenceEquals(light, _light))
            {
                Make(light);
            }
            if (!ReferenceEquals(machine, _of))
            {
                Begin(machine, shown);
            }
            Move(machine, shown);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            Hide();
        }
    }

    /// <summary>Gone until the next one plays.</summary>
    public void Hide()
    {
        if (_thing == null)
        {
            return;
        }
        if (_thing.Root)
        {
            _thing.Root.gameObject.SetActive(false);
        }
        _thing.Remove();
        _thing = null;
        _made.Drop();
        _of = null;
        _light = null;
    }

    private void Make(HallLight light)
    {
        Hide();
        _light = light;
        _thing = ModelStock.MakeInHall(Model, _parent, light, Order, Part);
        // All of the light, also while the lamps of the games room go up or down: a ball may be in the air.
        foreach (Renderer one in _thing.Renderers)
        {
            HallLight.Give(one, 1f);
        }
        _fork = Find(Fork);
        _head = Find(Head);
        _stand = Find(Stand);
        _floor = _stand.localPosition;
        for (int i = 0; i < Wheels.Length; i++)
        {
            _wheels[i] = Find(Wheels[i]);
        }
        for (int i = 0; i < Layers; i++)
        {
            _layers[i] = Find(Layer + (i + 1)).gameObject;
        }
        _lamp = Wear(Lamp, _made.Plain(Order, hides: true));
        Wear(Glass, _made.Plain(GlassOrder, hides: false)).color = Color.white;
        Wear(Shade, _made.Plain(ShadeOrder, hides: false)).color = Color.white; // Its corners are black.
        _halo = Wear(Halo, _made.Plain(GlowOrder, hides: false));
        _halo.SetInt("_DstBlend", (int)BlendMode.One); // Light that is added.
        _full = -1;
    }

    private Transform Find(string part) => _thing.Find(part) ?? throw new InvalidOperationException($"The ball machine has no {part}.");

    private Material Wear(string part, Material look)
    {
        Find(part).GetComponent<Renderer>().sharedMaterial = look;
        return look;
    }

    private void Begin(IMachineFace machine, double shown)
    {
        _of = machine;
        _thing.Root.localPosition = TennisAxes.ToTable(machine.Mouth);
        _thing.Root.localRotation = MachineSums.Stands(machine.Me);
        _from = _to = MachineSums.AimOf(machine.NextBall.V, machine.Me);
        _thrownAt = machine.ThrownAt;
        _drawn = shown;
    }

    private void Move(IMachineFace machine, double shown)
    {
        if (machine.ThrownAt != _thrownAt)
        {
            _thrownAt = machine.ThrownAt;
            _from = _to;
            _to = machine.HasNext ? MachineSums.AimOf(machine.NextBall.V, machine.Me) : _from;
        }
        Vector2 aim = Vector2.Lerp(_from, _to, MachineSums.Turned(shown - _thrownAt));
        _fork.localRotation = MachineSums.ToSide(aim.x);
        _head.localRotation = MachineSums.Up(aim.y);

        float seconds = Mathf.Clamp((float)(shown - _drawn), 0f, 0.1f);
        _drawn = shown;
        _spin = machine.HasNext ? (_spin + seconds * MachineSums.WheelSpeed) % 1f : _spin;
        for (int i = 0; i < _wheels.Length; i++)
        {
            _wheels[i].localRotation = MachineSums.Wheel(i == 0, _spin);
        }
        int full = machine.IsEndless ? Layers : MachineSums.Layers(Machine.Series - machine.Fed);
        if (full != _full)
        {
            _full = full;
            for (int i = 0; i < Layers; i++)
            {
                _layers[i].SetActive(i < full);
            }
        }
        Color lamp = MachineSums.Lamp(machine.HasNext ? machine.NextAt - shown : double.PositiveInfinity, shown - machine.ThrownAt);
        _halo.color = lamp;
        lamp.a = 1f;
        _lamp.color = lamp;

        // Only the stand comes up onto the carpet of the games room. The mouth stays where the balls start.
        Vector3 floor = CourtSums.OnFloor(_floor, CourtLight.IsInRoom);
        if (_stand.localPosition != floor)
        {
            _stand.localPosition = floor;
        }
    }
}
