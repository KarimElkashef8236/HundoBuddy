namespace HundoBuddy.Tennis;

/// <summary>A ball leaves a bat. The one who struck it hands the word to the other with it.</summary>
internal struct HitMessage
{
    public byte N;
    /// <summary>The unpacked numbers. By isn't sent: it is the sender.</summary>
    public Launch Launch;
    /// <summary>Seconds. How long the ball that was struck had been flying, and how long ago the contact was when this was sent.</summary>
    public double BeforeTime, Age;
    /// <summary>How the flight ends as far as the hitter is concerned, 0 to 9.</summary>
    public byte Card;
    /// <summary>Metres a second across the face, for the sound.</summary>
    public byte Impact;
    public bool WasNotReady;
}

/// <summary>A rally is over. From the PC with the word.</summary>
internal struct EndMessage
{
    public byte N;
    /// <summary>How many events of the last hit's card came before the deciding one.</summary>
    public byte Passed;
    public byte Excuse, Breach;
    public Fact Fact;
    public Side Who;
    public bool IsOverTable, WouldLand, IsTossed;
    public Call Call;
    public uint WorldSeconds, Checksum;
    public V3 Where;
}

internal enum RuleKind : byte { None, Next, Again, Ready, Pause, Clear, Fix, Stop, TakeBall }

/// <summary>Everything else that changes the match. From the PC with the word.</summary>
internal struct RuleMessage
{
    public byte N, Why, AskNumber;
    public RuleKind What;
    public Side Who, AskBy;
    public FixTo Fix;
    public bool IsAgreed;
    public uint WorldSeconds, Checksum;
}

internal enum AskKind : byte { None, Pause, Clear, Ready, Fix, Stop, TakeBall, Agree, Withdraw }

/// <summary>A wish. It changes nothing until the PC with the word makes a rule of it.</summary>
internal struct AskMessage
{
    public byte Number, Why;
    /// <summary>Agree and Withdraw: the number of the ask they are about. All others: n of the last message the asker had seen.</summary>
    public byte About;
    public AskKind What;
    public FixTo Fix;
}

/// <summary>A sign of life every two seconds, to compare the match and to measure the way there and back.</summary>
internal struct BeatMessage
{
    public byte N, Rate;
    public uint Checksum, Stamp, Echo;
    /// <summary>Seconds the echoed stamp was kept here.</summary>
    public double Held;
}

/// <summary>
/// The last three are for who looks on, and 0.9.0 doesn't hear them: "I look on" with MatchId as the player, the answer to
/// "Play me", and that wish itself. See TennisTalk.Crowd.cs and StepIn.
/// </summary>
internal enum TableKind : byte { None, Hello, Join, Leave, Offer, No, Start, Yes, Gone, LooksOn, PlayMe, WantsIn }

/// <summary>Who has a table, who takes a bat, and how a match begins.</summary>
internal struct TableMessage
{
    public TableKind What;
    /// <summary>Codec.Version. 0 is sent as that. With any other one, nothing but this and What is filled in.</summary>
    public byte Version;
    public byte Spot;
    /// <summary>Of the match that Start begins.</summary>
    public byte Round;
    public Side Side;
    public bool DoesAsk;
    public MatchRules Rules;
    public HelpLevel Help;
    public uint MatchId, KeptMatch;
}

internal struct BatMessage
{
    public BatPose Pose;
    public bool IsTracked, IsReady, IsLeft;
    public Rubbers Bat;
    /// <summary>Held like a pen. Like two different rubbers, this is only for a friend with 0.8.0.</summary>
    public bool IsPen;
    public byte Sequence;
}

/// <summary>The server's free hand and the ball in it or above it.</summary>
internal struct HandMessage
{
    public V3 Palm, Ball, BallSpeed;
    public BallHand State;
}

internal enum CopyKind : byte { None, Hit, End, Rule }

/// <summary>The double that goes with every stream packet: a whole number below 2^53, which a double holds exactly.</summary>
internal struct StreamHead
{
    private const double Limit = 9007199254740992.0; // 2^53
    private const double AgeSteps = 2000.0;
    private const uint LongAgo = 8191;

    /// <summary>The sender's shown time of this pose, see Codec.StampOf.</summary>
    public uint Stamp;
    /// <summary>Of the ball that flies in the sender's picture, 0: none. Also n of a HIT copy.</summary>
    public byte N;
    /// <summary>Seconds since that ball's time 0 in the sender's picture. 4 or more: long ago.</summary>
    public double BallAge;
    /// <summary>What entry 6 is.</summary>
    public CopyKind Copy;

    public readonly double Pack()
    {
        double steps = System.Math.Floor(BallAge * AgeSteps + 0.5);
        uint age = steps >= 4.0 * AgeSteps || double.IsNaN(steps) ? LongAgo : steps > 0.0 ? (uint)steps : 0u;
        ulong number = (Stamp & Codec.StampMask) | (ulong)N << 30 | (ulong)age << 38 | (ulong)((uint)Copy & 3) << 51;
        return number;
    }

    public static bool TryRead(double number, out StreamHead head)
    {
        head = default;
        if (!(number >= 0.0 && number < Limit) || (ulong)number != number)
        {
            return false;
        }
        ulong bits = (ulong)number;
        head.Stamp = (uint)bits & Codec.StampMask;
        head.N = (byte)(bits >> 30);
        head.BallAge = (uint)(bits >> 38 & LongAgo) / AgeSteps;
        head.Copy = (CopyKind)(bits >> 51);
        return true;
    }
}
