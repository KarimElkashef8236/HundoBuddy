using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The propulsion cannon's beam from a friend's hand to what they carry, with the glow around it.
///
/// It is drawn with the cannon's own parts. The cannon isn't told that it holds anything: it would then pull at the
/// thing here too, and SubmersedVR would shake your controller for it.
/// </summary>
internal sealed class CannonLook : HeldLook
{
    private const int MostParts = 20; // Of a thing, to find its middle. The game's own number.
    private static readonly int Overlay = Shader.PropertyToID("_OverlayStrength");

    private readonly PropulsionCannon _cannon;
    private readonly VFXElectricLine[] _lines;
    private readonly GameObject _glow;
    private GameObject _held;
    private Vector3 _middle; // In the thing's own axes.

    public CannonLook(PropulsionCannon cannon)
    {
        _cannon = cannon;
        _glow = cannon.grabbedEffect;
        _lines = cannon.fxBeam ? cannon.fxBeam.GetComponentsInChildren<VFXElectricLine>(true) : new VFXElectricLine[0];
    }

    public override ToolNews.Work Shows => ToolNews.Work.Holding;

    public override void Keep(GameObject thing)
    {
        if (!ToolsTogether.ToolBeams.Value)
        {
            thing = null;
        }
        if (!ReferenceEquals(thing, _held))
        {
            LetGo();
            if (thing)
            {
                Hold(thing);
            }
        }
        if (_held is null)
        {
            return;
        }
        Vector3 middle = _held.transform.TransformPoint(_middle);
        foreach (VFXElectricLine line in _lines)
        {
            line.origin = _cannon.muzzle.position;
            line.originVector = _cannon.muzzle.forward;
            line.target = middle;
        }
        if (_glow)
        {
            _glow.transform.position = middle;
        }
        FriendSound.Loop(_cannon.grabbingSound);
    }

    private void Hold(GameObject thing)
    {
        _held = thing;
        _middle = thing.transform.InverseTransformPoint(UWE.Utils.GetEncapsulatedAABB(thing, MostParts).center);
        if (_glow)
        {
            _glow.transform.parent = null; // As the game does, so that it doesn't swing along with the hand.
        }
        Show(true);
    }

    private void LetGo()
    {
        if (_held is null)
        {
            return;
        }
        _held = null;
        if (!_cannon)
        {
            if (_glow)
            {
                Object.Destroy(_glow); // The cannon is gone, and left this behind.
            }
            return;
        }
        FriendSound.Stop(_cannon.grabbingSound);
        Show(false);
        if (_glow)
        {
            _glow.transform.parent = _cannon.transform;
        }
    }

    private void Show(bool on)
    {
        if (_glow)
        {
            _glow.SetActive(on);
        }
        if (_cannon.fxBeam)
        {
            _cannon.fxBeam.SetActive(on);
        }
        if (_cannon.fpCannonModelRenderer)
        {
            _cannon.fpCannonModelRenderer.material.SetFloat(Overlay, on ? 1f : 0f);
        }
        if (_cannon.animator && _cannon.animator.isActiveAndEnabled)
        {
            SafeAnimator.SetBool(_cannon.animator, "cangrab_propulsioncannon", on);
        }
    }

    public override void End() => LetGo();
}

/// <summary>
/// The habitat builder's two beams, that wander over what a friend builds or takes apart.
///
/// The builder can draw them itself, but only by being told that it is building, and then SubmersedVR would shake
/// your controller. So this does what BuilderTool.LateUpdate does, while ToolNews makes that wait.
/// </summary>
internal sealed class BuilderLook : HeldLook
{
    private sealed class Beam
    {
        public Transform Nozzle, Light;
        public Vector3 Point;
        public float Until;
    }

    private readonly BuilderTool _tool;
    private readonly Beam _left, _right;
    private GameObject _thing;
    private Constructable _site;

    public BuilderLook(BuilderTool tool)
    {
        _tool = tool;
        _left = new Beam { Nozzle = tool.nozzleLeft, Light = tool.beamLeft };
        _right = new Beam { Nozzle = tool.nozzleRight, Light = tool.beamRight };
    }

    public override ToolNews.Work Shows => ToolNews.Work.Building;

    public bool Draws(BuilderTool tool) => _site && _tool == tool;

    public override void Keep(GameObject thing)
    {
        if (!ToolsTogether.ToolBeams.Value)
        {
            thing = null;
        }
        if (!ReferenceEquals(thing, _thing))
        {
            _thing = thing;
            _site = thing ? thing.GetComponent<Constructable>() : null;
            _left.Until = _right.Until = 0f;
            Animate(_site);
        }
        if (!_site)
        {
            return; // The builder's own LateUpdate turns the beams and the sound off.
        }
        Aim(_left);
        Aim(_right);
        FriendSound.Loop(_tool.buildSound);
    }

    private void Aim(Beam beam)
    {
        if (!beam.Nozzle || !beam.Light)
        {
            return;
        }
        if (Time.time >= beam.Until)
        {
            beam.Until = Time.time + Random.Range(_tool.pointSwitchTimeMin, _tool.pointSwitchTimeMax);
            beam.Point = _site.GetRandomConstructionPoint();
        }
        Vector3 way = beam.Nozzle.parent.InverseTransformPoint(beam.Point);
        if (way.sqrMagnitude < 0.0001f)
        {
            return;
        }
        beam.Nozzle.localRotation = Quaternion.Slerp(beam.Nozzle.localRotation, Quaternion.LookRotation(way, Vector3.up),
            _tool.nozzleRotationSpeed * Time.deltaTime);
        Vector3 size = beam.Light.localScale;
        size.z = way.magnitude;
        beam.Light.localScale = size;
        beam.Light.gameObject.SetActive(true);
    }

    private void Animate(bool on)
    {
        if (_tool.animator && _tool.animator.isActiveAndEnabled)
        {
            SafeAnimator.SetBool(_tool.animator, "using_tool", on);
        }
    }

    public override void End()
    {
        _site = null;
        _thing = null;
    }
}
