using System.Net.Http;
using System.Text.Json;
using Deskify.Core;
using Deskify.Core.Desktop;
using Deskify.Core.Logging;
using Deskify.Core.Weather;

namespace Deskify.Desktop;

public sealed class WeatherService
{
    private const string Src = "Weather";
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(20), RetryAfterError = TimeSpan.FromMinutes(3);
    private static readonly HttpClient Http = CreateClient();
    private readonly Dictionary<string, (WeatherReport Report, string Json)> _reports = [];
    private readonly Dictionary<string, DateTime> _tried = [];
    private readonly HashSet<string> _loading = [];
    private readonly HashSet<string> _located = [];
    private bool _loadedDisk;

    private static string CacheFile => Path.Combine(AppPaths.Root, "weather-cache.json");

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Deskify/0.1");
        return http;
    }

    private static string Key(WidgetInstance w) =>
        FormattableString.Invariant($"{w.Latitude:0.###},{w.Longitude:0.###},{(w.Fahrenheit ? "F" : "C")}");

    public WeatherReport? Get(WidgetInstance w)
    {
        if (w.Latitude is null || w.Longitude is null) return null;
        LoadDisk();
        var key = Key(w);
        _reports.TryGetValue(key, out var have);
        var due = have.Report is null || DateTime.Now - have.Report.Fetched > Fresh;
        var waited = !_tried.TryGetValue(key, out var at) || DateTime.Now - at > RetryAfterError;
        if (due && waited && _loading.Add(key))
        {
            _tried[key] = DateTime.Now;
            _ = FetchAsync(key, w.Latitude.Value, w.Longitude.Value, w.Fahrenheit);
        }
        return have.Report;
    }

    private async Task FetchAsync(string key, double lat, double lon, bool fahrenheit)
    {
        try
        {
            var json = await Http.GetStringAsync(OpenMeteo.ForecastUrl(lat, lon, fahrenheit));
            var report = OpenMeteo.ParseForecast(json, DateTime.Now);
            _reports[key] = (report, json);
            SaveDisk();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Warn(Src, $"Weather download failed ({ex.GetType().Name}: {ex.Message}); trying again in a few minutes.");
        }
        finally { _loading.Remove(key); }
    }

    public static async Task<IReadOnlyList<WeatherPlace>> SearchAsync(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return [];
        var json = await Http.GetStringAsync(OpenMeteo.SearchUrl(name));
        return OpenMeteo.ParseSearch(json);
    }

    public static async Task<WeatherPlace?> LocateAsync()
    {
        try
        {
            var access = await Windows.Devices.Geolocation.Geolocator.RequestAccessAsync();
            if (access != Windows.Devices.Geolocation.GeolocationAccessStatus.Allowed) return null;
            var locator = new Windows.Devices.Geolocation.Geolocator { DesiredAccuracy = Windows.Devices.Geolocation.PositionAccuracy.Default };
            var pos = await locator.GetGeopositionAsync(TimeSpan.FromMinutes(30), TimeSpan.FromSeconds(10));
            var p = pos.Coordinate.Point.Position;
            return new WeatherPlace("Current location", Math.Round(p.Latitude, 3), Math.Round(p.Longitude, 3));
        }
        catch (Exception ex)
        {
            Log.Info(Src, $"Windows location isn't available ({ex.GetType().Name}); the weather widget waits for a city.");
            return null;
        }
    }

    public void TryLocate(WidgetInstance w, Action<WidgetInstance> save)
    {
        if (w.Latitude is not null || !_located.Add(w.Id)) return;
        _ = Task.Run(LocateAsync).ContinueWith(t =>
        {
            if (t.Result is not { } place || w.Latitude is not null) return;
            w.PlaceName = place.Name;
            w.Latitude = place.Latitude;
            w.Longitude = place.Longitude;
            save(w);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void LoadDisk()
    {
        if (_loadedDisk) return;
        _loadedDisk = true;
        try
        {
            if (!File.Exists(CacheFile)) return;
            var saved = JsonSerializer.Deserialize<Dictionary<string, Saved>>(File.ReadAllText(CacheFile));
            if (saved is null) return;
            foreach (var (key, s) in saved)
                try { _reports[key] = (OpenMeteo.ParseForecast(s.Json, s.Fetched), s.Json); } catch (Exception) { }
        }
        catch (Exception ex) { Log.Warn(Src, "Saved weather couldn't be read.", ex); }
    }

    private void SaveDisk()
    {
        try
        {
            var data = _reports.ToDictionary(kv => kv.Key, kv => new Saved(kv.Value.Report.Fetched, kv.Value.Json));
            Directory.CreateDirectory(AppPaths.Root);
            File.WriteAllText(CacheFile, JsonSerializer.Serialize(data));
        }
        catch (Exception ex) { Log.Warn(Src, "Could not save the weather for next time.", ex); }
    }

    private sealed record Saved(DateTime Fetched, string Json);
}
