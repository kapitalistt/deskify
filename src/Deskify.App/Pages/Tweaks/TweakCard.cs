using Deskify.Core.Platform;
using Deskify.Core.Tweaks;
using Deskify.Design;
using Deskify.Design.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace Deskify.Pages.Tweaks;

public sealed partial class TweakCard : UserControl, IRevealTarget
{
    private readonly SettingCard _header = new();
    private readonly ToggleSwitch _toggle = new() { OnContent = "On", OffContent = "Off" };
    private readonly Button _get = new() { Content = "Get in Windhawk" };
    private readonly Button _chevron = new() { Width = 40, Height = 40, Padding = new Thickness(0) };
    private readonly RotateTransform _chevronTurn = new() { CenterX = 7, CenterY = 7 };
    private readonly StackPanel _badges = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _settingsList = new() { Margin = new Thickness(34, 0, 0, 8) };
    private readonly Grid _settingsHost = new() { Height = 0, Opacity = 0 };
    private readonly Dictionary<string, (SettingCard Card, Action<string> Show)> _rows = [];
    private TweakState _state;
    private bool _enabled;
    private readonly Dictionary<string, string> _staged = [];
    private bool _expanded, _loading;

    public TweakDefinition Tweak { get; }

    public event EventHandler? Changed;

    public TweakCard(TweakDefinition tweak, Uri installPage)
    {
        Tweak = tweak;
        _state = TweakState.Missing(tweak);

        _header.Glyph = tweak.Glyph;
        _header.Header = tweak.Title;
        _header.Description = tweak.Summary;
        _chevron.Content = new FontIcon { Glyph = "", FontSize = 14, Width = 14, Height = 14, RenderTransform = _chevronTurn };
        ToolTipService.SetToolTip(_chevron, "Settings");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_chevron, $"{tweak.Title} settings");
        _chevron.Click += (_, _) => SetExpanded(!_expanded, animate: true);
        _toggle.Toggled += (_, _) => { if (!_loading) { _enabled = _toggle.IsOn; Changed?.Invoke(this, EventArgs.Empty); RefreshBadges(); } };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_toggle, tweak.Title);
        _get.Click += async (_, _) => await Windows.System.Launcher.LaunchUriAsync(installPage);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _get, _toggle, _chevron } };
        _header.Action = actions;

        foreach (var s in tweak.Settings) _settingsList.Children.Add(BuildRow(s));
        _settingsHost.Children.Add(_settingsList);
        _settingsHost.SizeChanged += (_, e) => _settingsHost.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };

        var headerStack = new StackPanel();
        headerStack.Children.Add(_header);
        _badges.Margin = new Thickness(62, -2, 0, 10);
        headerStack.Children.Add(_badges);
        Content = new StackPanel { Children = { headerStack, _settingsHost } };
    }

    public bool IsInstalled => _state.Installed;
    public bool IsSupportedHere => !Tweak.Windows11Only || WindowsVersion.IsWindows11;

    public void Load(TweakState state, bool backendReady)
    {
        _loading = true;
        _state = state;
        _enabled = state.Enabled;
        _staged.Clear();
        foreach (var (k, v) in state.Settings) _staged[k] = v;
        _toggle.IsOn = _enabled;
        var usable = backendReady && state.Installed && IsSupportedHere;
        _toggle.Visibility = state.Installed ? Visibility.Visible : Visibility.Collapsed;
        _get.Visibility = backendReady && !state.Installed && IsSupportedHere ? Visibility.Visible : Visibility.Collapsed;
        _toggle.IsEnabled = usable;
        foreach (var (key, row) in _rows)
        {
            row.Show(_staged[key]);
            row.Card.IsEnabled = usable;
        }
        _loading = false;
        RefreshBadges();
    }

    public int PendingCount =>
        !_state.Installed ? 0 : (_enabled != _state.Enabled ? 1 : 0) + _staged.Count(kv => _state.Settings.GetValueOrDefault(kv.Key) != kv.Value);

    public TweakChange? GetChange()
    {
        if (PendingCount == 0) return null;
        var settings = _staged.Where(kv => _state.Settings.GetValueOrDefault(kv.Key) != kv.Value).ToDictionary();
        return new TweakChange(Tweak.Id, _enabled != _state.Enabled ? _enabled : null, settings);
    }

    public void Discard() => Load(_state, _toggle.IsEnabled || !_state.Installed);

    private void RefreshBadges()
    {
        _badges.Children.Clear();
        if (!IsSupportedHere) AddBadge("Windows 11 only", planned: true);
        else if (!_state.Installed) AddBadge("Not installed in Windhawk", planned: true);
        else
        {
            AddBadge(_state.Enabled ? "Running" : "Off", planned: !_state.Enabled);
            if (_state.Version is { } v) AddBadge(v == Tweak.TestedVersion ? $"v{v}" : $"v{v} · tested with v{Tweak.TestedVersion}", planned: v != Tweak.TestedVersion);
            if (PendingCount > 0) AddBadge(PendingCount == 1 ? "1 change to apply" : $"{PendingCount} changes to apply", planned: false, accent: true);
        }
        if (Tweak.Windows11Only && IsSupportedHere) AddBadge("Windows 11", planned: true);
    }

    private void AddBadge(string text, bool planned, bool accent = false)
    {
        var res = Application.Current.Resources;
        var label = new TextBlock { Text = text, FontSize = 11 };
        if (accent) label.Foreground = (Brush)res["TextOnAccentFillColorPrimaryBrush"];
        _badges.Children.Add(new Border
        {
            Style = (Style)res["DkBadge"],
            Background = accent ? (Brush)res["AccentFillColorDefaultBrush"] : (Brush)res[planned ? "DkBadgePlannedBackground" : "DkBadgeReadyBackground"],
            Child = label,
        });
    }

    private UIElement BuildRow(TweakSetting s)
    {
        var card = new SettingCard { Header = s.Title, Description = s.Description };
        Action<string> show;
        switch (s.Kind)
        {
            case TweakSettingKind.Toggle:
            {
                var t = new ToggleSwitch { OnContent = "On", OffContent = "Off" };
                t.Toggled += (_, _) => Stage(s.Key, t.IsOn ? "true" : "false");
                show = v => t.IsOn = v == "true";
                card.Action = t;
                break;
            }
            case TweakSettingKind.Number:
            {
                var slider = new LabeledSlider
                {
                    Minimum = s.Min, Maximum = s.Max, StepFrequency = s.Step,
                    Format = s.Unit switch
                    {
                        NumberUnit.Pixels => SliderFormat.Pixels,
                        NumberUnit.Milliseconds => SliderFormat.Milliseconds,
                        NumberUnit.Percent => SliderFormat.WholePercent,
                        _ => SliderFormat.Number,
                    },
                };
                slider.ValueChanged += (_, v) => Stage(s.Key, ((int)Math.Round(v)).ToString(System.Globalization.CultureInfo.InvariantCulture));
                show = v => slider.Value = int.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
                card.Action = slider;
                break;
            }
            default:
            {
                var box = new ComboBox { MinWidth = 240 };
                foreach (var o in s.Options) box.Items.Add(new ComboBoxItem { Content = o.Title, Tag = o.Value });
                box.SelectionChanged += (_, _) => { if (box.SelectedItem is ComboBoxItem { Tag: string v }) Stage(s.Key, v); };
                show = v => box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == v);
                card.Action = box;
                break;
            }
        }
        _rows[s.Key] = (card, show);
        return card;
    }

    private void Stage(string key, string value)
    {
        if (_loading || _staged.GetValueOrDefault(key) == value) return;
        _staged[key] = value;
        RefreshBadges();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetExpanded(bool expanded, bool animate)
    {
        _expanded = expanded;
        _settingsList.Measure(new Windows.Foundation.Size(Math.Max(ActualWidth, 400), double.PositiveInfinity));
        var target = expanded ? _settingsList.DesiredSize.Height : 0;
        if (double.IsNaN(_settingsHost.Height)) _settingsHost.Height = _settingsHost.ActualHeight;
        var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };
        var ms = TimeSpan.FromMilliseconds(animate ? 320 : 0);
        var height = new DoubleAnimation { To = target, Duration = ms, EasingFunction = ease, EnableDependentAnimation = true };
        Storyboard.SetTarget(height, _settingsHost);
        Storyboard.SetTargetProperty(height, "Height");
        var fade = new DoubleAnimation { To = expanded ? 1 : 0, Duration = ms, EasingFunction = ease };
        Storyboard.SetTarget(fade, _settingsHost);
        Storyboard.SetTargetProperty(fade, "Opacity");
        var turn = new DoubleAnimation { To = expanded ? 180 : 0, Duration = ms, EasingFunction = ease };
        Storyboard.SetTarget(turn, _chevronTurn);
        Storyboard.SetTargetProperty(turn, "Angle");
        var sb = new Storyboard { Children = { height, fade, turn } };
        sb.Completed += (_, _) => { if (_expanded) { sb.Stop(); _settingsHost.Height = double.NaN; _settingsHost.Opacity = 1; _chevronTurn.Angle = 180; } };
        sb.Begin();
    }

    public bool TryReveal(string anchor)
    {
        if (anchor == Tweak.Title) { _header.Flash(); return true; }
        var setting = Tweak.Settings.FirstOrDefault(s => s.Title == anchor);
        if (setting is null) return false;
        if (!_expanded) SetExpanded(true, animate: false);
        DispatcherQueue.TryEnqueue(() => _rows[setting.Key].Card.Flash());
        return true;
    }
}
