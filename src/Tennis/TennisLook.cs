using System;
using System.Threading.Tasks;
using UnityEngine;

namespace HundoBuddy.Tennis;

internal enum BallColour : byte { White, Orange, Yellow }

/// <summary>
/// What one sees at the table: table, net, ball, bats and gloves. All of it is made once, at the start, and then only
/// moved. About ten things are drawn, and nothing is thrown away in a picture.
///
/// Drawn in this order, all after the game's own opaque things and its fog: the modelled table and the net's band 2960, the
/// games room 2972, hall 2990, the plain table 2991, its top and the modelled table's shadow 2992, the ball's shade 2996,
/// ball and bats 3000, the marks on the ball 3001, the net's strings 3002, halo and trail 3003. The net has holes, so it
/// can't hide anything behind it: it has to come after the ball, and the ball hides it when it is in front.
/// </summary>
internal static partial class TennisLook
{
    private static readonly HookGuard Guard = new("drawing the tennis table");
    private static readonly TennisMade Made = new();

    private static Transform _root;
    private static TennisPiece _legs, _top, _net; // The plain table, for as long as there is no better one.

    // Painted once, on another thread, and then kept for good: whoever takes a bat again must not wait for it.
    private static readonly TennisMade Papers = new();
    private static Task<Color32[]> _topPaint, _netPaint;
    private static Texture2D _topPaper, _netPaper;
    private static bool _isShown;

    /// <summary>What the ball looks like. From the settings.</summary>
    public static BallColour Ball { get; set; }

    /// <summary>The pieces of a table that isn't shown yet.</summary>
    /// <param name="tableRoot">The middle of the table's top, z towards B's end.</param>
    public static void Build(Transform tableRoot)
    {
        if (_root && _root.parent == tableRoot)
        {
            return;
        }
        Clear();
        try
        {
            if (!_topPaper || !_netPaper)
            {
                _topPaint ??= Task.Run(TennisPaint.TableTop);
                _netPaint ??= Task.Run(TennisPaint.Net);
            }
            _root = Made.Thing("Look", tableRoot).transform;
            _legs = Piece("Table", TennisShapes.Table(), Made.Plain(2991, hides: true));
            BuildBall();
            BuildHands();
            _root.gameObject.AddComponent<EachPicture>().Do = Dress;
            _root.gameObject.SetActive(false);
        }
        catch (Exception e)
        {
            Clear();
            Plugin.LogOnce("tennis-look", $"The tennis table can't be drawn, so there is none to see. {e}");
        }
    }

    private static TennisPiece Piece(string name, TennisShape shape, Material material) =>
        new(Made, name, _root, Made.Keep(shape.ToMesh("HundoBuddyTennis" + name)), material);

    /// <summary>Everything on and around the table. Ball and bats appear when they are drawn for the first time.</summary>
    public static void ShowTable(bool isShown)
    {
        if (!_root || _isShown == isShown)
        {
            return;
        }
        if (isShown && _top == null && !TryPutPaint())
        {
            _root.gameObject.AddComponent<TennisPaintWait>();
        }
        _isShown = isShown;
        HideHands();
        HideBall();
        _root.gameObject.SetActive(isShown);
        Dress();
    }

    /// <summary>
    /// The top with its lines, and the net. A table is mostly shown right after it was built, and waiting for the painter
    /// then would stop the game for a tenth of a second.
    /// </summary>
    /// <returns>False while it is still being painted.</returns>
    internal static bool TryPutPaint()
    {
        if (_top != null)
        {
            return true;
        }
        bool isPainted = _topPaper && _netPaper;
        if (!isPainted && _topPaint != null && _netPaint != null && !(_topPaint.IsCompleted && _netPaint.IsCompleted))
        {
            return false;
        }
        try
        {
            if (!isPainted)
            {
                _topPaper = Papers.Texture("HundoBuddyTennisTop", TennisPaint.TopWidth, TennisPaint.TopHeight, _topPaint.Result,
                    TextureWrapMode.Clamp);
                _netPaper = Papers.Texture("HundoBuddyTennisNet", TennisPaint.NetWidth, TennisPaint.NetRows, _netPaint.Result,
                    TextureWrapMode.Repeat);
                _netPaper.wrapModeV = TextureWrapMode.Clamp;
            }
            _top = Piece("Top", TennisShapes.TableTop(), Made.Textured(2992, _topPaper));
            BuildNet(Made.Textured(3002, _netPaper));
            ShowPlain(_fine == null);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("tennis-paint", $"The lines of the tennis table and its net can't be drawn. {e}");
        }
        _topPaint = _netPaint = null;
        return true;
    }

    /// <summary>Every frame while you play: your bat and your free hand.</summary>
    /// <param name="isFingerOut">The free hand is near the panel, so one finger points.</param>
    public static void DrawOwn(in Picture picture, in FreeHand hand, Rubbers bat, bool isLeft, bool isPen, bool isFingerOut)
    {
        if (!_root || !_isShown || !Guard.On)
        {
            return;
        }
        try
        {
            _ownFrame = Time.frameCount;
            if (IsPdaOut())
            {
                HideOwn(); // The game's own hands are back, with the PDA in them.
                return;
            }
            DrawBat(in picture, bat, isLeft, isPen);
            DrawGlove(in hand, isLeft, isFingerOut);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>Every frame while you play: the ball, its shade and trail, the friend's bat, and the net.</summary>
    /// <param name="shown">The moment that this picture shows, in seconds.</param>
    public static void DrawMatch(in Picture picture, double shown)
    {
        if (!_root || !_isShown || !Guard.On)
        {
            return;
        }
        try
        {
            DrawBall(in picture, shown);
            DrawFriend(in picture);
            DrawNet(shown);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>Everything gone, and your own hands back. Also when the ship was destroyed before.</summary>
    public static void Clear()
    {
        GiveHands();
        _fine?.Drop();
        Made.Drop();
        _root = null;
        _isShown = _isTableWrong = false;
        _legs = _top = _net = null;
        _fine = null;
        _fineNet = null;
        ForgetBall();
        ForgetHands();
    }
}

/// <summary>Sits on a table whose lines are still being painted, and puts them on as soon as they are there.</summary>
internal sealed class TennisPaintWait : MonoBehaviour
{
    private void Update()
    {
        if (TennisLook.TryPutPaint())
        {
            Destroy(this);
        }
    }
}
