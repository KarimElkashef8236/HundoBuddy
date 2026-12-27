using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// The bat while its controller can't be seen. The cameras are in the headset, so a wide swing leaves their view for a
/// moment, often just before the ball comes. The bat then goes on as it moved last, and may strike. After a while it stands
/// still and strikes nothing. When the controller is seen again, the bat slides back to it, or starts a new path when it is
/// too far off: a jump must never become a stroke.
///
/// Pure, so that a robot can lose its tracking, too.
/// </summary>
internal sealed class BatTrack
{
    private const double FadeTime = 0.1, Faded = 0.5; // Seconds until a lost bat is drawn half.
    private const double HardestPull = 300.0;         // m/s2. No arm makes a bat faster or slower in less time.
    private const double ShortestArm = 0.45;          // Metres. A fast bat goes round in a circle no smaller than this.
    private const int MostDoubts = 2;                 // After so many jumps in a row it is a fast arm.
    private const int Kept = 8;                       // Losses that are remembered.
    private const int NewFor = 2;                     // Pictures. A new path strikes nothing before it has two.
    private const double ShortGap = 0.045;            // Seconds. The way of an arm over such a gap is as good as seen.

    private struct Moment
    {
        public double Time;
        public V3 Place;
        public Rot Way;
    }

    private Moment _shownBefore, _shown; // What was drawn.
    private Moment _seenBefore, _seen;   // What the controller said.
    private int _shownCount, _seenCount, _doubts;
    private bool _isLost, _isSliding, _hasJumped;
    private V3 _speed, _turning;         // While it goes on without a controller.
    private double _slideFrom;
    private V3 _slidePlace, _slideTurn;  // From the controller to the bat, when the slide began.
    private bool _isAside;               // So much of it is left that it can be seen.

    private readonly double[] _lostFrom = new double[Kept], _lostTo = new double[Kept];
    private int _losses;
    private bool _isLossOpen;
    private readonly Swing _arm = new(); // The way of the controller itself, since it was lost for longer.
    private int _isNewFor;

    /// <summary>Goes on without tracking, and may strike.</summary>
    public bool IsGuessed { get; private set; }

    /// <summary>
    /// It isn't shown where the arm has it, or nobody knows yet how fast the arm is: it goes on without tracking, or slides
    /// back. What it strikes then only counts when the ball lands, because nobody can aim with it.
    ///
    /// Less than 2 cm and 2 degrees don't count. After one single picture without tracking the bat is hardly ever further
    /// off, and nobody notices anything. When every slide counted, however short its way, such a picture took away every
    /// stroke of the next 50 ms that wouldn't have landed: the ball flew through the bat.
    /// </summary>
    public bool IsUnsure => IsGuessed || (_isSliding && (!_arm.HasPath || _isAside));

    /// <summary>
    /// The controller is seen again, but the bat isn't with it yet, or only just jumped there. A ball that goes by now would
    /// have been met by the real arm.
    /// </summary>
    public bool IsComingBack => (_isSliding && _isAside) || _isNewFor > 0;

    /// <summary>
    /// It slides, so its way isn't that of the arm, however little is left of it. Good enough for a stroke, which knows the
    /// arm, see <see cref="GiveArmSpeed"/>, but not for telling when it will come.
    /// </summary>
    public bool IsSliding => _isSliding;

    /// <summary>
    /// How much the edge of the blade counts. Not at all while the bat is guessed, slides or has only just jumped to its
    /// controller: then it is off by more than the edge is wide.
    /// </summary>
    public double Lean(HelpLevel help) => IsGuessed || IsSliding || IsComingBack ? 0.0 : TennisNumbers.Lean(help);

    /// <summary>False while it stands still.</summary>
    public bool MayStrike { get; private set; }

    /// <summary>1: drawn full, 0.5: lost.</summary>
    public double Solid { get; private set; } = 1.0;

    /// <summary>Metres that the bat trembles while it is only held. 0: not known.</summary>
    public double Trembles => _arm.Jitter;

    /// <summary>Forgets where the bat was. What was lost before is still known to <see cref="LostWithin"/>.</summary>
    public void Restart()
    {
        _shownCount = _seenCount = _doubts = _isNewFor = 0;
        _arm.Restart();
        _isLost = _isSliding = _hasJumped = false;
        IsGuessed = MayStrike = false;
        Solid = 1.0;
    }

    /// <summary>Once a frame. pose: what is shown and what strikes; Speed and Turning are left to <see cref="Swing"/>.</summary>
    /// <param name="isNewPath">
    /// Call <see cref="Swing.Restart"/> first: the bat jumped, tracking came back too far off, or the bat stands still.
    /// </param>
    public void Take(double shown, in RawBat raw, out BatPose pose, out bool isNewPath)
    {
        bool isSeen = raw.IsValid && IsNumber(raw);
        KeepLoss(shown, isSeen);
        double since = _shownCount > 0 ? Math.Max(0.0, shown - _shown.Time) : 0.0;
        isNewPath = false;
        IsGuessed = false;
        MayStrike = true;
        Moment now = _shown;
        now.Time = shown;
        if (isSeen)
        {
            now = Follow(shown, raw, since, ref isNewPath);
        }
        else if (_shownCount == 0)
        {
            _arm.Restart();
            // Never seen since the start. It is drawn where the controller was last, and is no bat yet.
            pose = new BatPose { Place = IsNumber(raw) ? raw.Place : default, Way = IsNumber(raw) ? raw.Way.Even() : Rot.None };
            isNewPath = true;
            MayStrike = false;
            Solid = Faded;
            return;
        }
        else
        {
            if (!_isLost)
            {
                _isLost = true;
                _isSliding = false;
                Pace(out _speed, out _turning);
            }
            IsGuessed = MayStrike = shown - _seen.Time <= TennisNumbers.GoOn;
            isNewPath = !IsGuessed;
            if (IsGuessed)
            {
                now = GoneOn(shown, since);
            }
        }
        Fade(since, isSeen || IsGuessed);
        if (isNewPath)
        {
            _shownCount = 0;
        }
        _shownBefore = _shown;
        _shown = now;
        _shownCount = Math.Min(2, _shownCount + 1);
        pose = new BatPose { Place = now.Place, Way = now.Way };
    }

    // The controller is seen.
    private Moment Follow(double shown, in RawBat raw, double since, ref bool isNewPath)
    {
        var now = new Moment { Time = shown, Place = raw.Place, Way = raw.Way.Even() };
        _isNewFor = Math.Max(0, _isNewFor - 1);
        if (_shownCount == 0)
        {
            isNewPath = true;
        }
        else if (_isLost)
        {
            if (shown - _seen.Time > ShortGap)
            {
                _arm.Restart();
            }
            Moment bat = shown - _seen.Time <= TennisNumbers.GoOn ? GoneOn(shown, since) : _shown;
            if ((bat.Place - now.Place).Len > TennisNumbers.FarOff)
            {
                isNewPath = true;
            }
            else
            {
                _isSliding = true;
                _slideFrom = shown;
                _slidePlace = bat.Place - now.Place;
                _slideTurn = bat.Way.After(now.Way.Back()).ToVector();
            }
            _seenCount = 0; // What it did in between isn't known, so there is no speed to compare with.
        }
        else if (IsJump(now))
        {
            isNewPath = true;
            _hasJumped = true;
            _doubts++;
        }
        else
        {
            _doubts = 0;
            _hasJumped = false;
        }
        _isLost = false;
        if (isNewPath)
        {
            _isSliding = false;
            _seenCount = 0;
            _isNewFor = _shownCount > 0 ? NewFor : 0;
            _arm.Restart();
        }
        var arm = new BatPose { Place = now.Place, Way = now.Way };
        _arm.Push(shown, ref arm, false);
        _seenBefore = _seen;
        _seen = now;
        _seenCount = Math.Min(2, _seenCount + 1);
        if (_isSliding)
        {
            double u = (shown - _slideFrom) / TennisNumbers.SlideBack;
            _isSliding = u < 1.0;
            if (_isSliding)
            {
                double left = 1.0 - u * u * (3.0 - 2.0 * u);
                _isAside = left * _slidePlace.Len > TennisNumbers.Aside || left * _slideTurn.Len > TennisNumbers.Askew;
                now.Place = V3.Add(now.Place, _slidePlace, left);
                now.Way = Rot.FromVector(_slideTurn * left).After(now.Way);
            }
        }
        return now;
    }

    /// <summary>
    /// For every contact that <see cref="Swing.Find"/> finds: the ball gets the speed of the arm. While the bat slides back,
    /// its shown way has the slide in it as well, and a ball got up to 7 m/s too much from that. As long as the controller
    /// was never lost, the two are the same, to the last bit.
    /// </summary>
    /// <returns>False when the arm itself doesn't move towards the ball.</returns>
    public bool GiveArmSpeed(ref Contact contact)
    {
        if (_arm.HasPath && !IsGuessed)
        {
            _arm.GiveSpeed(ref contact);
        }
        return contact.Impact > 0.0;
    }

    // A place that no arm could have reached since the last picture.
    private bool IsJump(in Moment now)
    {
        double length = now.Time - _seen.Time;
        if (_seenCount == 0 || !(length > 1e-4))
        {
            return false;
        }
        if (_seenCount == 1)
        {
            // Right after a jump the way back would look like a fast stroke, so one more look is taken.
            double most = _hasJumped && _doubts < MostDoubts ? 0.0 : TennisNumbers.MaxBatSpeed * length;
            return (now.Place - _seen.Place).Len > Math.Max(TennisNumbers.FarOff, most);
        }
        double earlier = _seen.Time - _seenBefore.Time;
        V3 speed = (_seen.Place - _seenBefore.Place) * (1.0 / earlier), expected = V3.Add(_seen.Place, speed, length);
        double pull = HardestPull + V3.Dot(speed, speed) / ShortestArm;
        return (now.Place - expected).Len > Math.Max(TennisNumbers.FarOff, 0.5 * pull * length * (length + earlier));
    }

    // How the bat moved between its last two pictures.
    private void Pace(out V3 speed, out V3 turning)
    {
        speed = turning = default;
        double length = _shown.Time - _shownBefore.Time;
        if (_shownCount < 2 || !(length > 1e-4))
        {
            return;
        }
        speed = AtMost((_shown.Place - _shownBefore.Place) * (1.0 / length), TennisNumbers.MaxBatSpeed);
        turning = AtMost(_shown.Way.After(_shownBefore.Way.Back()).ToVector() * (1.0 / length), TennisNumbers.MaxTurning);
    }

    private Moment GoneOn(double shown, double since) => new Moment
    {
        Time = shown,
        Place = V3.Add(_shown.Place, _speed, since),
        Way = Rot.FromVector(_turning * since).After(_shown.Way).Even(),
    };

    private void Fade(double since, bool isThere)
    {
        double step = since / FadeTime * (1.0 - Faded);
        Solid = isThere ? Math.Min(1.0, Solid + step) : Math.Max(Faded, Solid - step);
    }

    private static V3 AtMost(V3 v, double most)
    {
        double size = v.Len;
        return size > most ? v * (most / size) : v;
    }

    private static bool IsNumber(in RawBat raw)
    {
        double sum = raw.Place.x + raw.Place.y + raw.Place.z + raw.Way.x + raw.Way.y + raw.Way.z + raw.Way.w;
        return !double.IsNaN(sum) && !double.IsInfinity(sum);
    }

    // ---------- How long it was lost ----------

    private void KeepLoss(double shown, bool isSeen)
    {
        if (isSeen == !_isLossOpen)
        {
            return;
        }
        if (_isLossOpen)
        {
            _lostTo[(_losses - 1) % Kept] = shown;
        }
        else
        {
            _lostFrom[_losses % Kept] = shown;
            _losses++;
        }
        _isLossOpen = !_isLossOpen;
    }

    /// <summary>How long tracking was missing in the last so many seconds.</summary>
    public double LostWithin(double shown, double seconds)
    {
        double sum = 0.0, start = shown - seconds;
        for (int i = Math.Max(0, _losses - Kept); i < _losses; i++)
        {
            bool isOpen = _isLossOpen && i == _losses - 1;
            double from = Math.Max(start, _lostFrom[i % Kept]), to = isOpen ? shown : Math.Min(shown, _lostTo[i % Kept]);
            sum += Math.Max(0.0, to - from);
        }
        return sum;
    }
}
