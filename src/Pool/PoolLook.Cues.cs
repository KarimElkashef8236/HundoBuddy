using System;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>Both cues with their rests, and what is told on the cloth and in the air.</summary>
internal static partial class PoolLook
{
    // The friend's rest stands this far behind his tip. My own stands where the stroke says.
    private const double FriendsBridge = 0.22;

    private static readonly PoolThing[] Cues = new PoolThing[3], OtherCues = new PoolThing[3]; // By CueKind. One of each is seen.
    private static PoolThing _rest, _spider, _otherRest;
    private static Vector3 _dust;
    private static float _dustAt = -100f, _pulse;
    private static int _pocket = 7, _cueFrame = -100;
    private static bool _isOnChalk;

    private static void BuildCues()
    {
        foreach (CueKind cue in PoolArt.Held)
        {
            Cues[(int)cue] = Cue(cue + "Cue", cue, isFriends: false);
            OtherCues[(int)cue] = Cue("Other" + cue + "Cue", cue, isFriends: true);
        }
        _rest = Rest("Rest", "RestCross", false);
        _otherRest = Rest("OtherRest", "RestCross", false);
        _spider = Rest("Spider", "RestSpider", true);
        HideCues();
    }

    private static PoolThing Cue(string name, CueKind cue, bool isFriends)
    {
        string model = PoolArt.CueOf(_table.Kind, cue, isFriends);
        float stretch = PoolArt.CueStretch(_table.Kind, cue);
        return Add(name, PoolTableShape.Cue(_table, cue, isFriends), PoolArt.LooseOrder, place =>
        {
            GameObject made = PoolArt.MakeMerged(PoolArt.Cues, model, place, PoolArt.LooseOrder);
            if (made)
            {
                made.transform.localScale = new Vector3(1f, 1f, stretch);
            }
            return made;
        });
    }

    private static PoolThing Rest(string name, string model, bool isSpider) =>
        Add(name, PoolTableShape.Rest(isSpider), PoolArt.LooseOrder, place => PoolArt.MakeMerged(PoolArt.Cues, model, place, PoolArt.LooseOrder));

    /// <summary>One of my three or of his three. The others are away meanwhile.</summary>
    private static PoolThing Take(PoolThing[] cues, CueKind cue)
    {
        for (int i = 0; i < cues.Length; i++)
        {
            cues[i].Show(i == (int)cue);
        }
        return cues[(int)cue];
    }

    private static void PutAway(PoolThing[] cues)
    {
        foreach (PoolThing cue in cues)
        {
            cue?.Show(false);
        }
    }

    private static void HideCues()
    {
        PutAway(Cues);
        PutAway(OtherCues);
        _rest?.Show(false);
        _otherRest?.Show(false);
        _spider?.Show(false);
    }

    private static void ForgetCues()
    {
        Array.Clear(Cues, 0, Cues.Length);
        Array.Clear(OtherCues, 0, OtherCues.Length);
        _rest = _otherRest = _spider = null;
        _pocket = 7;
        _dustAt = -100f;
    }

    // ---------- My cue ----------

    /// <summary>My cue, and my two hands on it.</summary>
    /// <param name="isPressing">The bridge hand is near the panel, so one finger points.</param>
    /// <param name="held">The ball that the bridge hand carries, or null.</param>
    /// <param name="magnet">How far from its real place a hand may be drawn.</param>
    public static void Cue(in CueView view, bool isLeft, bool isPressing, V3? held, MagnetNumbers magnet)
    {
        if (!MayDraw)
        {
            return;
        }
        try
        {
            _cueFrame = Time.frameCount;
            Quaternion way = WayOf(view.Way);
            float solid = Mathf.Clamp01((float)view.Solid);
            PoolThing mine = Take(Cues, view.Cue);
            mine.Put(PoolAxes.ToUnity(view.Tip), way);
            mine.Solid(solid);
            Marks.CueShade(_table, 0, view.Tip, view.Way, true);
            bool isOnRest = view.State == CueState.OnRest;
            PutRest(isOnRest, view.Bridge, view.Way, isLeft);
            DrawOwnHands(in view, way, isLeft, isPressing, held, magnet);
            Chalk(view.Tip);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>A cue's own axes: the tip at 0 and the butt towards +z.</summary>
    private static Quaternion WayOf(V3 way)
    {
        Vector3 back = -PoolAxes.ToUnity(way);
        if (back.sqrMagnitude < 1e-6f)
        {
            back = Vector3.forward;
        }
        return Quaternion.LookRotation(back, Math.Abs(back.normalized.y) > 0.995f ? Vector3.forward : Vector3.up);
    }

    private static void PutRest(bool isThere, V3 bridge, V3 way, bool isLeft)
    {
        bool isSpider = isThere && PoolLookSums.NeedsSpider(bridge.z);
        _rest.Show(isThere && !isSpider);
        _spider.Show(isSpider);
        if (isThere)
        {
            Put(isSpider ? _spider : _rest, bridge, way, isSpider, isLeft);
        }
    }

    private static void Put(PoolThing rest, V3 bridge, V3 way, bool isSpider, bool isLeft)
    {
        PoolLookSums.Rest(bridge, way, _table, isSpider, isLeft, out V3 head, out V3 shaft);
        rest.Put(PoolAxes.ToUnity(head), Quaternion.LookRotation(PoolAxes.ToUnity(shaft), Vector3.up));
    }

    /// <summary>The tip of my cue touches the chalk. For the setting in which chalk counts. It is asked before the cue is drawn,
    /// so what the picture before showed counts as well.</summary>
    internal static bool IsOnChalk => _isOnChalk && Time.frameCount - _cueFrame <= 1;

    private static void Chalk(V3 tip)
    {
        bool isOn = PoolLookSums.IsChalked(_table, tip);
        if (isOn && !_isOnChalk)
        {
            _dustAt = Time.unscaledTime;
            _dust = PoolAxes.ToUnity(tip);
            SoundStock.Play(SoundStock.Chalk, _root.TransformPoint(_dust), 0.8f, _root);
        }
        _isOnChalk = isOn;
    }

    /// <summary>The friend's cue or the computer's. Their hands come afterwards.</summary>
    public static void OtherCue(in CueMessage cue, bool isThere)
    {
        if (!MayDraw)
        {
            return;
        }
        try
        {
            Marks.CueShade(_table, 1, cue.Tip, cue.Way, isThere);
            bool isOnRest = isThere && cue.State == CueState.OnRest;
            _otherRest.Show(isOnRest);
            if (!isThere)
            {
                PutAway(OtherCues);
                return;
            }
            PoolThing his = Take(OtherCues, cue.Cue);
            his.Put(PoolAxes.ToUnity(cue.Tip), WayOf(cue.Way));
            his.Solid(SolidOf(cue));
            if (isOnRest)
            {
                Put(_otherRest, V3.Add(cue.Tip, cue.Way, -FriendsBridge), cue.Way, false, cue.IsLeft);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>The second cue at a table where I only look on. It is drawn as mine, which I don't have then, and goes away like it.</summary>
    public static void SecondCue(in CueMessage cue, bool isThere)
    {
        if (!MayDraw || !isThere)
        {
            return;
        }
        try
        {
            _cueFrame = Time.frameCount;
            HideOwnHands(); // I may have held this cue a moment ago.
            PoolThing his = Take(Cues, cue.Cue);
            his.Put(PoolAxes.ToUnity(cue.Tip), WayOf(cue.Way));
            his.Solid(SolidOf(cue));
            Marks.CueShade(_table, 0, cue.Tip, cue.Way, true);
            PutRest(cue.State == CueState.OnRest, V3.Add(cue.Tip, cue.Way, -FriendsBridge), cue.Way, cue.IsLeft);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>A friend's cue whose controller is lost: see-through, and his hand on it is darker.</summary>
    private static float SolidOf(in CueMessage cue) => cue.State == CueState.Lost ? 0.5f : 1f;

    // ---------- Lines and rings ----------

    /// <summary>The lines and rings on the cloth, and the small picture of the cue ball with the dot where the tip points.</summary>
    public static void Aids(in AimPicture picture, PoolAids ways, in CueView view, bool hasTipDot)
    {
        if (!MayDraw)
        {
            return;
        }
        try
        {
            Marks.Aim(in picture, ways, _table.Radius);
            Ball cueBall = TheBalls[PoolBalls.Cue];
            if (!hasTipDot || view.State is not (CueState.Planted or CueState.OnRest) || cueBall is not { IsShown: true, IsInTray: false })
            {
                Marks.NoDot();
                return;
            }
            Vector3 middle = PoolAxes.ToUnity(PoolLookSums.DotPlace(cueBall.Last, view.Way, _table));
            Face(middle, out Vector3 right, out Vector3 up);
            double reach = _table.Radius + CueKinds.Of(_table.Kind, view.Cue).TipRadius;
            Marks.Dot(middle, right, up, view.Side, view.High, reach, PoolLookSums.HoldOf(view.FromMiddle), Mathf.Clamp((float)view.Solid, 0.35f, 1f));
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>To the right and up for somebody who looks at this place, in the axes of the table.</summary>
    private static void Face(Vector3 at, out Vector3 right, out Vector3 up)
    {
        Camera eyes = MainCamera.camera;
        Vector3 ahead = eyes ? at - _root.InverseTransformPoint(eyes.transform.position) : Vector3.forward;
        PoolLookSums.Facing(ahead, out right, out up);
    }

    /// <summary>The friend's line, when he shows it.</summary>
    public static void FriendsLine(V3 from, V3 to, bool isThere)
    {
        if (MayDraw)
        {
            Marks.Friends(from, to, isThere);
        }
    }

    /// <summary>The light at a pocket that was called. 7: none.</summary>
    public static void Pocket(int pocket) => _pocket = pocket;

    /// <summary>Red around the bridge hand: somebody leans on a table that isn't there.</summary>
    public static void Warn(V3 at, float strength)
    {
        if (MayDraw)
        {
            Marks.Warn(at, strength);
        }
    }

    /// <summary>The ring where the friend's head is while he himself isn't drawn. PoolFriend says it.</summary>
    /// <param name="head">In the axes of PoolRoot.</param>
    internal static void HeadRing(Vector3 head, bool isThere)
    {
        if (!MayDraw)
        {
            return;
        }
        Vector3 right = Vector3.right, up = Vector3.up;
        if (isThere)
        {
            Face(head, out right, out up);
        }
        Marks.Head(head, right, up, isThere);
    }

    // What goes on by itself, once for each picture.
    private static void DrawEffects()
    {
        TidyHands();
        TidyDrone();
        DrawRack();
        float now = Time.unscaledTime;
        if (_pocket < _table.Pockets.Length)
        {
            _pulse = 0.5f + 0.5f * Mathf.Sin(now * 3.1f);
        }
        Marks.Pocket(_table, _pocket, _pulse);
        float age = now - _dustAt;
        Vector3 right = Vector3.right, up = Vector3.up;
        if (age < 2f)
        {
            Face(_dust, out right, out up);
        }
        Marks.Puff(_dust, age, right, up);
        if (Time.frameCount - _cueFrame > 2)
        {
            // Nobody draws my cue any more, so it must not stay in the air.
            PutAway(Cues);
            _rest.Show(false);
            _spider.Show(false);
            HideOwnHands();
            Marks.CueShade(_table, 0, default, default, false);
            Marks.NoDot();
            Marks.Warn(default, 0f);
        }
    }
}
