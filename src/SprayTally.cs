namespace HundoBuddy;

/// <summary>
/// Adds up what you spray on one fire, and says when it is time to tell the others, and how much.
///
/// Nitrox waits until you have sprayed 5, a third of a new fire, but then sends only the last drop, about 0.2. This
/// sends everything, a few times a second. That a fire is out is told once, whatever was sprayed before.
/// </summary>
internal sealed class SprayTally
{
    /// <summary>What Nitrox sends for a fire that is out. Far more than any fire has.</summary>
    internal const float Out = 10000f;
    /// <summary>What an unmodified Nitrox has counted whenever it sends its last drop.</summary>
    internal const float StockShare = 5f;
    /// <summary>
    /// The smallest amount this sends. One frame of spraying is less at anything above 20 frames a second, so anything
    /// smaller must be the last drop of an unmodified Nitrox.
    /// </summary>
    internal const float Least = 1f;
    internal const float Enough = 4f; // Five messages a second while you spray.
    internal const float Pause = 0.25f;

    private float _sum, _last;
    private bool _out, _told;

    public void Add(float amount, float now)
    {
        if (amount >= Out)
        {
            _out = true;
        }
        else if (amount > 0f)
        {
            _sum += amount;
            _last = now;
        }
    }

    /// <summary>The others know that this fire is out, so there is nothing more to say about it.</summary>
    public void KnownOut() => _told = true;

    /// <summary>How much to tell the others now, or 0.</summary>
    public float Take(float now)
    {
        if (_told)
        {
            return 0f;
        }
        if (_out)
        {
            _told = true;
            return Out;
        }
        if (_sum >= Enough || (_sum >= Least && now - _last >= Pause))
        {
            float amount = _sum;
            _sum = 0f;
            return amount;
        }
        return 0f;
    }

    /// <summary>What a message from another game stands for: all of it, or the 5 behind an unmodified Nitrox's last drop.</summary>
    internal static float Meant(float amount) => amount > 0f && amount < Least ? StockShare : amount;
}

/// <summary>
/// Who put out a fire: whoever sprayed it shortly before.
///
/// Each game has its own copy of the fire, and it can go out by your own last drop, by a friend's, or because he says that
/// his copy is out. Which of them comes first is chance. So the last drop doesn't tell who did it.
///
/// The ship's own fire suppression does it too, in every game at once, and nobody gets the credit for that.
/// </summary>
internal sealed class SprayTeam
{
    internal const float Shortly = 3f;
    /// <summary>What the ship gives a fire at once. By hand it is far less, in a slow frame and in a message, too.</summary>
    internal const float ShipsShare = 20f;

    private float _you = float.NegativeInfinity, _friend = float.NegativeInfinity;

    public void YouSpray(float amount, float now) => _you = amount < ShipsShare ? now : _you;

    public void FriendSprays(float amount, float now) => _friend = amount < ShipsShare ? now : _friend;

    public bool HasYou(float now) => now - _you < Shortly;

    public bool HasFriend(float now) => now - _friend < Shortly;
}
