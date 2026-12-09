using System.Globalization;
using System.Text.Json;

namespace Deskify.Core.Weather;

public enum Sky { Clear, PartlyCloudy, Cloudy, Fog, Drizzle, Rain, Snow, Thunder }

public sealed record WeatherPlace(string Name, double Latitude, double Longitude, string? Region = null, string? Country = null)
{
    public string Label => string.Join(", ", new[] { Name, Region, Country }.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct());
}

public sealed record WeatherNow(double Temperature, double FeelsLike, int Humidity, double Wind, int Code, bool IsDay);
public sealed record WeatherHour(DateTime Time, double Temperature, int Code, bool IsDay, int? RainChance);
public sealed record WeatherDay(DateTime Date, double Min, double Max, int Code, int? RainChance);

public sealed record WeatherReport(DateTime Fetched, WeatherNow Now, IReadOnlyList<WeatherHour> Hours, IReadOnlyList<WeatherDay> Days, TimeSpan UtcOffset)
{
    public DateTime PlaceNow(DateTime utcNow) => DateTime.SpecifyKind(utcNow + UtcOffset, DateTimeKind.Unspecified);

    public IReadOnlyList<WeatherHour> Upcoming(DateTime placeNow, int count) =>
        Hours.Where(h => h.Time > placeNow.AddHours(-1)).Take(count).ToList();
}

public static class OpenMeteo
{
    public static string ForecastUrl(double latitude, double longitude, bool fahrenheit) =>
            "https://api.open-meteo.com/v1/forecast?latitude=" + latitude.ToString("0.####", CultureInfo.InvariantCulture) +
            "&longitude=" + longitude.ToString("0.####", CultureInfo.InvariantCulture) +
            "&current=temperature_2m,apparent_temperature,relative_humidity_2m,is_day,weather_code,wind_speed_10m" +
            "&hourly=temperature_2m,weather_code,is_day,precipitation_probability" +
            "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max" +
            "&timezone=auto&forecast_days=7" + (fahrenheit ? "&temperature_unit=fahrenheit&wind_speed_unit=mph" : "");

    public static string SearchUrl(string name, string language = "en") =>
        $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(name.Trim())}&count=6&language={language}&format=json";

    public static WeatherReport ParseForecast(string json, DateTime fetched)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var c = root.GetProperty("current");
        var now = new WeatherNow(
            c.GetProperty("temperature_2m").GetDouble(),
            Num(c, "apparent_temperature") ?? c.GetProperty("temperature_2m").GetDouble(),
            (int)Math.Round(Num(c, "relative_humidity_2m") ?? 0),
            Num(c, "wind_speed_10m") ?? 0,
            (int)(Num(c, "weather_code") ?? 0),
            (Num(c, "is_day") ?? 1) != 0);

        var hours = new List<WeatherHour>();
        if (root.TryGetProperty("hourly", out var h))
        {
            var times = h.GetProperty("time");
            for (var i = 0; i < times.GetArrayLength(); i++)
            {
                if (At(h, "temperature_2m", i) is not { } t) continue;
                hours.Add(new WeatherHour(Time(times[i]), t, (int)(At(h, "weather_code", i) ?? 0), (At(h, "is_day", i) ?? 1) != 0, Int(At(h, "precipitation_probability", i))));
            }
        }

        var days = new List<WeatherDay>();
        if (root.TryGetProperty("daily", out var d))
        {
            var times = d.GetProperty("time");
            for (var i = 0; i < times.GetArrayLength(); i++)
            {
                if (At(d, "temperature_2m_min", i) is not { } min || At(d, "temperature_2m_max", i) is not { } max) continue;
                days.Add(new WeatherDay(Time(times[i]).Date, min, max, (int)(At(d, "weather_code", i) ?? 0), Int(At(d, "precipitation_probability_max", i))));
            }
        }
        var offset = TimeSpan.FromSeconds(Num(root, "utc_offset_seconds") ?? 0);
        return new WeatherReport(fetched, now, hours, days, offset);
    }

    public static IReadOnlyList<WeatherPlace> ParseSearch(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var results)) return [];
        var list = new List<WeatherPlace>();
        foreach (var r in results.EnumerateArray())
        {
            if (!r.TryGetProperty("name", out var n) || Num(r, "latitude") is not { } lat || Num(r, "longitude") is not { } lon) continue;
            list.Add(new WeatherPlace(n.GetString() ?? "", lat, lon, Str(r, "admin1"), Str(r, "country")));
        }
        return list;
    }

    public static Sky SkyOf(int code) => code switch
    {
        0 or 1 => Sky.Clear,
        2 => Sky.PartlyCloudy,
        3 => Sky.Cloudy,
        45 or 48 => Sky.Fog,
        51 or 53 or 55 or 56 or 57 => Sky.Drizzle,
        61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 => Sky.Rain,
        71 or 73 or 75 or 77 or 85 or 86 => Sky.Snow,
        95 or 96 or 99 => Sky.Thunder,
        _ => Sky.Cloudy,
    };

    public static string Describe(int code, bool isDay = true) => code switch
    {
        0 => isDay ? "Sunny" : "Clear",
        1 => isDay ? "Mostly sunny" : "Mostly clear",
        2 => "Partly cloudy",
        3 => "Overcast",
        45 => "Fog",
        48 => "Freezing fog",
        51 => "Light drizzle",
        53 => "Drizzle",
        55 => "Heavy drizzle",
        56 or 57 => "Freezing drizzle",
        61 => "Light rain",
        63 => "Rain",
        65 => "Heavy rain",
        66 or 67 => "Freezing rain",
        71 => "Light snow",
        73 => "Snow",
        75 => "Heavy snow",
        77 => "Snow grains",
        80 => "Light showers",
        81 => "Showers",
        82 => "Heavy showers",
        85 or 86 => "Snow showers",
        95 => "Thunderstorm",
        96 or 99 => "Thunderstorm, hail",
        _ => "Cloudy",
    };

    public static string Degrees(double t)
    {
        var v = (int)Math.Round(t, MidpointRounding.AwayFromZero);
        return (v < 0 ? "−" + (-v) : v.ToString(CultureInfo.InvariantCulture)) + "°";
    }

    private static double? Num(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? At(JsonElement e, string name, int i) =>
        e.TryGetProperty(name, out var arr) && arr.ValueKind == JsonValueKind.Array && i < arr.GetArrayLength() && arr[i].ValueKind == JsonValueKind.Number ? arr[i].GetDouble() : null;

    private static int? Int(double? v) => v is { } x ? (int)Math.Round(x) : null;

    private static DateTime Time(JsonElement e) =>
        DateTime.Parse(e.GetString() ?? "", CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces);
}
