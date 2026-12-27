using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>The balls: on the table, on their way back to it, and in the tray at the foot after they were potted.</summary>
internal static partial class PoolLook
{
    // Not constants, so they can be tried out while the game runs. Seconds.
    private static float _rollsFor = 0.45f, _rackFor = 1.1f, _rackGoes = 0.5f;

    /// <summary>One ball. A plain one has a shell of light and shadow around it that doesn't turn, if one can see it turn at all.</summary>
    private sealed class Ball
    {
        public Transform Place, Shell;
        public MeshFilter Filter;
        public MeshRenderer Renderer;
        public int Picture;
        public bool IsShown, IsInTray;
        /// <summary>Where it was drawn last, and where it was when somebody began to carry it.</summary>
        public V3 Last, From;
        public bool HasFrom;
        public float RolledAt;
    }

    private static readonly Ball[] TheBalls = new Ball[PoolBalls.Most];
    private static readonly Mesh[] PlainShapes = new Mesh[PoolBallShape.Pictures];
    private static readonly Dictionary<(int Picture, float Radius), Mesh> PaintedShapes = new(); // Kept for good. About thirty, for all tables.
    private static readonly PoolThing[] Racks = new PoolThing[2]; // The triangle, and the diamond of 9-ball. They stay as long as the table.
    private static Material _ballLook;
    private static PoolThing _rack; // The one that is seen.
    private static uint _potted;
    private static bool _isCarried, _arePainted, _arePlain; // Neither: a new table whose first picture is still to come.
    private static int _ballLight = -1;
    private static float _rackAt = -100f;
    private static V3 _rackPlace;

    /// <summary>Where the cue ball was drawn last.</summary>
    internal static V3 CueBall => TheBalls[PoolBalls.Cue]?.Last ?? default;

    // Without a shape for now. Painted ones take as long to make as plain ones, so only one kind of them is made.
    private static void BuildBalls()
    {
        uint there = PoolBallShape.BallsOf(_table.Balls);
        for (int i = 0; i < TheBalls.Length; i++)
        {
            TheBalls[i] = null;
            if (!PoolBalls.Has(there, i))
            {
                continue;
            }
            var ball = new Ball { Picture = PoolBallShape.PictureOf(_table.Balls, i), RolledAt = -100f };
            GameObject thing = OfTable.Thing("PoolBall" + i, _root);
            ball.Place = thing.transform;
            ball.Filter = thing.AddComponent<MeshFilter>();
            ball.Renderer = thing.AddComponent<MeshRenderer>();
            GlideMapGround.Plain(ball.Renderer, null);
            thing.SetActive(false);
            TheBalls[i] = ball;
        }
    }

    /// <summary>The painted ones can't be had yet, so these have to do.</summary>
    private static void PlainBalls()
    {
        _arePlain = true;
        Material plain = OfTable.Plain(PoolArt.LooseOrder, hides: true), shade = OfTable.Plain(PoolArt.LooseOrder + 1, hides: false);
        Mesh shell = OfTable.Keep(PoolBallShape.Shell((float)_table.Radius).ToMesh("HundoBuddyPoolShell"));
        for (int i = 0; i < TheBalls.Length; i++)
        {
            Ball ball = TheBalls[i];
            if (ball == null)
            {
                continue;
            }
            if (!PlainShapes[ball.Picture])
            {
                PlainShapes[ball.Picture] = OfTable.Keep(new PoolBallShape(ball.Picture, (float)_table.Radius)
                    .ToMesh("HundoBuddyPoolBall" + ball.Picture, isPainted: false));
            }
            ball.Filter.sharedMesh = PlainShapes[ball.Picture];
            ball.Renderer.sharedMaterial = plain;
            if (!PoolBallShape.HasMarks(ball.Picture))
            {
                ball.Place.localRotation = Quaternion.identity;
                continue;
            }
            GameObject around = OfTable.Thing("PoolBall" + i + "Light", _root);
            ball.Shell = around.transform;
            ball.Shell.localPosition = ball.Place.localPosition;
            around.AddComponent<MeshFilter>().sharedMesh = shell;
            GlideMapGround.Plain(around.AddComponent<MeshRenderer>(), shade);
            around.SetActive(ball.IsShown);
        }
    }

    private static Mesh PaintedShape(int picture)
    {
        (int, float) key = (picture, (float)_table.Radius);
        if (!PaintedShapes.TryGetValue(key, out Mesh shape) || !shape)
        {
            PaintedShapes[key] = shape = Kept.Keep(new PoolBallShape(picture, (float)_table.Radius).ToMesh("HundoBuddyPoolBall" + picture, isPainted: true));
            shape.UploadMeshData(true); // Without a second copy in memory.
        }
        return shape;
    }

    // All balls at once get their painted look, in the light of now.
    private static bool TryPaintBalls()
    {
        if (_ballLight == _light)
        {
            return false;
        }
        Material look = PoolArt.BallLook();
        if (!look)
        {
            return false;
        }
        _ballLight = _light;
        if (_ballLook)
        {
            PoolArt.Forget(_ballLook);
        }
        _ballLook = look;
        _arePainted = true;
        _arePlain = false;
        foreach (Ball ball in TheBalls)
        {
            if (ball != null)
            {
                ball.Filter.sharedMesh = PaintedShape(ball.Picture);
                ball.Renderer.sharedMaterial = look;
                Shine(ball);
                if (ball.Shell)
                {
                    ball.Shell.gameObject.SetActive(false);
                }
            }
        }
        return true;
    }

    private static void ForgetBalls()
    {
        Array.Clear(TheBalls, 0, TheBalls.Length);
        Array.Clear(PlainShapes, 0, PlainShapes.Length);
        Array.Clear(Racks, 0, Racks.Length);
        if (_ballLook)
        {
            PoolArt.Forget(_ballLook);
        }
        _ballLook = null;
        _rack = null;
        _potted = 0;
        _isCarried = _arePainted = _arePlain = false;
        _ballLight = -1;
        _rackAt = -100f;
    }

    /// <param name="views">By the number of the ball.</param>
    /// <param name="blend">
    /// Between 0 and 1 while balls are put on their spots: they are lifted, carried and set down. Everything else: they are
    /// where the views say. Whoever has moved the views himself already gives 0.
    /// </param>
    public static void Balls(BallView[] views, float blend)
    {
        if (!MayDraw)
        {
            return;
        }
        try
        {
            bool isCarried = blend > 0f && blend < 1f;
            float now = Time.unscaledTime;
            for (int i = 0; i < TheBalls.Length && i < views.Length; i++)
            {
                Ball ball = TheBalls[i];
                if (ball == null)
                {
                    continue;
                }
                if (isCarried && !_isCarried)
                {
                    ball.From = ball.Last;
                    ball.HasFrom = ball.IsShown;
                }
                if (views[i].IsThere)
                {
                    V3 at = views[i].Place;
                    if (isCarried && ball.HasFrom && (at - ball.From).Len > 0.004)
                    {
                        at = PoolLookSums.Carried(ball.From, at, blend);
                    }
                    ball.RolledAt = -100f;
                    Put(ball, i, at, PoolAxes.ToUnity(views[i].Way), isInTray: false);
                }
                else if (PoolBalls.Has(_potted, i) && PoolLookSums.TryTray(_table, i, out V3 place))
                {
                    if (!ball.IsInTray)
                    {
                        ball.RolledAt = ball.RolledAt < 0f ? now : ball.RolledAt;
                    }
                    V3 at = PoolLookSums.IntoTray(_table, place, (now - ball.RolledAt) / _rollsFor, out double rolled);
                    Put(ball, i, at, Quaternion.AngleAxis((float)rolled * Mathf.Rad2Deg, Vector3.forward) * TrayWay, isInTray: true);
                }
                else
                {
                    Hide(ball, i);
                }
            }
            _isCarried = isCarried;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // With the number up and outwards, to whoever stands at the foot.
    private static Quaternion TrayWay => Quaternion.LookRotation(new Vector3(0.45f, 0.89f, 0f), new Vector3(-0.89f, 0.45f, 0f));

    private static void Put(Ball ball, int number, V3 at, Quaternion way, bool isInTray)
    {
        Vector3 place = PoolAxes.ToUnity(at);
        if (!ball.IsShown)
        {
            ball.IsShown = true;
            ball.Place.gameObject.SetActive(true);
        }
        ball.Last = at;
        ball.IsInTray = isInTray;
        ball.Place.localPosition = place;
        // A plain one without marks has its light and shadow in itself, so it is never turned: nobody could see it anyway.
        if (!_arePlain || ball.Shell)
        {
            ball.Place.localRotation = way;
        }
        if (_arePainted)
        {
            Shine(ball);
        }
        else if (ball.Shell)
        {
            ball.Shell.localPosition = place;
            if (!ball.Shell.gameObject.activeSelf)
            {
                ball.Shell.gameObject.SetActive(true);
            }
        }
        if (isInTray)
        {
            Marks.TrayShadow(_table, number, at);
        }
        else
        {
            Marks.Shadow(_table, number, at, true);
        }
    }

    private static void Shine(Ball ball) => PoolArt.Shine(ball.Renderer, ball.Last, ball.IsInTray ? PoolLookSums.TrayShade(_table) : 1f);

    private static void Hide(Ball ball, int number)
    {
        if (ball.IsShown)
        {
            ball.IsShown = false;
            ball.IsInTray = false;
            ball.Place.gameObject.SetActive(false);
            if (ball.Shell)
            {
                ball.Shell.gameObject.SetActive(false);
            }
        }
        Marks.Shadow(_table, number, default, false);
    }

    /// <summary>The balls that were potted, in the rack at the side of the table.</summary>
    public static void Potted(uint balls) => _potted = balls;

    // ---------- The frame around a new rack ----------

    // With the table, so that the first rack has its model already.
    private static void BuildRacks()
    {
        for (int i = 0; i < Racks.Length && _table.HasPockets; i++)
        {
            string name = PoolArt.RackOf(_table, i == 1 ? PoolGame.NineBall : PoolGame.EightBall);
            Racks[i] = Add("Rack", PoolTableShape.Rack(_table, i == 1), PoolArt.LooseOrder,
                place => Turned(PoolArt.MakeMerged(PoolArt.Balls, name, place, PoolArt.LooseOrder)));
            Racks[i].Show(false);
        }
    }

    /// <summary>A new rack was set up: the wooden frame lies around it for a moment, and is lifted off.</summary>
    /// <param name="first">The middle of the ball at its point, the one nearest to the head of the table.</param>
    internal static void Rack(PoolGame game, V3 first)
    {
        if (!MayDraw || !_table.HasPockets)
        {
            return;
        }
        _rack?.Show(false);
        _rack = Racks[game == PoolGame.NineBall ? 1 : 0];
        _rack.Show(true);
        _rackAt = Time.unscaledTime;
        _rackPlace = new V3(first.x, first.y, 0);
        DrawRack();
    }

    private static void DrawRack()
    {
        if (_rack == null)
        {
            return;
        }
        float gone = (Time.unscaledTime - _rackAt - _rackFor) / _rackGoes;
        if (gone >= 1f)
        {
            _rack.Show(false);
            _rack = null;
            return;
        }
        double up = PoolLookSums.Eased(gone);
        _rack.Put(PoolAxes.ToUnity(new V3(_rackPlace.x, _rackPlace.y, 0.0005 + 0.35 * up)), Quaternion.identity);
        _rack.Solid(gone > 0f ? 1f - (float)up : 1f);
    }
}
