namespace HundoBuddy.Tennis;

/// <summary>The way to the friend's match.</summary>
internal interface ITennisLink
{
    /// <summary>Arrives for sure, and in order.</summary>
    /// <param name="isUrgent">Send it now, and don't wait for more.</param>
    void Event(byte type, byte data, in Seven floats, bool isUrgent);

    /// <summary>May get lost.</summary>
    void Stream(double head, in Seven bat, bool hasCopy, in Seven copy, bool hasHand, in Seven hand);

    /// <summary>The whole match as text. Only the newest one counts.</summary>
    void Sheet(string text);
}

/// <summary>What the player's hands do in one frame.</summary>
internal struct FrameInput
{
    /// <summary>Seconds: the clock, and the moment for which this frame is drawn.</summary>
    public double Now, Shown;

    /// <summary>As measured. The match works out what is shown and what strikes.</summary>
    public RawBat Bat;

    /// <summary>After a blink, a long frame, a pause, or when the bat was just taken.</summary>
    public bool IsNewPath;
    public FreeHand Hand;
    public bool BatTrigger;

    /// <summary>The bat is in the left hand. Only for the friend's picture.</summary>
    public bool IsLeft;

    /// <summary>No card, no menu, not on "Bat sits wrong" or "Wrong call?".</summary>
    public bool IsReady;
    public double WorldSeconds;

    /// <summary>Frames a second.</summary>
    public int Rate;
}

/// <summary>What is drawn in one frame.</summary>
internal struct Picture
{
    /// <summary>Draw this one, not the controller.</summary>
    public BatPose MyBat;

    /// <summary>1: full. 0.5: lost.</summary>
    public double MyBatSolid;
    public bool HasBall;
    public V3 Ball, BallSpeed, BallSpin;

    /// <summary>In my hand or in the friend's.</summary>
    public bool IsBallHeld;
    public bool HasFriendBat, IsFriendFresh, IsFriendLeft;
    public BatPose FriendBat;
    public BatKind FriendBatKind;
    public bool HasFriendPalm;
    public V3 FriendPalm;

    /// <summary>
    /// For the page with the numbers. Seconds from my hit until I see his picture of it, how fast my ball flies on its way
    /// to him, and how far the last ball was from where it really started, in metres.
    /// </summary>
    public double RoundTrip, OutgoingRate, LastGap;
    public int FriendRate;

    /// <summary>Nothing came from the friend for 3 s, and for 8 s.</summary>
    public bool IsWaiting, IsCut;

    /// <summary>"Late ball" on the board: a miss will be a let.</summary>
    public bool IsLateBall;
}

internal enum NewsKind : byte
{
    MyStroke, MyStrokeSoon, FriendStroke, TableBounce, EdgeBounce, NetTouch, FloorBounce, BallTaken, BallThrown,
    Call, GameEnd, MatchEnd, EndsChange, FriendAsks, Silence,
}

/// <summary>
/// Something to hear, feel or show. MyStrokeSoon is a sound only. Silence: the bounce or stroke that was told for this
/// moment doesn't happen.
/// </summary>
internal struct News
{
    public NewsKind Kind;

    /// <summary>Shown time. May lie up to 120 ms ahead.</summary>
    public double At;
    public V3 Place;

    /// <summary>Metres a second against what was met.</summary>
    public double Strength;
    public bool IsRim;

    /// <summary>Spin of the ball, turns a second.</summary>
    public double Turns;

    /// <summary>Game and match: For is who won it. FriendAsks: For is who shall get the point.</summary>
    public Call Call;
}
