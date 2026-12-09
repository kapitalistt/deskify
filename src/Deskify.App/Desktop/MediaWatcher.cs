using Deskify.Core.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Media.Control;

namespace Deskify.Desktop;

public sealed class MediaWatcher
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private DispatcherQueue? _ui;
    private bool _started;

    public string Title { get; private set; } = "";
    public string Artist { get; private set; } = "";
    public bool IsPlaying { get; private set; }
    public BitmapImage? Thumbnail { get; private set; }
    public byte[]? ThumbnailBytes { get; private set; }
    public int Version { get; private set; }
    public TimeSpan Duration { get; private set; }
    private TimeSpan _position;
    private DateTime _positionAt = DateTime.Now;

    public TimeSpan Position
    {
        get
        {
            var p = IsPlaying ? _position + (DateTime.Now - _positionAt) : _position;
            return Duration > TimeSpan.Zero && p > Duration ? Duration : p < TimeSpan.Zero ? TimeSpan.Zero : p;
        }
    }

    public double Progress => Duration > TimeSpan.Zero ? Math.Clamp(Position / Duration, 0, 1) : 0;

    public async void Start()
    {
        if (_started) return;
        _started = true;
        _ui = DispatcherQueue.GetForCurrentThread();
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => _ui?.TryEnqueue(Attach);
            Attach();
        }
        catch (Exception ex) { Log.Warn("Media", "Media controls are not available.", ex); }
    }

    private void Attach()
    {
        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnProps;
            _session.PlaybackInfoChanged -= OnPlayback;
            _session.TimelinePropertiesChanged -= OnTimeline;
        }
        _session = _manager?.GetCurrentSession();
        if (_session is not null)
        {
            _session.MediaPropertiesChanged += OnProps;
            _session.PlaybackInfoChanged += OnPlayback;
            _session.TimelinePropertiesChanged += OnTimeline;
        }
        _ = RefreshAsync();
    }

    private void OnProps(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => _ui?.TryEnqueue(() => _ = RefreshAsync());
    private void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => _ui?.TryEnqueue(UpdatePlayback);

    private void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e) => _ui?.TryEnqueue(UpdateTimeline);

    private void UpdatePlayback()
    {
        var was = IsPlaying;
        var pos = Position;
        IsPlaying = _session?.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        if (was != IsPlaying) { _position = pos; _positionAt = DateTime.Now; }
    }

    private void UpdateTimeline()
    {
        try
        {
            var t = _session?.GetTimelineProperties();
            if (t is null) { Duration = TimeSpan.Zero; _position = TimeSpan.Zero; _positionAt = DateTime.Now; return; }
            Duration = t.EndTime - t.StartTime;
            _position = t.Position - t.StartTime;
            var at = t.LastUpdatedTime.LocalDateTime;
            _positionAt = at > DateTime.Now || at.Year < 2000 ? DateTime.Now : at;
        }
        catch (Exception ex) { Log.Debug("Media", "Timeline: " + ex.Message); }
    }

    private async Task RefreshAsync()
    {
        try
        {
            UpdatePlayback();
            UpdateTimeline();
            if (_session is null) { Title = Artist = ""; Thumbnail = null; ThumbnailBytes = null; Version++; return; }
            var p = await _session.TryGetMediaPropertiesAsync();
            Title = p?.Title ?? "";
            Artist = p?.Artist ?? "";
            Thumbnail = null;
            ThumbnailBytes = null;
            if (p?.Thumbnail is { } thumb)
            {
                using var stream = await thumb.OpenReadAsync();
                var bytes = new byte[stream.Size];
                using (var reader = new Windows.Storage.Streams.DataReader(stream.GetInputStreamAt(0)))
                {
                    await reader.LoadAsync((uint)stream.Size);
                    reader.ReadBytes(bytes);
                }
                ThumbnailBytes = bytes;
                using var copy = new MemoryStream(bytes);
                var bmp = new BitmapImage();
                await bmp.SetSourceAsync(copy.AsRandomAccessStream());
                Thumbnail = bmp;
            }
            Version++;
        }
        catch (Exception ex) { Log.Debug("Media", "Could not read media info: " + ex.Message); }
    }

    public async Task TogglePlayPauseAsync() { try { if (_session is not null) await _session.TryTogglePlayPauseAsync(); } catch { } }
    public async Task NextAsync() { try { if (_session is not null) await _session.TrySkipNextAsync(); } catch { } }
    public async Task PreviousAsync() { try { if (_session is not null) await _session.TrySkipPreviousAsync(); } catch { } }
}
