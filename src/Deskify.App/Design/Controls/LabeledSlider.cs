using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Deskify.Design.Controls;

public enum SliderFormat { Percent, Pixels, Multiplier, Number, Milliseconds, WholePercent }

public sealed partial class LabeledSlider : UserControl
{
    private readonly Slider _slider = new() { Width = 200, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _text = new() { MinWidth = 52, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private bool _silent;

    public LabeledSlider()
    {
        _slider.ValueChanged += (_, e) =>
        {
            Render();
            if (!_silent) ValueChanged?.Invoke(this, e.NewValue);
        };
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { _text, _slider } };
        Loaded += (_, _) => Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_slider,
            Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(this));
        Render();
    }

    public SliderFormat Format { get; set; } = SliderFormat.Number;
    public double Minimum { get => _slider.Minimum; set => _slider.Minimum = value; }
    public double Maximum { get => _slider.Maximum; set => _slider.Maximum = value; }
    public double StepFrequency { get => _slider.StepFrequency; set { _slider.StepFrequency = value; _slider.SmallChange = value; } }

    public double Value
    {
        get => _slider.Value;
        set { _silent = true; _slider.Value = value; _silent = false; Render(); }
    }

    public event EventHandler<double>? ValueChanged;

    private void Render()
    {
        var v = _slider.Value;
        _text.Text = Format switch
        {
            SliderFormat.Percent => $"{v * 100:0}%",
            SliderFormat.Pixels => $"{v:0.#} px",
            SliderFormat.Multiplier => $"{v:0.00}×",
            SliderFormat.Milliseconds => $"{v:0} ms",
            SliderFormat.WholePercent => $"{v:0}%",
            _ => $"{v:0.##}",
        };
    }
}
