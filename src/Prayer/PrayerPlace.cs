using System;

namespace HundoBuddy.Prayers;

/// <summary>A city. No more exact than about a kilometre: the sun doesn't mind, and nobody has to know more.</summary>
internal sealed class PrayerPlace
{
    public readonly string Name;
    public readonly double Latitude, Longitude;

    /// <summary>Its two letters, such as GB. Null when they aren't known.</summary>
    public readonly string Country;

    private PrayerPlace(string name, double latitude, double longitude, string country)
    {
        Name = name;
        Country = country;
        Latitude = latitude;
        Longitude = longitude;
    }

    /// <summary>Null when it isn't a place on earth, or has no name to ask you about.</summary>
    public static PrayerPlace Make(string name, double latitude, double longitude, string country = null)
    {
        name = name?.Trim();
        country = country is { Length: 2 } ? country.ToUpperInvariant() : null;
        return string.IsNullOrEmpty(name) || !(Math.Abs(latitude) <= 90) || !(Math.Abs(longitude) <= 180) ? null
            : new PrayerPlace(name.Length > 120 ? name.Substring(0, 120) : name, Rounded(latitude), Rounded(longitude), country);
    }

    /// <summary>To about a kilometre. Never 0: the service takes that for a missing number and refuses it.</summary>
    private static double Rounded(double degrees) => Math.Round(degrees, 2) is var round && round == 0 ? 0.01 : round;

    /// <summary>Within about 20 kilometres. The times differ by a minute at the most.</summary>
    public bool IsNear(PrayerPlace other)
    {
        double around = Math.Cos(Latitude * Math.PI / 180), east = Math.Abs(Longitude - other.Longitude);
        return Math.Abs(Latitude - other.Latitude) < 0.18 && Math.Min(east, 360 - east) * around < 0.18;
    }

    public bool IsAt(PrayerPlace other) => other != null && other.Latitude == Latitude && other.Longitude == Longitude;
}
