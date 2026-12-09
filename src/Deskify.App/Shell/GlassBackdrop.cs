using Deskify.Core.Logging;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Deskify.Shell;

public sealed partial class GlassBackdrop : SystemBackdrop
{
    private DesktopAcrylicController? _controller;
    private SystemBackdropConfiguration? _config;
    private double _transparency = 0.75;
    private bool _dark = true;

    public double Transparency
    {
        get => _transparency;
        set { _transparency = Math.Clamp(value, 0, 1); Update(); }
    }

    public bool IsDark
    {
        get => _dark;
        set { _dark = value; Update(); }
    }

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        try
        {
            _config = new SystemBackdropConfiguration { IsInputActive = true };
            _controller = new DesktopAcrylicController();
            Update();
            _controller.AddSystemBackdropTarget(connectedTarget);
            _controller.SetSystemBackdropConfiguration(_config);
        }
        catch (Exception ex)
        {
            Log.Warn("Backdrop", "Desktop acrylic is not available.", ex);
        }
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        _controller?.RemoveSystemBackdropTarget(disconnectedTarget);
        _controller?.Dispose();
        _controller = null;
    }

    private void Update()
    {
        if (_controller is null || _config is null) return;
        var t = _transparency;
        var tint = _dark ? Color.FromArgb(255, 0x14, 0x15, 0x1A) : Color.FromArgb(255, 0xF2, 0xF3, 0xF6);
        _config.Theme = _dark ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light;
        _controller.Kind = DesktopAcrylicKind.Base;
        _controller.TintColor = tint;
        _controller.FallbackColor = tint;
        _controller.TintOpacity = (float)(0.80 * (1 - t));
        _controller.LuminosityOpacity = (float)Math.Max(0.05, 0.95 - 0.88 * t);
    }
}
