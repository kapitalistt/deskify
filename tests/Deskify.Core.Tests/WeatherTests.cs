using Deskify.Core.Weather;
using Xunit;

namespace Deskify.Core.Tests;

public sealed class WeatherTests
{
    private const string Forecast = """
    {"latitude":52.52,"longitude":13.41,"utc_offset_seconds":3600,"timezone":"Europe/Berlin",
     "current":{"time":"2026-12-09T07:00","temperature_2m":-2.6,"apparent_temperature":-6.1,"relative_humidity_2m":88,"is_day":0,"weather_code":71,"wind_speed_10m":11.2},
     "hourly":{"time":["2026-12-09T06:00","2026-12-09T07:00","2026-12-09T08:00","2026-12-09T09:00"],
               "temperature_2m":[-2.9,-2.6,-2.1,null],"weather_code":[71,71,3,3],"is_day":[0,0,1,1],"precipitation_probability":[60,55,20,10]},
     "daily":{"time":["2026-12-09","2026-12-10"],"weather_code":[71,2],"temperature_2m_max":[1.4,3.0],"temperature_2m_min":[-4.2,-1.5],"precipitation_probability_max":[70,null]}}
    """;

    [Fact]
    public void Reads_current_hours_and_days()
    {
        var r = OpenMeteo.ParseForecast(Forecast, new DateTime(2026, 12, 9, 14, 0, 0));
        Assert.Equal(-2.6, r.Now.Temperature);
        Assert.Equal(-6.1, r.Now.FeelsLike);
        Assert.Equal(88, r.Now.Humidity);
        Assert.False(r.Now.IsDay);
        Assert.Equal(Sky.Snow, OpenMeteo.SkyOf(r.Now.Code));
        Assert.Equal(3, r.Hours.Count);
        Assert.Equal(2, r.Days.Count);
        Assert.Null(r.Days[1].RainChance);
        Assert.Equal(TimeSpan.FromHours(1), r.UtcOffset);
    }

    [Fact]
    public void Upcoming_hours_start_at_the_current_hour_of_the_place()
    {
        var r = OpenMeteo.ParseForecast(Forecast, DateTime.Now);
        var placeNow = r.PlaceNow(new DateTime(2026, 12, 9, 6, 20, 0, DateTimeKind.Utc));
        var next = r.Upcoming(placeNow, 5);
        Assert.Equal(7, next[0].Time.Hour);
        Assert.Equal(2, next.Count);
    }

    [Fact]
    public void Reads_place_search_results()
    {
        var places = OpenMeteo.ParseSearch("""{"results":[{"name":"Berlin","latitude":52.52,"longitude":13.41,"country":"Germany","admin1":"Land Berlin"},{"name":"broken"}]}""");
        var p = Assert.Single(places);
        Assert.Equal("Berlin, Land Berlin, Germany", p.Label);
        Assert.Empty(OpenMeteo.ParseSearch("""{"generationtime_ms":0.5}"""));
    }

    [Fact]
    public void Codes_and_degrees()
    {
        Assert.Equal(Sky.Clear, OpenMeteo.SkyOf(0));
        Assert.Equal(Sky.Thunder, OpenMeteo.SkyOf(96));
        Assert.Equal("Clear", OpenMeteo.Describe(0, isDay: false));
        Assert.Equal("−3°", OpenMeteo.Degrees(-2.6));
        Assert.Equal("0°", OpenMeteo.Degrees(-0.4));
        Assert.Contains("temperature_unit=fahrenheit", OpenMeteo.ForecastUrl(1, 2, true));
        Assert.Contains("latitude=52.52&", OpenMeteo.ForecastUrl(52.52, 13.41, false));
        Assert.Contains("name=New%20York", OpenMeteo.SearchUrl(" New York "));
    }
}
