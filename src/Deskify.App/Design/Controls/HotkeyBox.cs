using Deskify.Core.Input;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;

namespace Deskify.Design.Controls;

public sealed partial class HotkeyBox : UserControl
{
    private readonly Button _button = new() { MinWidth = 160 };
    private readonly Button _clear = new() { Content = new FontIcon { Glyph = "", FontSize = 12 }, Padding = new Thickness(8), VerticalAlignment = VerticalAlignment.Stretch };
    private Hotkey? _value;
    private bool _recording;

    public HotkeyBox()
    {
        ToolTipService.SetToolTip(_clear, "Remove shortcut");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_clear, "Remove shortcut");
        _button.Click += (_, _) => StartRecording();
        _button.LostFocus += (_, _) => StopRecording();
        _button.PreviewKeyDown += OnKeyDown;
        _clear.Click += (_, _) => Commit(null);
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _button, _clear } };
        Loaded += (_, _) => Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_button,
            Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(this));
        Render();
    }

    public Hotkey? Value
    {
        get => _value;
        set { _value = value; Render(); }
    }

    public event EventHandler<Hotkey?>? HotkeyChanged;

    private void StartRecording()
    {
        _recording = true;
        Render();
    }

    private void StopRecording()
    {
        if (!_recording) return;
        _recording = false;
        Render();
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!_recording)
        {
            return;
        }
        e.Handled = true;
        var key = e.Key;
        if (key == VirtualKey.Escape) { StopRecording(); return; }
        if (key is VirtualKey.Back or VirtualKey.Delete) { Commit(null); return; }

        var mods = HotkeyModifiers.None;
        if (IsDown(VirtualKey.Control)) mods |= HotkeyModifiers.Ctrl;
        if (IsDown(VirtualKey.Menu)) mods |= HotkeyModifiers.Alt;
        if (IsDown(VirtualKey.Shift)) mods |= HotkeyModifiers.Shift;
        if (IsDown(VirtualKey.LeftWindows) || IsDown(VirtualKey.RightWindows)) mods |= HotkeyModifiers.Win;

        var hk = new Hotkey(mods, (int)key);
        if (Hotkey.IsModifierKey((int)key))
        {
            _button.Content = Preview(mods);
            return;
        }
        if (!hk.IsValid)
        {
            _button.Content = "Add Ctrl, Alt, Shift or Win";
            return;
        }
        Commit(hk);
    }

    private void Commit(Hotkey? hk)
    {
        _recording = false;
        _value = hk;
        Render();
        HotkeyChanged?.Invoke(this, hk);
    }

    private static bool IsDown(VirtualKey k) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(CoreVirtualKeyStates.Down);

    private static string Preview(HotkeyModifiers m)
    {
        var parts = new List<string>();
        if (m.HasFlag(HotkeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (m.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (m.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (m.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        return string.Join(" + ", parts) + " + …";
    }

    private void Render()
    {
        _button.Content = _recording ? "Press a shortcut…" : _value is { } v ? v.ToString().Replace("+", " + ") : "Not set";
        _clear.Visibility = !_recording && _value is not null ? Visibility.Visible : Visibility.Collapsed;
    }
}
