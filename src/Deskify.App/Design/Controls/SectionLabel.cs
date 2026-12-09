using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Deskify.Design.Controls;

public sealed partial class SectionLabel : UserControl
{
    private readonly TextBlock _text = HeadingStyle.Create("", 12, 260, FontWeights.SemiBold);

    public SectionLabel()
    {
        _text.Opacity = 0.62;
        Margin = new Thickness(22, 26, 0, 10);
        Content = _text;
        IsTabStop = false;
    }

    public string Text
    {
        get => _text.Text;
        set => _text.Text = value.ToUpperInvariant();
    }
}
