using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>What each player has set for himself. The friend plays with his own.</summary>
internal struct CueHabits
{
    public LineHelp Line;
    public SteadyHelp Steady;
    public bool MayJump, HasSecondTouch, IsOneHanded, DoesChalkCount;
    public HandMagnet Magnet;
}

/// <summary>
/// All that I do at the table with two hands: strike, push, put the cue ball down, and point at a pocket. Goes from what
/// the hands did in this picture to what the match is told, in the only order that works. Pure: the conductor reads the
/// hands and draws what comes out.
/// </summary>
internal sealed class MyCue
{
    private static double _offTable = 0.05; // Metres beyond the wood: a ball that is let go there is put away.
    private static double _down = 0.35;     // Eyes that are lower over the cloth than this: he is down on the shot.

    private readonly PoolStroke _stroke = new();
    private readonly BallInHand _inHand = new();
    private readonly StrokeDiary _diary = new();
    private readonly PoolAids _aids = new();
    private readonly CueBallAt _rolls;
    private PoolMatch _match;
    private CueInput _input;
    private CueView _view;
    private AimPicture _aim;
    private CueStrike _strike;
    private bool _hasDiary;

    public MyCue() => _rolls = Rolls;

    public CueScene Scene { get; } = new();

    public CueChalk Chalk { get; } = new();

    /// <summary>The ways of the balls that belong to <see cref="Aim"/>.</summary>
    public PoolAids Aids => _aids;

    /// <summary>The cue of this picture, and the line on the cloth.</summary>
    public ref readonly CueView View => ref _view;

    public ref readonly AimPicture Aim => ref _aim;

    /// <summary>What was felt in this picture.</summary>
    public CueFeel Feel { get; private set; }

    /// <summary>With <see cref="CueFeel.Refused"/>: why.</summary>
    public BridgeRefusal Refused => _stroke.Refused;

    /// <summary>The bridge stands. Buttons count for nothing then, because a tight hand presses them.</summary>
    public bool IsPlanted => _view.State is CueState.Planted or CueState.OnRest;

    /// <summary>A ball is in my hand and is drawn there. -1: none.</summary>
    public int Held { get; private set; } = -1;

    public V3 HeldAt { get; private set; }

    /// <summary>In this picture a ball was put down.</summary>
    public bool HasPutDown { get; private set; }

    /// <summary>In this picture I have struck, or pushed the rolling ball, so fast, and whether the tip slipped.</summary>
    public bool HasStruck { get; private set; }

    public double StruckWith { get; private set; }

    public bool IsMiscue { get; private set; }

    /// <summary>One picture. Before the match goes on to it.</summary>
    /// <param name="mayPlay">Nothing stops me: no alarm, no menu, the friend is there.</param>
    public void Step(in CueInput given, in HandWishes wishes, PoolMatch match, in CueHabits habits, bool mayPlay)
    {
        _input = given;
        Look(match, habits, mayPlay);
        HasPutDown = HasStruck = false;
        Side me = match.Me;
        PutBalls(match, me, mayPlay);
        Scene.MayStrike &= Held < 0;
        Feel = _stroke.Step(_input, Scene, out _view);
        _diary.See(_input, _view);
        if (_stroke.TryStrike(out CueStrike strike) && match.Strike(me, strike.Round(), strike.At, PoolWire.Stamp(strike.At)))
        {
            Chalk.Used();
            _strike = strike;
            _hasDiary = HasStruck = true;
            StruckWith = strike.Speed;
            double slips = CueChalk.Slips(strike.Friction) * (Scene.Table.Radius + CueKinds.Of(Scene.Table.Kind, strike.Cue).TipRadius);
            IsMiscue = strike.Side * strike.Side + strike.High * strike.High >= slips * slips;
        }
        if (_stroke.TryTouch(out PoolTouch touch))
        {
            match.Touch(me, touch); // Before the next picture, so that the ball never goes through the tip.
            StruckWith = touch.MetresPerSecond;
        }
        if (wishes.WantsCall && mayPlay && !habits.IsOneHanded && Held < 0)
        {
            Call(match, me);
        }
        _aids.Step(Scene.MayStrike ? habits.Line : LineHelp.Off, _view, Scene, match.Rules.Cloth, match.Now.On, _stroke.TrialSpeed, out _aim);
    }

    /// <summary>What the hands have to know of the table.</summary>
    private void Look(PoolMatch match, in CueHabits habits, bool mayPlay)
    {
        PoolRules rules = match.Rules;
        TablePlan table = TablePlan.Of(rules.Table);
        if (!ReferenceEquals(match, _match) || !ReferenceEquals(table, Scene.Table))
        {
            Restart();
            _match = match;
            Scene.Table = table;
            Scene.Cue = CueKind.Usual;
        }
        Chalk.Counts = habits.DoesChalkCount;
        Scene.Layout.CopyFrom(match.Layout);
        Scene.MayStrike = mayPlay && match.MayStrike;
        Scene.MayJump = habits.MayJump;
        Scene.IsOneHanded = habits.IsOneHanded;
        Scene.Steady = habits.Steady;
        Scene.Magnet = habits.Magnet;
        Scene.Friction = Chalk.Friction;
        Scene.HasSecondTouch = habits.HasSecondTouch;
        Scene.IsStrict = rules.IsStrict;
        Scene.IsPractice = rules.Game == PoolGame.Practice;
        Scene.Rolls = match.Moment is PoolMoment.Shot or PoolMoment.Waits ? _rolls : null;
        _input.IsReady &= mayPlay;
    }

    /// <summary>I take the next cue: for playing, for jumps, for the break. Not while the bridge stands.</summary>
    public bool TryNextCue()
    {
        if (IsPlanted)
        {
            return false;
        }
        Scene.Cue = PoolArt.Held[(Array.IndexOf(PoolArt.Held, Scene.Cue) + 1) % PoolArt.Held.Length];
        return true;
    }

    private bool Rolls(double shown, out V3 place)
    {
        place = _match.Run.CueBall(shown - _match.RunBegan);
        return place.z > -Scene.Table.Radius && !PoolBalls.Has(_match.Run.Off, PoolBalls.Cue);
    }

    private void PutBalls(PoolMatch match, Side me, bool mayPlay)
    {
        bool isPractice = Scene.IsPractice && mayPlay && match.Moment == PoolMoment.Rest;
        bool isDown = _inHand.Step(_input, Scene, mayPlay ? match.Hand : CueBallHand.No, isPractice, out int ball, out V3 at);
        Held = _inHand.IsHeld ? ball : -1;
        HeldAt = at;
        if (Held >= 0)
        {
            _input.IsPlantHeld = false; // The same trigger. Until he lets go of the ball it is no bridge.
        }
        if (!isDown)
        {
            return;
        }
        V3 hand = _input.Bridge;
        bool isAway = isPractice && _input.IsBridgeSeen && (Math.Abs(hand.x) > Scene.Table.OuterLength / 2 + _offTable
            || Math.Abs(hand.y) > Scene.Table.OuterWidth / 2 + _offTable);
        HasPutDown = isAway && match.Do(me, PoolWish.TakeBall, ball: (byte)ball) || match.Put(me, ball, at.x, at.y);
    }

    /// <summary>He points somewhere with the cue and pulls the trigger. The same once more takes it back.</summary>
    private void Call(PoolMatch match, Side me)
    {
        PoolSituation now = match.Now;
        byte colour = now.MayNameColour ? PoolPointing.Colour(Scene.Table, Scene.Layout, _view.Tip, _view.Way) : (byte)0;
        if (colour != 0)
        {
            match.Do(me, PoolWish.NameColour, ball: colour);
            return;
        }
        byte pocket = now.NeedsCall ? PoolPointing.Pocket(Scene.Table, _view.Tip, _view.Way) : (byte)7;
        if (pocket < 7)
        {
            match.Do(me, PoolWish.CallPocket, pocket: pocket);
        }
    }

    /// <summary>For the sound of my strike, which has to be ordered ahead.</summary>
    public bool WillStrike(double within, out double at, out double speed, out bool isMiscue) =>
        _stroke.WillStrike(within, out at, out speed, out isMiscue);

    /// <summary>The line about my last stroke for the log, once, as soon as it is known what came of it. Null: there is none.</summary>
    public string TakeDiary(bool isPotted)
    {
        bool hasLine = _hasDiary;
        _hasDiary = false;
        return hasLine ? _diary.Line(_strike, Scene.Steady, isPotted) : null;
    }

    /// <summary>For the log: where the hands are, and what they hold.</summary>
    public string Numbers()
    {
        double away = (_view.Bridge - _input.Bridge).Len, fist = (_view.Grip - _input.Grip).Len, apart = (_input.Bridge - _input.Grip).Len;
        return FormattableString.Invariant($"{Scene.Magnet}, {_view.State}, palm {100 * _input.Bridge.z:0} cm over the cloth, {100 * away:0} cm from the bridge")
            + FormattableString.Invariant($", fist {100 * fist:0} cm from the drawn one, hands {100 * apart:0} cm apart, triggers {On(_input.IsPlantHeld)}")
            + $"/{On(_input.IsTriggerHeld)}, grips {On(_input.IsHighHeld)}/{On(_input.IsGripHeld)} (bridge/cue)";

        static string On(bool isHeld) => isHeld ? "held" : "open";
    }

    /// <summary>For the friend: my cue in his picture.</summary>
    public CueMessage Cue(bool isLeft) => ToMessage(_view, isLeft);

    internal static CueMessage ToMessage(in CueView view, bool isLeft) => new()
    {
        Tip = view.Tip, Way = view.Way, State = view.State, Cue = view.Cue, IsLeft = isLeft, Fist = (view.Tip - view.Grip).Len,
    };

    /// <summary>And my other hand and my eyes.</summary>
    public HandsMessage Hands() => new()
    {
        Bridge = IsPlanted ? _view.Bridge : _input.Bridge, Eyes = _input.Eyes, HoldsBall = Held >= 0, Ball = (byte)Math.Max(0, Held),
        IsDown = _input.Eyes.z < _down,
    };

    /// <summary>It has become my turn, or I stand somewhere else.</summary>
    public void Restart()
    {
        _stroke.Restart();
        _inHand.Drop();
        _aids.Restart();
        Held = -1;
        _aim = new AimPicture { Ball = -1 };
        Feel = CueFeel.None;
    }

    /// <summary>I come to the table: with a fresh tip, and nothing of the last time.</summary>
    public void Arrive()
    {
        Restart();
        _diary.Restart();
        Chalk.Rub();
        _match = null;
        _hasDiary = HasStruck = HasPutDown = false;
    }
}
