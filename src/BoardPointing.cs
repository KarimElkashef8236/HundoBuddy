using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Playing on a table with a fingertip, with the laser, or with the crosshair and the mouse.
///
/// The laser and the crosshair share the button with everything else you can use. So this decides at the moment the
/// game looks what you point at, and whatever is nearer gets the press. On a chair the game doesn't look at all, and
/// then this does it alone. With the habitat builder in your hand a table is something to take apart, so this leaves
/// it alone.
/// </summary>
internal static class BoardPointing
{
    private struct Target
    {
        public int Place;
        public BoardButton Button;
        public float Distance;
    }

    private sealed class Hand
    {
        public readonly FingerPress Board = new(), Panel = new();
        public Constructable Table;    // Under the flat hand.
        public Vector3 RestsAt;        // In the axes of the table.
        public float Since, NextLook;
        public int Ticks;

        public void Lost()
        {
            Board.Lost();
            Panel.Lost();
            Table = null;
        }
    }

    private const float Unit = 0.001f, LookAgain = 1f;
    private const int Empty = int.MinValue; // An empty table, among the places and buttons that a press can be on.
    private static float _reach = 2.5f, _openReach = 2f, _openByLaser = 3f;
    private static float _restFor = 1f, _restWithin = 0.045f, _flat = 0.8f, _below = 0.06f, _above = 0.08f;
    private static float _pause = 0.35f, _afterAway = 3f;

    private static readonly HookGuard Guard = new("pointing at a game on a table");
    private static readonly Hand[] Hands = { new(), new() };
    private static readonly Collider[] Around = new Collider[16];
    private static readonly FistPress Presses = new();

    private static BoardTable _table;
    private static bool _may, _hasRig;
    private static float _nextRig, _nextPress, _nextRest;
    private static int _buttonAt = -100, _mask;
    private static Pickupable _held;
    private static bool _builds;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "LeftHandButton", "ManagedUpdate", typeof(BoardPointing), postfix: nameof(ButtonUpdate_Postfix));
        Hooks.Add(Hooks.Game, "GUIHand", "UpdateActiveTarget", typeof(BoardPointing), postfix: nameof(UpdateActiveTarget_Postfix));
    }

    /// <summary>Whether you have real hands, and not only a crosshair.</summary>
    public static bool HasHands => _hasRig;

    // Postfix on LeftHandButton.ManagedUpdate, which the game calls every frame for the button under the pointer.
    public static void ButtonUpdate_Postfix() => _buttonAt = Time.frameCount;

    // Postfix on GUIHand.UpdateActiveTarget, which finds what the crosshair or the laser is on, just before the game shows
    // and clicks it. It keeps the distance also of things you can't use, such as a wall.
    public static void UpdateActiveTarget_Postfix(ref GameObject ___activeTarget, ref float ___activeHitDistance, bool ___suppressTooltip)
    {
        if (!_may || !Guard.On || ___suppressTooltip || SeaMapPointing.HasPress)
        {
            return;
        }
        try
        {
            if (Point(___activeTarget, ___activeHitDistance))
            {
                ButtonReferee.PointsAtOurs();
                ___activeTarget = null;
                ___activeHitDistance = 0f;
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // ---------- Every frame ----------

    /// <summary>After BoardTables, which knows the table you are at.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        _may = GameHands.MayPlay() && !HoldsBuilder() && NitroxBridge.InSession(out _);
        if (!ReferenceEquals(_table, BoardTables.Near))
        {
            _table = BoardTables.Near;
            Lost();
        }
        if (!_may)
        {
            Lost();
            return;
        }
        if (now >= _nextRig)
        {
            _nextRig = now + LookAgain;
            _hasRig = Hooks.SubmersedVr && HandSync.LocalHands(out _, out _) && PointerInput.Resolve();
        }
        if (_hasRig)
        {
            for (int i = 0; i < Hands.Length; i++)
            {
                if (!GameHands.IsFree(i, now))
                {
                    Hands[i].Lost();
                    continue;
                }
                if (_table != null)
                {
                    Touch(_table, i, now);
                }
                if (Player.main.currentSub) // There are no tables in the open sea.
                {
                    Rest(Hands[i], i, now);
                }
                else
                {
                    Hands[i].Table = null;
                }
            }
        }
        if (Player.main.GetMode() == Player.Mode.Sitting)
        {
            Point(null, 0f); // The game looks at nothing while you sit.
        }
    }

    private static bool HoldsBuilder()
    {
        Pickupable held = Inventory.main.GetHeld();
        if (!ReferenceEquals(held, _held))
        {
            _held = held;
            _builds = held && held.GetComponent<BuilderTool>();
        }
        return _builds;
    }

    private static void Lost()
    {
        foreach (Hand hand in Hands)
        {
            hand.Lost();
        }
        Presses.Lost();
    }

    public static void Reset()
    {
        Lost();
        _table = null;
        _may = _hasRig = false;
        _nextRig = _nextPress = _nextRest = 0f;
    }

    // ---------- Fingertips ----------

    private static void Touch(BoardTable table, int index, float now)
    {
        Hand hand = Hands[index];
        BoardView view = table.View;
        Vector3 tip = GameHands.Tip(index);
        if (view.OnPanel(tip, out Vector3 at))
        {
            bool through = hand.Panel.Step(now, at.z * Unit);
            BoardButton button = view.ButtonAt(at);
            if (button != BoardButton.None && hand.Panel.Near)
            {
                view.Hover(-1, button, now);
            }
            if (through && button != BoardButton.None && Press(table, button, now))
            {
                BoardFeel.Pressed(index);
                return; // The view may be another one now.
            }
        }
        if (view.OnBoard(tip, out at))
        {
            bool behind = view.BoardHasTwoSides && view.OnBoard(MainCamera.camera.transform.position, out Vector3 eyes) && eyes.z > 0f;
            bool through = hand.Board.Step(now, (behind ? -at.z : at.z) * Unit);
            int place = view.PlaceAt(at);
            if (place >= 0 && hand.Board.Near && BoardTables.CanPut(table, place))
            {
                view.Hover(place, BoardButton.None, now);
            }
            if (!through || place < 0)
            {
                return;
            }
            if (Put(table, place, now))
            {
                BoardFeel.Pressed(index);
            }
            else if (now >= _nextPress)
            {
                BoardFeel.Refused(index); // Not your turn, or no room there.
            }
        }
    }

    private static bool Press(BoardTable table, BoardButton button, float now)
    {
        if (now < _nextPress || !BoardTables.Works(table, button))
        {
            return false;
        }
        _nextPress = now + _pause;
        if (button == BoardButton.PutAway)
        {
            _nextRest = now + _afterAway; // The hand that put it away is still over the table.
        }
        table.View.Pressed(button, now);
        BoardFeel.Click(table);
        return BoardTables.Press(table, button);
    }

    /// <summary>Puts a piece down, however it was done. False when it can't go there, or when the last press was only just now.</summary>
    internal static bool Put(BoardTable table, int place, float now)
    {
        if (now < _nextPress || !BoardTables.Move(table, place))
        {
            return false;
        }
        _nextPress = now + _pause;
        return true;
    }

    // ---------- A flat hand on an empty table ----------

    private static void Rest(Hand hand, int index, float now)
    {
        Vector3 palm = GameHands.Palm(index);
        if (now >= hand.NextLook)
        {
            hand.NextLook = now + 0.1f;
            float[] fingers = GameHands.Fingers(index, now);
            bool flat = fingers != null && GameHands.IsOpen(fingers) && GameHands.PalmFaces(index).y < -_flat;
            Constructable under = flat && now >= _nextRest ? TableUnder(palm) : null;
            if (!ReferenceEquals(under, hand.Table))
            {
                hand.Table = under;
                hand.Since = now;
                hand.Ticks = 0;
                hand.RestsAt = under ? under.transform.InverseTransformPoint(palm) : default;
            }
        }
        if (!hand.Table)
        {
            return;
        }
        Vector3 at = hand.Table.transform.InverseTransformPoint(palm);
        if ((at - hand.RestsAt).sqrMagnitude > _restWithin * _restWithin)
        {
            hand.RestsAt = at; // It slides. The second begins again.
            hand.Since = now;
            hand.Ticks = 0;
            return;
        }
        float share = (now - hand.Since) / _restFor;
        if (share >= 1f)
        {
            Constructable table = hand.Table;
            hand.Table = null;
            hand.NextLook = now + 1f;
            if (BoardTables.Open(table, MainCamera.camera.transform.position))
            {
                BoardFeel.Opened(index, palm);
            }
        }
        else if (share * 4f >= hand.Ticks + 1)
        {
            hand.Ticks++;
            Haptics.Buzz((Haptics.Hand)index, 0.03f, 60f, 0.15f + 0.1f * hand.Ticks);
        }
    }

    /// <summary>
    /// The table this palm lies on, or null when there is none, or when it has a board already. Looks around the hand
    /// instead of below it, because what you bump into isn't quite as large as the round table you see.
    /// </summary>
    private static Constructable TableUnder(Vector3 palm)
    {
        int count = Physics.OverlapSphereNonAlloc(palm, 0.2f, Around, Mask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Constructable table = EmptyTable(Around[i], out BoardSurface surface);
            if (table && surface.IsOn(table.transform.InverseTransformPoint(palm), _below, _above))
            {
                return table;
            }
        }
        return null;
    }

    private static Constructable EmptyTable(Collider part, out BoardSurface surface)
    {
        Constructable table = part ? part.GetComponentInParent<Constructable>() : null;
        surface = table && table.constructed ? BoardSurface.Of(table.techType) : null;
        return surface != null && !BoardTables.HasBoard(table) ? table : null;
    }

    private static int Mask
    {
        get
        {
            if (_mask == 0)
            {
                _mask = ~((1 << LayerID.Trigger) | (1 << LayerID.OnlyVehicle) | (1 << LayerID.Player));
            }
            return _mask;
        }
    }

    // ---------- The laser, or the crosshair ----------

    private static Transform Aim() => _hasRig ? PointerInput.Aim() : MainCamera.camera ? MainCamera.camera.transform : null;

    /// <summary>Says what a press would do, and does it. False when you don't point at a game.</summary>
    /// <param name="other">What the game would use, or null.</param>
    /// <param name="distance">How far that is, or a wall in the way. 0 when there is nothing.</param>
    private static bool Point(GameObject other, float distance)
    {
        Transform aim = Aim();
        if (!aim || Time.frameCount - _buttonAt <= 1 || FriendScreen.TakesPress)
        {
            return false;
        }
        float now = Time.unscaledTime;
        if (_table != null && _table.View != null && _table.View.Exists && Find(_table.View, aim.position, aim.forward, out Target target))
        {
            bool isThere = distance <= 0f || SeaMapRules.IsNearer(target.Distance - 0.05f, distance, DebugTargetConsoleCommand.radius);
            return isThere && Offer(_table, target, now);
        }
        if (other || (!_hasRig && distance <= 0f && Player.main.GetMode() != Player.Mode.Sitting) || !Player.main.currentSub)
        {
            return false;
        }
        if (!Physics.Raycast(aim.position, aim.forward, out RaycastHit hit, _hasRig ? _openByLaser : _openReach, Mask, QueryTriggerInteraction.Ignore))
        {
            return false;
        }
        Constructable table = EmptyTable(hit.collider, out BoardSurface surface);
        if (!table || !surface.IsUnder(table.transform.InverseTransformPoint(aim.position), table.transform.InverseTransformDirection(aim.forward)))
        {
            return false;
        }
        Tell("Table games", "Play");
        if (IsPressed(Empty, now) && now >= _nextPress)
        {
            if (BoardTables.Open(table, MainCamera.camera.transform.position))
            {
                BoardFeel.Opened(_hasRig ? 1 : -1, hit.point);
            }
            _nextPress = now + _pause;
        }
        return true;
    }

    /// <summary>
    /// Whether a square or a button that takes a press is under the laser, and nearer than this. The sea map asks, because it
    /// uses the same press and its hook runs first. (SmallFixes registers the ship's features before those of the crew.)
    /// </summary>
    internal static bool IsBefore(float metres)
    {
        if (!_may || !Guard.On || _table?.View == null || !_table.View.Exists || Time.frameCount - _buttonAt <= 1 || FriendScreen.TakesPress)
        {
            return false;
        }
        Transform aim = Aim();
        return aim && Find(_table.View, aim.position, aim.forward, out Target target) && target.Distance <= metres
               && (target.Button != BoardButton.None ? BoardTables.Works(_table, target.Button) : BoardTables.CanPut(_table, target.Place));
    }

    private static bool Offer(BoardTable table, Target target, float now)
    {
        if (target.Button != BoardButton.None)
        {
            if (!BoardTables.Works(table, target.Button))
            {
                return false;
            }
            table.View.Hover(-1, target.Button, now);
            Tell(BoardWords.Label(target.Button, BoardTables.ComputerPlays(table)), "Press");
            if (IsPressed(-(int)target.Button, now) && Press(table, target.Button, now))
            {
                BoardFeel.Pressed(_hasRig ? 1 : -1);
            }
            return true;
        }
        if (!BoardTables.CanPut(table, target.Place))
        {
            return false;
        }
        table.View.Hover(target.Place, BoardButton.None, now);
        Tell("Your turn", table.State.Game == BoardGame.Four ? "Drop it here" : "Put it here");
        if (IsPressed(target.Place, now) && Put(table, target.Place, now))
        {
            BoardFeel.Pressed(_hasRig ? 1 : -1);
        }
        return true;
    }

    private static void Tell(string what, string press)
    {
        HandReticle reticle = HandReticle.main;
        if (reticle)
        {
            reticle.SetTextRaw(HandReticle.TextType.Hand, what);
            reticle.SetText(HandReticle.TextType.HandSubscript, press, false, GameInput.Button.LeftHand);
            reticle.SetIcon(HandReticle.IconType.Hand);
        }
    }

    /// <summary>
    /// The left trigger, A or the mouse. In VR also the right trigger, on the hand the laser comes from. Not a hand that closes.
    /// </summary>
    /// <param name="on">The place, or a button as a number below 0.</param>
    private static bool IsPressed(int on, float now)
    {
        bool button = GameInput.GetButtonDown(GameInput.Button.LeftHand);
        if (!_hasRig)
        {
            return button;
        }
        bool left = button && HelmInput.LeftTriggerDown();
        bool right = Inventory.main.GetHeld() == null && !HandDesk.Busy(1) && HelmInput.RightTriggerDown();
        return Presses.Comes(button && !left, Pulled(0, left, on), Pulled(1, right, on), on, now);
    }

    // What a hand took counts, and not what only sits in it: the left one can still press with a torch clipped to it. Over
    // an empty table there is nothing to take, so there any fist is only a fist.
    private static FistPress.Hand Pulled(int hand, bool pulls, int on) =>
        new(pulls, HandDesk.Has(hand) || ShipHands.IsHolding(hand == 0) || (on == Empty && HelmWheelInput.Closed(hand)),
            on == Empty || BoardHand.Reaches(hand));

    /// <summary>What a line meets first: a button on the panel, or a place on the board.</summary>
    private static bool Find(BoardView view, Vector3 from, Vector3 way, out Target found)
    {
        found = new Target { Place = -1, Distance = _reach };
        if (view.OnPanel(from, out Vector3 at) && view.OnPanel(from + way, out Vector3 ahead)
            && Meet(at, ahead - at, false, out Vector3 meets, out float metres) && metres < found.Distance)
        {
            BoardButton button = view.ButtonAt(meets);
            if (button != BoardButton.None)
            {
                found.Button = button;
                found.Distance = metres;
            }
        }
        if (view.OnBoard(from, out at) && view.OnBoard(from + way, out ahead)
            && Meet(at, ahead - at, view.BoardHasTwoSides, out meets, out metres) && metres < found.Distance)
        {
            int place = view.PlaceAt(meets);
            if (place >= 0)
            {
                found.Button = BoardButton.None;
                found.Place = place;
                found.Distance = metres;
            }
        }
        return found.Button != BoardButton.None || found.Place >= 0;
    }

    /// <summary>Where a line goes through the plane z = 0.</summary>
    /// <param name="along">One metre along the line, so that the share is the distance.</param>
    internal static bool Meet(Vector3 from, Vector3 along, bool fromBehind, out Vector3 at, out float metres)
    {
        at = default;
        metres = 0f;
        if (Math.Abs(along.z) < 1e-3f || (along.z < 0f && !fromBehind))
        {
            return false;
        }
        metres = -from.z / along.z;
        at = from + along * metres;
        return metres > 0f;
    }
}
