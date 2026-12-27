using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>The ball with its marks, its shade on the table, its halo and trail, and the net that it flies into.</summary>
internal static partial class TennisLook
{
    // Not constants, so they can be tried out while the game runs.
    private static float _marksUntil = 12f, _ringsFrom = 25f;                // Turns a second.
    private static float _shadeWide = 0.044f, _shadeWideUp = 0.090f;         // Metres, right above the table and 1 m higher.
    private static float _shadeDark = 0.75f, _shadeDarkUp = 0.25f;
    private static float _netGives = 0.03f, _netGivesFrom = 6f;              // Metres, and m/s of a hit that makes it give way that far.

    private static readonly Color[] Tints = { new(0.97f, 0.98f, 1f), new(1f, 0.52f, 0.10f), new(1f, 0.88f, 0.16f) };

    private static readonly TennisGlow Glow = new();

    private static TennisPiece _ball, _marks, _rings, _shade, _glow;
    private static Mesh _glowMesh;
    private static NetPoints _plainNet, _swings; // The second is the net that is shown.
    private static Quaternion _turned = Quaternion.identity;
    private static double _ballShown, _netHitAt;
    private static float _netX, _netWay, _ballWay;
    private static bool _isNetMoving, _isNetHit;

    private static void BuildBall()
    {
        _shade = Piece("Shade", TennisShapes.Shade(), Made.Plain(2996, hides: false));
        _ball = Piece("Ball", TennisShapes.Ball(), Made.Plain(3000, hides: true));
        _marks = Piece("Marks", TennisShapes.Marks(), Made.Plain(3001, hides: false));
        _rings = Piece("Rings", TennisShapes.Rings(), Made.Plain(3001, hides: false));

        _glowMesh = Made.Keep(new Mesh { name = "HundoBuddyTennisGlow" });
        _glowMesh.MarkDynamic();
        _glowMesh.SetVertices(Glow.Places);
        _glowMesh.SetColors(Glow.Colors);
        _glowMesh.SetTriangles(TennisGlow.Order(), 0);
        _glowMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 12f); // It moves in every picture, so this has to fit always.
        Material look = Made.Plain(3003, hides: false);
        look.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
        _glow = new TennisPiece(Made, "Glow", _root, _glowMesh, look);
        HideBall();
    }

    private static void HideBall()
    {
        _ball?.Show(false);
        _marks?.Show(false);
        _rings?.Show(false);
        _shade?.Show(false);
        _glow?.Show(false);
        Glow.Restart();
    }

    private static void ForgetBall()
    {
        _ball = _marks = _rings = _shade = _glow = null;
        _glowMesh = null;
        _plainNet = _swings = null;
        _isNetMoving = _isNetHit = false;
        Glow.Restart();
    }

    private static void DrawBall(in Picture picture, double shown)
    {
        float seconds = Mathf.Clamp((float)(shown - _ballShown), 0f, 0.1f);
        _ballShown = shown;
        if (!picture.HasBall)
        {
            HideBall();
            return;
        }
        Vector3 at = TennisAxes.ToTable(picture.Ball), speed = TennisAxes.ToTable(picture.BallSpeed), spin = TennisAxes.ToTable(picture.BallSpin);
        _ball.Show(true);
        _ball.Paint(Tints[(int)Ball < Tints.Length ? (int)Ball : 0]);
        _ball.Put(at, Quaternion.identity);

        float turns = spin.magnitude / (2f * Mathf.PI);
        _turned = Spun(_turned, spin, seconds);
        float fast = Mathf.InverseLerp(_marksUntil, _ringsFrom, turns);
        _marks.Show(fast < 1f);
        _rings.Show(fast > 0f);
        if (fast < 1f)
        {
            _marks.Paint(new Color(1f, 1f, 1f, 1f - fast));
            _marks.Put(at, _turned);
        }
        if (fast > 0f)
        {
            _rings.Paint(new Color(1f, 1f, 1f, fast));
            _rings.Put(at, Quaternion.FromToRotation(Vector3.up, spin));
        }

        bool isOnTable = ShadeOf(at, out Vector3 below, out float up);
        _shade.Show(up >= 0f);
        _shade.Put(isOnTable ? below : CourtSums.OnFloor(below, CourtLight.IsInRoom), Quaternion.identity);
        _shade.Size(Mathf.LerpUnclamped(_shadeWide, _shadeWideUp, Mathf.Min(up, 2f)));
        _shade.Paint(new Color(1f, 1f, 1f, Mathf.Lerp(_shadeDark, _shadeDarkUp, up) * (isOnTable ? 1f : 0.7f)));

        if (Mathf.Abs(speed.z) > 0.3f && Mathf.Abs(at.z) > 0.03f)
        {
            _ballWay = Mathf.Sign(speed.z); // Where it was flying before it touched the net.
        }
        if (_isNetHit)
        {
            _isNetHit = false;
            _netHitAt = shown;
            _netX = at.x;
            _netWay *= _ballWay == 0f ? 1f : _ballWay;
            _isNetMoving = true;
        }
        DrawGlow(at, speed, spin, picture.IsBallHeld, shown);
    }

    private static void DrawGlow(Vector3 at, Vector3 speed, Vector3 spin, bool isHeld, double shown)
    {
        Camera camera = MainCamera.camera;
        _glow.Show(camera);
        if (!camera)
        {
            return;
        }
        if (isHeld)
        {
            Glow.Restart();
        }
        Glow.Step(at, shown, _root.InverseTransformPoint(camera.transform.position), Over(speed, spin));
        _glowMesh.SetVertices(Glow.Places);
        _glowMesh.SetColors(Glow.Colors);
    }

    /// <summary>The ball's turning carried on for a moment.</summary>
    /// <param name="spin">Its axis, as long as it turns in radians a second. In the axes that the turning is in, too.</param>
    internal static Quaternion Spun(Quaternion turned, Vector3 spin, float seconds)
    {
        float fast = spin.magnitude, half = fast * seconds * 0.5f;
        if (half < 1e-6f)
        {
            return turned;
        }
        float share = Mathf.Sin(half) / fast;
        Quaternion next = new Quaternion(spin.x * share, spin.y * share, spin.z * share, Mathf.Cos(half)) * turned;
        // Thousands of small steps would slowly make it longer than 1, and the ball with it.
        float size = 1f / Mathf.Sqrt(next.x * next.x + next.y * next.y + next.z * next.z + next.w * next.w);
        return new Quaternion(next.x * size, next.y * size, next.z * size, next.w * size);
    }

    /// <summary>Turns a second around the axis of a topspin, so below 0 for a backspin. Sidespin doesn't count.</summary>
    internal static float Over(Vector3 speed, Vector3 spin)
    {
        var over = new Vector3(speed.z, 0f, -speed.x); // Up x speed.
        float size = over.magnitude;
        return size < 0.5f ? 0f : Vector3.Dot(spin, over) / (size * 2f * Mathf.PI);
    }

    /// <summary>Where the ball's shade falls: straight down, on the table or beside it on the floor.</summary>
    /// <param name="up">How high the ball is above that, below 0 when it isn't above anything.</param>
    internal static bool ShadeOf(Vector3 ball, out Vector3 below, out float up)
    {
        bool isOnTable = ball.y >= 0f && Mathf.Abs(ball.x) <= TennisPaint.Wide / 2f && Mathf.Abs(ball.z) <= TennisPaint.Long / 2f;
        float ground = isOnTable ? 0f : TennisShapes.FloorY;
        below = new Vector3(ball.x, ground + (isOnTable ? 0.0015f : 0.006f), ball.z);
        up = ball.y - ground;
        return isOnTable;
    }

    // ---------- The net ----------

    // It moves, so this has to fit always.
    private static Bounds NetBounds => new(new Vector3(0f, TennisPaint.NetHeight / 2f, 0f), new Vector3(2f * TennisShapes.NetHalf, 0.2f, 0.1f));

    private static void BuildNet(Material material)
    {
        TennisShape shape = TennisShapes.Net();
        Mesh mesh = Made.Keep(shape.ToMesh("HundoBuddyTennisNet"));
        mesh.MarkDynamic();
        mesh.bounds = NetBounds;
        _net = new TennisPiece(Made, "Net", _root, mesh, material);
        _plainNet = new NetPoints { Mesh = mesh, Still = shape.Corners.ToArray(), Now = shape.Corners.ToArray() };
        if (_fine == null)
        {
            UseNet(_plainNet);
        }
    }

    /// <summary>The ball touched the net. It gives way there for a moment.</summary>
    /// <param name="strength">Metres a second.</param>
    public static void NetHit(float strength)
    {
        // The place and the way are those of the ball in the next picture that is drawn.
        _netWay = _netGives * Mathf.Clamp(strength / _netGivesFrom, 0.25f, 1f);
        _isNetHit = true;
    }

    private static void DrawNet(double shown)
    {
        if (!_isNetMoving || _swings == null || !_swings.Mesh)
        {
            return;
        }
        float swing = _netWay * TennisShapes.Swing((float)(shown - _netHitAt));
        _isNetMoving = shown - _netHitAt < 0.3;
        if (!_isNetMoving)
        {
            _swings.Rest();
            return;
        }
        Swing(_swings.Still, _swings.Now, _netX, swing);
        _swings.Mesh.SetVertices(_swings.Now);
    }

    /// <summary>Pushes every point aside, as far as the net gives way there. The band keeps its thickness.</summary>
    internal static void Swing(Vector3[] still, Vector3[] now, float hitAt, float swing)
    {
        for (int i = 0; i < still.Length; i++)
        {
            Vector3 at = still[i];
            at.z += swing * TennisShapes.Bulge(at.x - hitAt, at.y / TennisPaint.NetHeight);
            now[i] = at;
        }
    }
}
