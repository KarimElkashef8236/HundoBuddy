using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>A ball at one moment of a shot, for drawing it.</summary>
internal struct BallView
{
    /// <summary>Its middle, in the axes of the table.</summary>
    public V3 Place;
    /// <summary>How it has turned. Only a picture: the two PCs needn't have the same.</summary>
    public Rot Way;
    /// <summary>In the picture. A potted ball is until it has fallen out of sight, one off the table until it is on the floor.</summary>
    public bool IsThere;
}

/// <summary>
/// One shot, worked out ahead. It is computed in small pieces, much faster than it is shown, and kept as a film. So the
/// sounds of a contact are known before it is seen, and the friend's result is there before the balls lie still.
///
/// A further touch of the tip bends the film from that moment on. The log of the referee can't go back in time, so after
/// a touch it hears the whole shot again, once the film is done.
///
/// There is one such object for the table, and it is used again for every shot. Nothing is allocated after it was made.
/// </summary>
internal sealed class PoolRun
{
    /// <summary>Touches in one shot. A slow push has a dozen.</summary>
    public const int MostTouches = 64;

    private const int MostFrames = 16384, Balls = PoolBalls.Most, Numbers = 7, MostGiven = 256;
    private const int Longest = 60000;           // Ticks. No shot has ever taken longer than 42 s; this one is broken.
    private const double Spacing = 0.002;        // Seconds between two pictures of the film at least.
    private const double LeadTime = 0.5;         // Seconds before the end in which balls are led to the friend's result.
    private const double BendTime = 0.1;         // Seconds in which what was drawn is led to a film that a touch has bent.
    private const double OutOfSight = -0.25;     // Metres. Deeper in the pocket nobody sees the ball any more.
    private const double Gone = -9;              // Written into the film as the height of a ball that isn't in the picture.

    private readonly PoolShot _shot = new(true), _again = new(false);
    private readonly PoolTouch[] _touches = new PoolTouch[MostTouches];
    private readonly float[] _times = new float[MostFrames], _film = new float[MostFrames * Balls * Numbers];
    private readonly Rot[] _ways = new Rot[Balls];
    private readonly double[] _leftAt = new double[Balls];
    private readonly PoolLayout _from = new(), _end = new(), _truth = new();
    private readonly ShotNote[] _given = new ShotNote[MostGiven];
    private readonly BallView[] _drawn = new BallView[Balls];
    private readonly V3[] _bend = new V3[Balls], _bendTurn = new V3[Balls];

    private TableSize _table;
    private TableBody _body;
    private PoolStrike _strike;
    private ShotLog _log;
    private uint _there;
    private int _touchCount, _frames, _seen, _nextNote, _logged, _givenCount;
    private double _lastFrame, _drawnAt, _bentAt;
    private bool _isLed, _isFilmed, _hasLogMissed, _isBent;

    /// <summary>All balls lie still, and <see cref="End"/> can be read. A touch makes it false again.</summary>
    public bool IsDone { get; private set; } = true;

    /// <summary>Seconds up to which it is worked out. When it is done, that is how long the shot takes.</summary>
    public double Known => _lastFrame;

    /// <summary>Where the balls lie afterwards. Potted ones and those on the floor aren't on it.</summary>
    public PoolLayout End => _end;

    /// <summary>Balls that lie on a rail or on the floor. They have left the table.</summary>
    public uint Off { get; private set; }

    /// <summary>How often the tip has met the cue ball until now. More than once is a push or a double hit.</summary>
    public int Touches => Watched.Touches;

    /// <summary>The tip has slipped off the ball at the strike.</summary>
    public bool IsMiscue => Watched.IsMiscue;

    /// <summary>The pocket a ball fell into, or -1.</summary>
    public int PocketOf(int ball) => Ball(ball).Pocket;

    /// <summary>
    /// The ball itself, for the log that watches while <see cref="Work"/> goes on: ask anew in every step. Nobody may
    /// change it.
    /// </summary>
    public PoolBall Ball(int ball) => Watched.Balls[ball];

    /// <summary>The shot that is worked on, and that the log sees: after a touch, once the film is done, that is the second pass.</summary>
    internal PoolShot Watched => _isFilmed && _hasLogMissed && _log != null ? _again : _shot;

    /// <summary>
    /// A new shot. Both PCs give the same numbers and get the same film, bit for bit.
    /// </summary>
    /// <param name="log">Hears of everything that the referee wants to know. Null: nobody asks.</param>
    public void Start(TableSize table, ClothSpeed cloth, PoolLayout from, in PoolStrike strike, ShotLog log)
    {
        _table = table;
        _body = TableBodies.Of(table, cloth);
        _strike = strike;
        _log = log;
        _from.CopyFrom(from);
        _there = from.On;
        _touchCount = _seen = _nextNote = _givenCount = 0;
        _drawnAt = double.NegativeInfinity;
        _isLed = _isBent = _hasLogMissed = false;
        Begin();
        TellStart();
    }

    /// <summary>The film from its first picture.</summary>
    private void Begin()
    {
        _shot.Start(_table, _body, _from, in _strike);
        _frames = 0;
        _isFilmed = IsDone = false;
        Off = 0;
        for (int i = 0; i < Balls; i++)
        {
            _ways[i] = Rot.None;
            _leftAt[i] = double.NaN;
        }
        Film(0);
    }

    /// <summary>Goes on by so many steps at most. One takes a few millionths of a second, in a break up to 0.2 ms.</summary>
    /// <returns>True once the shot is known to its end.</returns>
    public bool Work(int steps)
    {
        for (; steps > 0 && !IsDone; steps--)
        {
            if (!_isFilmed)
            {
                StepFilm();
            }
            else
            {
                StepLog();
            }
        }
        return IsDone;
    }

    private void StepFilm()
    {
        bool goesOn = GoOn(_shot);
        if (!_hasLogMissed)
        {
            Tell(_shot);
        }
        if (!goesOn)
        {
            EndFilm();
            if (_hasLogMissed && _log != null)
            {
                _again.Start(_table, _body, _from, in _strike);
                TellStart();
            }
            else
            {
                Finish();
            }
            return;
        }
        bool isKept = _shot.WantsToKeep;
        if ((isKept && _shot.Time > _lastFrame) || _shot.Time - _lastFrame >= (_frames < MostFrames / 2 ? Spacing : 4 * Spacing))
        {
            Film(_shot.Time);
        }
        if (isKept)
        {
            _shot.Keep(_frames);
        }
    }

    private void StepLog()
    {
        bool goesOn = GoOn(_again);
        Tell(_again);
        if (!goesOn)
        {
            Finish();
        }
    }

    private bool GoOn(PoolShot shot)
    {
        if (shot.Sim.Tick < Longest && shot.Step(_touches, _touchCount))
        {
            return true;
        }
        shot.Sim.EndNotes();
        return false;
    }

    private void Finish()
    {
        IsDone = true;
        _log?.Finish();
    }

    // ---------- The log of the referee ----------

    private void TellStart()
    {
        _logged = 0;
        _log?.Start(_table, _from, this);
    }

    private void Tell(PoolShot shot)
    {
        if (_log == null)
        {
            return;
        }
        for (int ready = shot.Sim.Ready; _logged < ready; _logged++)
        {
            _log.Hear(in shot.Sim.Notes[_logged]);
        }
        _log.Look(shot.Time);
    }

    // ---------- A further touch ----------

    /// <summary>
    /// The tip meets the cue ball again. The film goes back to that moment, the cue is put there, and it goes on from
    /// there. The same touches give the same film on both PCs, bit for bit, in whatever order they arrive and however
    /// late, and one that arrives twice counts once. What was drawn is led to the new film within a tenth of a second.
    /// <see cref="IsDone"/> is false again after it, and the log hears the whole shot once more.
    /// </summary>
    /// <returns>False when it can't be: there is no shot, or it has had too many already.</returns>
    public bool Touch(in PoolTouch touch)
    {
        int at = _touchCount;
        while (at > 0 && _touches[at - 1].CompareTo(in touch) > 0)
        {
            at--;
        }
        if (at > 0 && _touches[at - 1].CompareTo(in touch) == 0)
        {
            return true;
        }
        if (_frames == 0 || _touchCount == MostTouches)
        {
            return false;
        }
        Array.Copy(_touches, at, _touches, at + 1, _touchCount - at);
        _touches[at] = touch;
        _touchCount++;
        _hasLogMissed = true;
        _isLed = false; // Where the balls were led to belonged to the old end.
        if (_shot.GoBack(touch.Time, _touches, _touchCount, out int pictures))
        {
            _frames = pictures;
            _lastFrame = _shot.Time;
            _isFilmed = IsDone = false;
            Off = 0;
            for (int i = 0, from = (_frames - 1) * Balls * Numbers; i < Balls; i++, from += Numbers)
            {
                _ways[i] = new Rot(_film[from + 3], _film[from + 4], _film[from + 5], _film[from + 6]);
                _leftAt[i] = _shot.Balls[i].Mode < BallMode.Down ? double.NaN : _leftAt[i];
            }
        }
        else
        {
            Begin();
        }
        TakeBackNotes();
        Bend(touch.Seconds);
        return true;
    }

    /// <summary>
    /// The film is new from the touch on, but a picture of the old one is on the screen, up to half a second further when
    /// the touch comes from the friend. From here on each ball is drawn a little beside its place, less and less.
    /// </summary>
    private void Bend(double from)
    {
        while (!_isFilmed && Known < Math.Max(from, _drawnAt))
        {
            StepFilm();
        }
        _isBent = _drawnAt > double.NegativeInfinity;
        if (!_isBent)
        {
            return; // Nobody has seen anything of it.
        }
        _bentAt = _drawnAt;
        for (int i = 0; i < Balls; i++)
        {
            BallView old = _drawn[i];
            Look(_bentAt, i, out BallView now);
            bool isBoth = old.IsThere && now.IsThere;
            _bend[i] = isBoth ? old.Place - now.Place : default;
            _bendTurn[i] = isBoth ? old.Way.After(now.Way.Back()).ToVector() : default;
        }
    }

    // ---------- The film ----------

    private void Film(double time)
    {
        double seconds = time - _lastFrame;
        _frames = Math.Min(_frames, MostFrames - 1); // Never full, but if it is, the end is more important than the way there.
        _times[_frames] = (float)time;
        for (int i = 0, at = _frames * Balls * Numbers; i < Balls; i++, at += Numbers)
        {
            PoolBall ball = _shot.Balls[i];
            double x = ball.x, y = ball.y, z = ball.z;
            if (ball.Mode >= BallMode.Down)
            {
                Fall(ball, i, time, ref x, ref y, ref z);
            }
            else if (_frames > 0 && ball.Mode != BallMode.Rest)
            {
                _ways[i] = Turning(new V3(ball.wx, ball.wy, ball.wz) * seconds).After(_ways[i]).Even();
            }
            _film[at] = (float)x;
            _film[at + 1] = (float)y;
            _film[at + 2] = (float)z;
            _film[at + 3] = (float)_ways[i].x;
            _film[at + 4] = (float)_ways[i].y;
            _film[at + 5] = (float)_ways[i].z;
            _film[at + 6] = (float)_ways[i].w;
        }
        _lastFrame = time;
        _frames++;
    }

    /// <summary>
    /// The same as Rot.FromVector to a millionth. A break has 20,000 of these, and sine and cosine of small angles cost
    /// a tenth of all its time.
    /// </summary>
    private static Rot Turning(V3 turn)
    {
        double half2 = 0.25 * (turn.x * turn.x + turn.y * turn.y + turn.z * turn.z);
        if (half2 > 0.06)
        {
            return Rot.FromVector(turn);
        }
        double share = 0.5 - half2 * (1.0 / 12.0 - half2 / 240.0);
        return new Rot(turn.x * share, turn.y * share, turn.z * share, 1.0 - half2 * (0.5 - half2 / 24.0));
    }

    /// <summary>The physics lets go of a ball that is lost. In the picture it falls on until nobody sees it.</summary>
    private void Fall(PoolBall ball, int number, double time, ref double x, ref double y, ref double z)
    {
        if (!PoolBalls.Has(_there, number))
        {
            z = Gone;
            return;
        }
        if (double.IsNaN(_leftAt[number]))
        {
            _leftAt[number] = time;
        }
        if (ball.Mode == BallMode.Off && ball.Speed == 0)
        {
            return; // It lies on the rail.
        }
        double seconds = time - _leftAt[number], lowest = ball.Mode == BallMode.Down ? OutOfSight : _body.R - TablePlan.Of(_table).BedHeight;
        z += (ball.vz - 0.5 * PoolSim.G * seconds) * seconds;
        if (ball.Mode == BallMode.Off)
        {
            x += ball.vx * seconds;
            y += ball.vy * seconds;
        }
        z = z > lowest ? z : Gone;
    }

    /// <summary>The last pictures: a ball that has just been lost falls on after all the others lie still.</summary>
    private void EndFilm()
    {
        Film(_shot.Time);
        for (int more = 0; more < 500 && IsFalling(); more++)
        {
            Film(_lastFrame + Spacing);
        }
        _isFilmed = true;
        _end.Clear();
        for (int i = 0; i < Balls; i++)
        {
            PoolBall ball = _shot.Balls[i];
            if (!PoolBalls.Has(_there, i) || ball.Mode == BallMode.Down)
            {
                continue;
            }
            if (ball.Mode == BallMode.Off || ball.zb > 0)
            {
                Off |= PoolBalls.Bit(i);
            }
            else
            {
                _end.Put(i, ball.x, ball.y);
            }
        }
    }

    private bool IsFalling()
    {
        for (int i = 0, at = (_frames - 1) * Balls * Numbers + 2; i < Balls; i++, at += Numbers)
        {
            PoolBall ball = _shot.Balls[i];
            if (ball.Mode >= BallMode.Down && _film[at] > Gone && (ball.Mode == BallMode.Down || ball.Speed > 0))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The friend's PC says where the balls really lie. Those that lie elsewhere here are led there in the last half
    /// second of the film, or in half a second from now when that is over.
    /// </summary>
    public void Lead(PoolLayout truth)
    {
        _truth.CopyFrom(truth);
        _isLed = true;
    }

    /// <summary>
    /// The balls at a time of the shot, for the picture and for nothing else: what was drawn last is where a touch has to
    /// lead away from. Before its start they lie as they did, and after its end as they do then.
    /// </summary>
    /// <param name="views">One for each ball, by its number.</param>
    public void At(double time, BallView[] views)
    {
        if (_frames == 0)
        {
            return;
        }
        double lead = _isLed && IsDone ? Math.Max(0, Math.Min(1, (time - Known + LeadTime) / LeadTime)) : 0;
        double bent = _isBent ? (time - _bentAt) / BendTime : 1;
        _isBent &= bent < 1;
        for (int i = 0; i < Balls; i++)
        {
            Look(time, i, out BallView view);
            if (bent < 1 && view.IsThere)
            {
                double share = bent <= 0 ? 1 : 1 - bent * bent * (3 - 2 * bent);
                view.Place = V3.Add(view.Place, _bend[i], share);
                view.Way = Rot.FromVector(_bendTurn[i] * share).After(view.Way).Even();
            }
            if (lead > 0)
            {
                Led(i, lead * lead * (3 - 2 * lead), ref view);
            }
            views[i] = _drawn[i] = view;
        }
        _drawnAt = time;
    }

    /// <summary>
    /// Where the cue ball is in the film at a time, for whoever looks whether the tip has caught it. The drawn ball isn't
    /// quite there for a tenth of a second after a touch.
    /// </summary>
    public V3 CueBall(double time)
    {
        if (_frames == 0)
        {
            return default;
        }
        Look(time, PoolBalls.Cue, out BallView view);
        return view.Place;
    }

    /// <summary>A ball in the film as it is now.</summary>
    private void Look(double time, int ball, out BallView view)
    {
        float at = (float)Math.Max(0, Math.Min(time, _times[_frames - 1]));
        if (_seen >= _frames || _times[_seen] > at)
        {
            _seen = 0;
        }
        while (_seen + 1 < _frames && _times[_seen + 1] <= at)
        {
            _seen++;
        }
        int next = Math.Min(_seen + 1, _frames - 1), a = (_seen * Balls + ball) * Numbers, b = (next * Balls + ball) * Numbers;
        double length = _times[next] - _times[_seen], share = length > 0 ? (at - _times[_seen]) / length : 0;
        view.IsThere = _film[a + 2] > Gone;
        if (view.IsThere && _film[b + 2] <= Gone)
        {
            b = a;
        }
        view.Place = new V3(Mix(a, b, share), Mix(a + 1, b + 1, share), Mix(a + 2, b + 2, share));
        view.Way = new Rot(Mix(a + 3, b + 3, share), Mix(a + 4, b + 4, share), Mix(a + 5, b + 5, share), Mix(a + 6, b + 6, share)).Even();
    }

    private void Led(int ball, double share, ref BallView view)
    {
        bool isThere = PoolBalls.Has(_truth.On, ball);
        if (isThere && view.IsThere)
        {
            var truth = new V3(_truth.XOf(ball), _truth.YOf(ball), _body.R);
            view.Place = V3.Add(view.Place, truth - view.Place, share);
        }
        else if (share >= 0.5)
        {
            view.IsThere = isThere;
            view.Place = new V3(_truth.XOf(ball), _truth.YOf(ball), _body.R);
        }
    }

    private double Mix(int a, int b, double share) => _film[a] + (_film[b] - _film[a]) * share;

    // ---------- What is heard ----------

    /// <summary>
    /// The next contact up to a time of the shot, each one once. For the sounds, which are ordered ahead. After a touch
    /// the contacts of the new film come, but not those again that sounded the same in the old one.
    /// </summary>
    public bool TryNote(double until, out ShotNote note)
    {
        while (_frames > 0 && _nextNote < _shot.Sim.Ready && _shot.Sim.Notes[_nextNote].Time <= until)
        {
            note = _shot.Sim.Notes[_nextNote++];
            if (!WasGiven(in note))
            {
                return true;
            }
        }
        note = default;
        return false;
    }

    /// <summary>The film has gone back: whatever of it has been given out already is remembered.</summary>
    private void TakeBackNotes()
    {
        // The notes behind the end of the list are still those of the old film.
        for (int i = _shot.Sim.NoteCount; i < _nextNote && _givenCount < MostGiven; i++)
        {
            _given[_givenCount++] = _shot.Sim.Notes[i];
        }
        _nextNote = Math.Min(_nextNote, _shot.Sim.NoteCount);
    }

    private bool WasGiven(in ShotNote note)
    {
        for (int i = 0; i < _givenCount; i++)
        {
            bool isCue = note.Kind == NoteKind.Cue || note.Kind == NoteKind.Free;
            if (_given[i].Kind == note.Kind && _given[i].A == note.A && (isCue || _given[i].B == note.B)
                && Math.Abs(_given[i].Time - note.Time) < (isCue ? 0.002 : 0.05))
            {
                _given[i] = _given[--_givenCount];
                return true;
            }
        }
        return false;
    }
}
