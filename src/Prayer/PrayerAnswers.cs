using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace HundoBuddy.Prayers;

/// <summary>
/// The three questions that are asked on the internet, and how their answers are read. All three are free and want no
/// account, and none is told more than it needs:
///   GeoJS      in which city this PC seems to be. Asked once, after you said yes.
///   Open-Meteo where a city is whose name you typed. Asked when that guess was wrong.
///   AlAdhan    the times of prayer there. Asked once a day.
/// Whatever an answer lacks or has wrong is left out, so that a change on their side can't tell you a wrong time.
/// </summary>
internal static class PrayerAnswers
{
    /// <summary>Days that are asked for: yesterday, for an Isha after midnight, and a week ahead, for a day without internet.</summary>
    internal const int Before = 1, After = 7;

    private const int MostCities = 3;
    private const double Vague = 200; // Kilometres. Then it only knows the country, and answers with its middle.

    private static readonly CultureInfo Plain = CultureInfo.InvariantCulture; // The PC's own calendar may be the Hijri one.

    public const string Here = "https://get.geojs.io/v1/ip/geo.json";

    public static string City(string name) =>
        "https://geocoding-api.open-meteo.com/v1/search?count=10&language=en&format=json&name=" + Uri.EscapeDataString(name.Trim());

    /// <param name="way">Not Automatic. PrayerWays knows which one that is.</param>
    public static string Times(PrayerPlace place, DateTime today, PrayerWay way, AsrTime asr) =>
        string.Format(Plain, "https://api.aladhan.com/v1/calendar/from/{0:dd-MM-yyyy}/to/{1:dd-MM-yyyy}?latitude={2:0.##}&longitude={3:0.##}&method={5}&school={4}&iso8601=true",
            today.AddDays(-Before), today.AddDays(After), place.Latitude, place.Longitude, (int)asr,
            (int)way - 1);

    /// <summary>The city of this PC, or null when it doesn't know.</summary>
    public static PrayerPlace ReadHere(string text)
    {
        if (Parse(text) is not JObject answer || Text(answer, "city") is not string city || Number(answer, "accuracy") > Vague)
        {
            return null;
        }
        return Place(answer, city, Text(answer, "region"), Text(answer, "country"));
    }

    /// <summary>The places with that name, the likeliest first. Empty when there is none, null when that was no answer.</summary>
    public static List<PrayerPlace> ReadCities(string text)
    {
        if (Parse(text) is not JObject answer || answer["error"] != null)
        {
            return null;
        }
        var cities = new List<PrayerPlace>();
        foreach (JToken one in answer["results"] as JArray ?? new JArray())
        {
            // There are also parks, airports and mountains in it.
            if (one is JObject city && cities.Count < MostCities && Text(city, "feature_code")?.StartsWith("PPL", StringComparison.Ordinal) != false
                && Text(city, "name") is string name && Place(city, name, Text(city, "admin1"), Text(city, "country")) is PrayerPlace place)
            {
                cities.Add(place);
            }
        }
        return cities;
    }

    /// <summary>The days whose times can be used. Null when that was no answer.</summary>
    public static List<PrayerDay> ReadTimes(string text)
    {
        if (Parse(text) is not JObject answer || answer["data"] is not JArray data || data.Count == 0)
        {
            return null;
        }
        var days = new List<PrayerDay>();
        int told = 0;
        foreach (JToken one in data)
        {
            if (one is not JObject day || day["timings"] is not JObject times || day["date"] is not JObject dates || dates["gregorian"] is not JObject gregorian
                || !DateTime.TryParseExact(Text(gregorian, "date"), "dd-MM-yyyy", Plain, DateTimeStyles.None, out DateTime date))
            {
                continue;
            }
            var all = new DateTimeOffset[PrayerDay.Names.Length];
            int read = 0;
            while (read < all.Length && TryTime(Text(times, PrayerDay.Names[read]), out all[read]))
            {
                read++;
            }
            if (read < all.Length)
            {
                continue;
            }
            told++;
            if (PrayerDay.Make(date, all) is PrayerDay made)
            {
                days.Add(made);
            }
        }
        return told > 0 ? days : null; // None that can be used is an answer, too: the sun doesn't set there now.
    }

    internal static string Write(DateTimeOffset time) => time.ToString("yyyy-MM-dd'T'HH:mm:sszzz", Plain);

    internal static bool TryTime(string text, out DateTimeOffset time) =>
        DateTimeOffset.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:sszzz", Plain, DateTimeStyles.None, out time);

    /// <summary>Null when it isn't JSON. Dates in it stay as they are written: Json.NET would forget which clock they are by.</summary>
    internal static JToken Parse(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }
        try
        {
            using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None, MaxDepth = 32 };
            return JToken.ReadFrom(reader);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static PrayerPlace Place(JObject from, string city, string region, string country)
    {
        string name = city;
        if (region != null && region != city)
        {
            name += ", " + region;
        }
        if (country != null && country != city && country != region)
        {
            name += ", " + country;
        }
        return Number(from, "latitude") is double latitude && Number(from, "longitude") is double longitude
            ? PrayerPlace.Make(name, latitude, longitude, Text(from, "country_code")) : null;
    }

    internal static string Text(JObject from, string name) =>
        from[name] is JValue { Type: JTokenType.String } value && ((string)value).Trim() is { Length: > 0 } text ? text : null;

    /// <summary>Some write their numbers as text.</summary>
    internal static double? Number(JObject from, string name) =>
        from[name] is JValue { Value: not null } value && double.TryParse(Convert.ToString(value.Value, Plain), NumberStyles.Float, Plain, out double number)
            ? number : null;
}
