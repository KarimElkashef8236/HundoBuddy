using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Foam on a friend's avatar: a few lumps on the head, the shoulders and the chest that shrink away. They hang on the
/// bones, so they move along. Where the front of the chest is, is worked out from where the shoulders and the head are,
/// because each bone of the game's skeleton points somewhere else.
/// </summary>
internal sealed class FoamBody
{
    private const string Head = "export_skeleton/head_rig", Chest = Head + "/neck/chest";
    private const string LeftShoulder = Chest + "/clav_L/clav_L_aim/shoulder_L", RightShoulder = Chest + "/clav_R/clav_R_aim/shoulder_R";
    private const float Grows = 0.15f, Shrinks = 1.5f, WipedIn = 0.4f; // Seconds.
    private const int OnTheHead = 2; // The first ones in the list below.

    // Not constants, so they can be tried out while the game runs. To the right, up and to the front, in metres: the first
    // two from the head, the others from the middle between the shoulders.
    private static readonly Vector3[] Places =
    {
        new(0.07f, 0.11f, 0f), new(-0.05f, 0.13f, 0.04f),
        new(0.09f, -0.09f, 0.12f), new(-0.19f, 0.07f, 0.01f), new(-0.06f, -0.19f, 0.13f), new(0.2f, 0.07f, 0f),
    };
    private static readonly float[] Sizes = { 0.06f, 0.05f, 0.08f, 0.065f, 0.075f, 0.06f };
    private static float _lasts = 6f;

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly MaterialPropertyBlock Tint = new();

    private readonly MeshRenderer[] _lumps = new MeshRenderer[Places.Length];
    private readonly MeshFilter[] _shapes = new MeshFilter[Places.Length];
    private readonly float[] _bornAt = new float[Places.Length], _endsAt = new float[Places.Length], _shrinks = new float[Places.Length];
    private readonly float[] _scale = new float[Places.Length]; // Of the bone it hangs on.
    private GameObject _model;
    private int _next;

    /// <summary>How many lumps are on them now.</summary>
    public int Count { get; private set; }

    /// <summary>One more lump, or a fresh one in the place of an old one.</summary>
    public void Add(GameObject model, float now)
    {
        if (model != _model && !Dress(model))
        {
            return;
        }
        int i = _next;
        _next = (_next + 1) % _lumps.Length;
        if (!_lumps[i])
        {
            return;
        }
        if (now >= _endsAt[i])
        {
            _bornAt[i] = now;
            _shapes[i].sharedMesh = FoamMesh.Lump(i); // The soft ones may have been read by now.
        }
        _endsAt[i] = now + _lasts + 0.3f * i;
        _shrinks[i] = Shrinks;
        _lumps[i].enabled = true;
        Count = Mathf.Max(Count, 1);
    }

    /// <summary>They wiped their face, so it goes off the head first.</summary>
    public void Wipe(float now)
    {
        for (int i = 0; i < OnTheHead; i++)
        {
            _shrinks[i] = Mathf.Min(_shrinks[i], WipedIn);
            _endsAt[i] = Mathf.Min(_endsAt[i], now + WipedIn);
        }
    }

    /// <summary>Called every frame while there is any.</summary>
    /// <param name="light">How bright it is, 0 to 1.</param>
    public void Tick(float now, float light)
    {
        Count = 0;
        Tint.SetColor(ColorId, new Color(light, light, light, 1f));
        for (int i = 0; i < _lumps.Length; i++)
        {
            MeshRenderer lump = _lumps[i];
            if (!lump || !lump.enabled)
            {
                continue;
            }
            float size = Mathf.Clamp01(Mathf.Min((now - _bornAt[i]) / Grows, (_endsAt[i] - now) / Mathf.Max(0.01f, _shrinks[i])));
            if (now >= _endsAt[i])
            {
                lump.enabled = false;
                continue;
            }
            Count++;
            lump.transform.localScale = Vector3.one * (Sizes[i] * size * _scale[i]);
            lump.SetPropertyBlock(Tint);
        }
    }

    public void Remove()
    {
        foreach (MeshRenderer lump in _lumps)
        {
            if (lump)
            {
                Object.Destroy(lump.gameObject);
            }
        }
        _model = null;
        Count = 0;
    }

    /// <summary>Hangs the lumps on an avatar, unseen. False when its skeleton isn't the one we know.</summary>
    private bool Dress(GameObject model)
    {
        Remove();
        Figures.Want();
        _model = model;
        Transform root = model.transform, head = root.Find(Head), chest = root.Find(Chest);
        Transform left = root.Find(LeftShoulder), right = root.Find(RightShoulder);
        if (!head || !chest || !left || !right)
        {
            Plugin.LogOnce("foam-body", "This avatar's bones have other names than HundoBuddy expects, so you see no foam on it.");
            return false;
        }
        Vector3 middle = (left.position + right.position) * 0.5f;
        Vector3 aside = (right.position - left.position).normalized, up = head.position - middle;
        up = (up - aside * Vector3.Dot(up, aside)).normalized;
        Vector3 ahead = Vector3.Cross(aside, up);
        for (int i = 0; i < _lumps.Length; i++)
        {
            Transform bone = i < OnTheHead ? head : chest;
            Vector3 place = Places[i];
            MeshRenderer lump = FoamMesh.Piece("HundoBuddy foam", FoamMesh.Lump(i), FoamMesh.Solid, bone);
            lump.gameObject.layer = model.layer;
            lump.enabled = false;
            lump.transform.position = (i < OnTheHead ? head.position : middle) + aside * place.x + up * place.y + ahead * place.z;
            lump.transform.rotation = Quaternion.AngleAxis(67f * i, up) * Quaternion.LookRotation(ahead, up);
            _scale[i] = 1f / Mathf.Max(0.01f, bone.lossyScale.x);
            _lumps[i] = lump;
            _shapes[i] = lump.GetComponent<MeshFilter>();
            _endsAt[i] = 0f;
        }
        return true;
    }
}
