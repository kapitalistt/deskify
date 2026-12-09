namespace Deskify.Core.Battery;

public enum PillZone { None, Devices, Arrow, Panel }

public enum PanelAction { None, Open, Close }

public sealed class HoverIntent
{
    private PillZone _zone = PillZone.None;
    private DateTime? _openAt, _closeAt;

    public HoverIntent(ExpandTrigger trigger = ExpandTrigger.ArrowHover, int hoverDelayMs = 300, int closeDelayMs = 450)
    {
        Configure(trigger, hoverDelayMs, closeDelayMs);
    }

    public bool IsOpen { get; private set; }
    public ExpandTrigger Trigger { get; private set; }
    public TimeSpan HoverDelay { get; private set; }
    public TimeSpan CloseDelay { get; private set; }

    public DateTime? NextDeadline => _openAt is { } o ? (_closeAt is { } c && c < o ? c : o) : _closeAt;

    public void Configure(ExpandTrigger trigger, int hoverDelayMs, int closeDelayMs)
    {
        Trigger = trigger;
        HoverDelay = TimeSpan.FromMilliseconds(Math.Max(0, hoverDelayMs));
        CloseDelay = TimeSpan.FromMilliseconds(Math.Max(0, closeDelayMs));
        if (trigger == ExpandTrigger.ArrowClick) _openAt = null;
    }

    public PanelAction PointerAt(PillZone zone, DateTime now)
    {
        if (zone == _zone) return Tick(now);
        _zone = zone;

        if (zone == PillZone.Arrow && !IsOpen && Trigger == ExpandTrigger.ArrowHover)
            _openAt = now + HoverDelay;
        else if (zone != PillZone.Arrow)
            _openAt = null;

        if (IsOpen && Trigger == ExpandTrigger.ArrowHover) _closeAt = zone == PillZone.None ? now + CloseDelay : null;
        return Tick(now);
    }

    public PanelAction Click(DateTime now)
    {
        _openAt = null;
        _closeAt = null;
        IsOpen = !IsOpen;
        return IsOpen ? PanelAction.Open : PanelAction.Close;
    }

    public PanelAction Dismiss()
    {
        _openAt = _closeAt = null;
        if (!IsOpen) return PanelAction.None;
        IsOpen = false;
        return PanelAction.Close;
    }

    public PanelAction Tick(DateTime now)
    {
        if (!IsOpen && _openAt is { } open && now >= open)
        {
            _openAt = null;
            IsOpen = true;
            return PanelAction.Open;
        }
        if (IsOpen && _closeAt is { } close && now >= close)
        {
            _closeAt = null;
            IsOpen = false;
            return PanelAction.Close;
        }
        return PanelAction.None;
    }
}
