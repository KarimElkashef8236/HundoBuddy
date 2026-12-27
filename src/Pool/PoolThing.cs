using System;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// One thing at the table: a plain shape made in code, and the model that takes its place as soon as it can be had. The
/// model stays when another light comes, until the same one in the new light is there.
/// </summary>
internal sealed class PoolThing
{
    /// <summary>
    /// When something see-through is drawn: after the walls of the hall. Before them, it would show what they hide, the
    /// ship and your own arms, as if it were a hole in the room.
    /// </summary>
    internal const int SeeThroughOrder = 2992;

    private static readonly int Tint = Shader.PropertyToID("_Color");

    private readonly GameObject _whole, _plain;
    private readonly Material _look;
    private readonly Func<Transform, GameObject> _maker;
    private readonly int _order;
    private GameObject _model;
    private bool _isShown = true;
    private float _solid = 1f;

    /// <param name="plain">Null: there is nothing to see without the model.</param>
    /// <param name="maker">Makes the model below this transform, or gives null while it can't.</param>
    public PoolThing(TennisMade made, string name, Transform parent, TennisShape plain, int order, Func<Transform, GameObject> maker)
    {
        _whole = made.Thing("Pool" + name, parent);
        Place = _whole.transform;
        _maker = maker;
        _order = order;
        if (plain != null)
        {
            _plain = made.Thing("Pool" + name + "Plain", Place);
            _plain.AddComponent<MeshFilter>().sharedMesh = made.Keep(plain.ToMesh("HundoBuddyPool" + name));
            _look = made.Plain(order, hides: true);
            GlideMapGround.Plain(_plain.AddComponent<MeshRenderer>(), _look);
        }
    }

    public Transform Place { get; }

    public bool IsModel => _model;

    /// <summary>The number of the light that it was made in. See PoolLook.</summary>
    public int Light { get; set; } = -1;

    /// <summary>The model in the light of now. False when it can't be had yet.</summary>
    public bool TryModel()
    {
        GameObject made = _maker?.Invoke(Place);
        if (!made)
        {
            return false;
        }
        if (_model)
        {
            UnityEngine.Object.Destroy(_model);
        }
        _model = made;
        Dress();
        return true;
    }

    public void Show(bool isShown)
    {
        if (_isShown != isShown && _whole)
        {
            _isShown = isShown;
            _whole.SetActive(isShown);
        }
    }

    public void Put(Vector3 at, Quaternion turn)
    {
        Place.localPosition = at;
        Place.localRotation = turn;
    }

    /// <summary>1 as it is. Less: see-through, for which the plain shape has to do.</summary>
    public void Solid(float share)
    {
        share = share > 0.98f || !_plain ? 1f : Mathf.Clamp(share, 0.05f, 1f);
        if (Mathf.Approximately(_solid, share))
        {
            return;
        }
        _solid = share;
        _look.SetColor(Tint, new Color(1f, 1f, 1f, share));
        _look.renderQueue = share < 1f ? SeeThroughOrder : _order;
        Dress();
    }

    private void Dress()
    {
        bool isModel = _model && _solid >= 1f;
        if (_plain && _plain.activeSelf == isModel)
        {
            _plain.SetActive(!isModel);
        }
        if (_model && _model.activeSelf != isModel)
        {
            _model.SetActive(isModel);
        }
    }
}
